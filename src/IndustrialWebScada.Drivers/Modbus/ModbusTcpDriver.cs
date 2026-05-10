using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Drivers;
using IndustrialWebScada.Core.Events;
using IndustrialWebScada.Core.Models;
using Microsoft.Extensions.Logging;
using System.Buffers.Binary;
using System.Net.Sockets;

namespace IndustrialWebScada.Drivers.Modbus;

/// <summary>
/// ModbusTcp 驱动重构版 — 持久连接 + 请求合并 + 重连
/// </summary>
public sealed class ModbusTcpDriver : IProtocolDriver
{
    private readonly ILogger<ModbusTcpDriver> _logger;
    private ModbusTcpDriverConfig _config = null!;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ushort _transactionId;
    private DateTime _lastReconnectAttempt = DateTime.MinValue;

    public string DriverId { get; }
    public string ProtocolName => "ModbusTcp";
    public DriverStatus Status { get; private set; } = DriverStatus.Disconnected;

    public event EventHandler<TagChangedEventArgs>? TagChanged;
    public event EventHandler<DriverStatusChangedEventArgs>? StatusChanged;

    public ModbusTcpDriver(string driverId, ILogger<ModbusTcpDriver> logger)
    {
        DriverId = driverId;
        _logger = logger;
    }

    public Task InitializeAsync(object driverConfig, CancellationToken ct)
    {
        _config = (ModbusTcpDriverConfig)driverConfig;
        _logger.LogInformation("Modbus 驱动初始化: {DriverId} -> {Host}:{Port}", DriverId, _config.Host, _config.Port);
        SetStatus(DriverStatus.Connecting);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<TagValue>> PollAsync(IReadOnlyList<TagPoint> points, CancellationToken ct)
    {
        if (points.Count == 0) return Array.Empty<TagValue>();

        await _gate.WaitAsync(ct);
        try
        {
            await EnsureConnectedAsync(ct);

            // 按功能码分组，合并相邻地址批量读取
            var groups = GroupByFunctionCode(points);
            var results = new List<TagValue>(points.Count);
            var now = DateTime.UtcNow;

            foreach (var (fc, tagGroups) in groups)
            {
                foreach (var tagGroup in tagGroups)
                {
                    var (startAddr, quantity) = CalculateBatchRange(tagGroup);
                    try
                    {
                        var rawRegisters = await ReadRegistersAsync(fc, startAddr, quantity, ct);
                        foreach (var tag in tagGroup)
                        {
                            var parsed = ParseAddress(tag.Address);
                            var offset = parsed.Address - startAddr;
                            var tv = ExtractTagValue(tag, rawRegisters, offset, now);
                            results.Add(tv);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "批量读取 FC=0x{FC:X2} addr={Addr} 失败，降级为逐个读取", fc, startAddr);
                        foreach (var tag in tagGroup)
                        {
                            var tv = await ReadSingleTagAsync(tag, ct, now);
                            results.Add(tv);
                        }
                    }
                }
            }

            SetStatus(DriverStatus.Connected);
            return results;
        }
        catch (Exception ex)
        {
            SetStatus(DriverStatus.Error, ex.Message);
            _logger.LogError(ex, "轮询异常 {DriverId}", DriverId);
            return points.Select(p => new TagValue
            {
                TagId = p.TagId,
                Value = 0,
                Quality = QualityCode.Bad,
                Timestamp = DateTime.UtcNow
            }).ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// 按功能码分组，每组内按地址排序并合并相邻标签
    /// </summary>
    private Dictionary<byte, List<List<TagPoint>>> GroupByFunctionCode(IReadOnlyList<TagPoint> points)
    {
        var result = new Dictionary<byte, List<List<TagPoint>>>();
        var byFC = new Dictionary<byte, List<TagPoint>>();

        foreach (var p in points)
        {
            var parsed = ParseAddress(p.Address);
            if (!byFC.TryGetValue(parsed.FunctionCode, out var list))
            {
                list = new List<TagPoint>();
                byFC[parsed.FunctionCode] = list;
            }
            list.Add(p);
        }

        foreach (var (fc, tags) in byFC)
        {
            var sorted = tags.OrderBy(t => ParseAddress(t.Address).Address).ToList();
            var merged = new List<List<TagPoint>>();
            var currentBatch = new List<TagPoint> { sorted[0] };
            var currentEnd = GetEndAddress(sorted[0]);

            for (int i = 1; i < sorted.Count; i++)
            {
                var tag = sorted[i];
                var addr = ParseAddress(tag.Address).Address;
                if (addr <= currentEnd + 32)
                {
                    currentBatch.Add(tag);
                    currentEnd = Math.Max(currentEnd, GetEndAddress(tag));
                }
                else
                {
                    merged.Add(currentBatch);
                    currentBatch = new List<TagPoint> { tag };
                    currentEnd = GetEndAddress(tag);
                }
            }
            merged.Add(currentBatch);
            result[fc] = merged;
        }

        return result;
    }

    private static ushort GetEndAddress(TagPoint tag)
    {
        var parsed = ParseAddress(tag.Address);
        var regCount = tag.DataType is "Float32" or "Int32" ? (ushort)2 : (ushort)1;
        return (ushort)(parsed.Address + regCount);
    }

    private static (ushort StartAddr, ushort Quantity) CalculateBatchRange(List<TagPoint> tags)
    {
        var minAddr = ushort.MaxValue;
        ushort maxEnd = 0;
        foreach (var tag in tags)
        {
            var parsed = ParseAddress(tag.Address);
            minAddr = Math.Min(minAddr, parsed.Address);
            maxEnd = Math.Max(maxEnd, GetEndAddress(tag));
        }
        return (minAddr, (ushort)(maxEnd - minAddr));
    }

    private static (byte FunctionCode, ushort Address) ParseAddress(string addressStr)
    {
        if (string.IsNullOrEmpty(addressStr) || addressStr.Length < 6)
            return (0x03, 0);

        var fcType = addressStr[0];
        byte fc = fcType switch
        {
            '0' => 0x01, // 线圈 FC01
            '1' => 0x02, // 离散输入 FC02
            '3' => 0x04, // 输入寄存器 FC04
            '4' => 0x03, // 保持寄存器 FC03
            _ => 0x03
        };

        if (ushort.TryParse(addressStr[1..], out var addr))
            return (fc, addr);
        return (fc, 0);
    }

    private TagValue ExtractTagValue(TagPoint tag, byte[] registers, int offset, DateTime now)
    {
        try
        {
            var parsed = ParseAddress(tag.Address);
            object value;

            if (parsed.FunctionCode is 0x01 or 0x02)
            {
                // 线圈/离散输入：每 bit 一个值
                var byteIdx = offset / 8;
                var bitIdx = offset % 8;
                value = byteIdx < registers.Length && (registers[byteIdx] & (1 << bitIdx)) != 0;
            }
            else
            {
                value = tag.DataType switch
                {
                    "Int16" when offset * 2 + 2 <= registers.Length =>
                        (short)BinaryPrimitives.ReadInt16BigEndian(registers.AsSpan(offset * 2)),
                    "UInt16" when offset * 2 + 2 <= registers.Length =>
                        BinaryPrimitives.ReadUInt16BigEndian(registers.AsSpan(offset * 2)),
                    "Int32" when offset * 2 + 4 <= registers.Length =>
                        BinaryPrimitives.ReadInt32BigEndian(registers.AsSpan(offset * 2)),
                    "Float32" when offset * 2 + 4 <= registers.Length =>
                        ReadFloat32(registers, offset * 2),
                    _ => (object)(short)0
                };
            }

            return new TagValue { TagId = tag.TagId, Value = value, Quality = QualityCode.Good, Timestamp = now };
        }
        catch
        {
            return new TagValue { TagId = tag.TagId, Value = 0, Quality = QualityCode.Bad, Timestamp = now };
        }
    }

    private async Task<TagValue> ReadSingleTagAsync(TagPoint tag, CancellationToken ct, DateTime now)
    {
        try
        {
            var parsed = ParseAddress(tag.Address);
            ushort quantity = tag.DataType is "Float32" or "Int32" ? (ushort)2 : (ushort)1;

            var request = BuildReadRequest(_config.UnitId, parsed.FunctionCode, parsed.Address, quantity);
            var response = await SendReceiveAsync(request, ct);
            var value = ConvertSingleValue(response, tag.DataType);

            return new TagValue { TagId = tag.TagId, Value = value, Quality = QualityCode.Good, Timestamp = now };
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "读取 {TagId} 失败", tag.TagId);
            return new TagValue { TagId = tag.TagId, Value = 0, Quality = QualityCode.Bad, Timestamp = now };
        }
    }

    private async Task<byte[]> ReadRegistersAsync(byte functionCode, ushort startAddr, ushort quantity, CancellationToken ct)
    {
        var request = BuildReadRequest(_config.UnitId, functionCode, startAddr, quantity);
        var response = await SendReceiveAsync(request, ct);
        if (response.Length < 2) throw new IOException("响应数据不足");
        var byteCount = response[1];
        if (response.Length < 2 + byteCount) throw new IOException("响应长度不匹配");
        return response[2..(2 + byteCount)];
    }

    private async Task EnsureConnectedAsync(CancellationToken ct)
    {
        if (_client is not null && _client.Connected && _stream is not null) return;

        // 重连频率限制（2 秒冷却）
        if ((DateTime.UtcNow - _lastReconnectAttempt).TotalSeconds < 2)
            throw new IOException("重连冷却中");
        _lastReconnectAttempt = DateTime.UtcNow;

        CloseConnection();

        try
        {
            _client = new TcpClient { NoDelay = true };
            _client.ReceiveTimeout = _config.TimeoutMs;
            _client.SendTimeout = _config.TimeoutMs;

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_config.TimeoutMs);
            await _client.ConnectAsync(_config.Host, _config.Port, cts.Token);
            _stream = _client.GetStream();
            _logger.LogInformation("Modbus 已连接: {Host}:{Port}", _config.Host, _config.Port);
        }
        catch
        {
            CloseConnection();
            throw;
        }
    }

    private async Task<byte[]> SendReceiveAsync(byte[] request, CancellationToken ct)
    {
        if (_stream is null) throw new IOException("未连接");

        _transactionId++;
        request[0] = (byte)(_transactionId >> 8);
        request[1] = (byte)(_transactionId & 0xFF);

        await _stream.WriteAsync(request, ct);
        await _stream.FlushAsync(ct);

        var header = new byte[7];
        await ReadExactAsync(header, ct);

        var length = (header[4] << 8) | header[5];
        if (length < 1 || length > 256) throw new IOException($"异常响应长度: {length}");

        var pdu = new byte[length - 1];
        await ReadExactAsync(pdu, ct);

        if (pdu.Length >= 2 && (pdu[0] & 0x80) != 0)
            throw new IOException($"Modbus 异常: 0x{pdu[1]:X2}");

        return pdu;
    }

    private async Task ReadExactAsync(byte[] buffer, CancellationToken ct)
    {
        if (_stream is null) throw new IOException("未连接");
        int offset = 0;
        while (offset < buffer.Length)
        {
            var read = await _stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct);
            if (read == 0) throw new IOException("连接关闭");
            offset += read;
        }
    }

    private byte[] BuildReadRequest(byte unitId, byte functionCode, ushort startAddr, ushort quantity)
    {
        var frame = new byte[12];
        frame[2] = 0; frame[3] = 0; // 协议 ID
        frame[4] = 0; frame[5] = 6; // 长度
        frame[6] = unitId;
        frame[7] = functionCode;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(8), startAddr);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(10), quantity);
        return frame;
    }

    private static object ConvertSingleValue(byte[] pdu, string dataType)
    {
        if (pdu.Length < 2) return (short)0;
        var byteCount = pdu[1];
        if (pdu.Length < 2 + byteCount || byteCount == 0) return (short)0;
        var data = pdu[2..(2 + byteCount)];

        return dataType switch
        {
            "Int16" => data.Length >= 2 ? BinaryPrimitives.ReadInt16BigEndian(data) : (short)0,
            "UInt16" => data.Length >= 2 ? BinaryPrimitives.ReadUInt16BigEndian(data) : (ushort)0,
            "Int32" => data.Length >= 4 ? BinaryPrimitives.ReadInt32BigEndian(data) : 0,
            "Float32" => data.Length >= 4 ? ReadFloat32(data, 0) : 0f,
            "Bool" => data.Length >= 1 ? (data[0] & 0x01) != 0 : false,
            _ => data.Length >= 2 ? BinaryPrimitives.ReadInt16BigEndian(data) : (short)0
        };
    }

    private static float ReadFloat32(byte[] data, int offset)
    {
        var bytes = new byte[4];
        bytes[0] = data[offset + 2]; bytes[1] = data[offset + 3];
        bytes[2] = data[offset]; bytes[3] = data[offset + 1];
        return BitConverter.ToSingle(bytes);
    }

    public Task WriteAsync(string tagId, object value, CancellationToken ct)
    {
        _logger.LogWarning("写操作暂未实现: {TagId} = {Value}", tagId, value);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { CloseConnection(); }
        finally { _gate.Release(); }
        SetStatus(DriverStatus.Disconnected);
    }

    private void CloseConnection()
    {
        _stream?.Dispose();
        _client?.Dispose();
        _stream = null;
        _client = null;
    }

    private void SetStatus(DriverStatus status, string? message = null)
    {
        if (Status == status) return;
        Status = status;
        StatusChanged?.Invoke(this, new DriverStatusChangedEventArgs(DriverId, status, message));
        _logger.LogInformation("驱动状态变更: {DriverId} -> {Status} {Message}", DriverId, status, message ?? "");
    }
}