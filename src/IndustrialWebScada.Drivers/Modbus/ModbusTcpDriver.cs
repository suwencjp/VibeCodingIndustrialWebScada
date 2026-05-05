using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Drivers;
using IndustrialWebScada.Core.Events;
using IndustrialWebScada.Core.Models;
using Microsoft.Extensions.Logging;
using System.Net.Sockets;

namespace IndustrialWebScada.Drivers.Modbus;

public class ModbusTcpDriver : IProtocolDriver
{
    private readonly ILogger<ModbusTcpDriver> _logger;
    private ModbusTcpDriverConfig _config = null!;
    private readonly SemaphoreSlim _lock = new(1, 1);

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
        SetStatus(DriverStatus.Connected);
        _logger.LogInformation("Modbus 驱动已初始化: {Host}:{Port}", _config.Host, _config.Port);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<TagValue>> PollAsync(IReadOnlyList<TagPoint> points, CancellationToken ct)
    {
        var results = new List<TagValue>();
        var now = DateTime.UtcNow;

        await _lock.WaitAsync(ct);
        try
        {
            // 每次轮询创建一个新连接，读取所有点位后关闭
            // 这样可以兼容那些响应后立即断开连接的模拟器
            using var tcpClient = new TcpClient();
            tcpClient.ReceiveTimeout = _config.TimeoutMs;
            tcpClient.SendTimeout = _config.TimeoutMs;
            tcpClient.NoDelay = true;

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(_config.TimeoutMs);
                await tcpClient.ConnectAsync(_config.Host, _config.Port, cts.Token);
                _logger.LogDebug("轮询连接已建立");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Modbus 连接失败");
                // 连接失败，所有点位返回 Bad
                return points.Select(p => new TagValue
                {
                    TagId = p.TagId,
                    Value = 0,
                    Quality = QualityCode.Bad,
                    Timestamp = now
                }).ToList();
            }

            using var stream = tcpClient.GetStream();

            foreach (var point in points)
            {
                var tv = new TagValue
                {
                    TagId = point.TagId,
                    Value = 0,
                    Quality = QualityCode.Bad,
                    Timestamp = now
                };

                try
                {
                    var value = await ReadPointAsync(stream, point, ct);
                    tv.Value = value;
                    tv.Quality = QualityCode.Good;
                    _logger.LogTrace("读取成功 {TagId} = {Value}", point.TagId, value);
                }
                catch (IOException)
                {
                    // 如果在读取过程中断连，直接抛出，终止本次轮询
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning("读取点位 {TagId} 失败: {Message}", point.TagId, ex.Message);
                }
                results.Add(tv);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "轮询周期异常");
            // 如果连接中断，补充缺失的点位结果
            if (results.Count < points.Count)
            {
                var readIds = results.Select(r => r.TagId).ToHashSet();
                foreach (var p in points.Where(p => !readIds.Contains(p.TagId)))
                {
                    results.Add(new TagValue
                    {
                        TagId = p.TagId,
                        Value = 0,
                        Quality = QualityCode.Bad,
                        Timestamp = now
                    });
                }
            }
        }
        finally
        {
            _lock.Release();
        }

        return results;
    }

    private async Task<object> ReadPointAsync(NetworkStream stream, TagPoint point, CancellationToken ct)
    {
        ushort startAddress = ushort.Parse(point.Address);
        ushort quantity = (ushort)(point.DataType is "Float32" or "Int32" ? 2 : 1);

        var request = BuildReadRequest(_config.UnitId, 0x03, startAddress, quantity);
        var response = await SendReceiveAsync(stream, request, ct);
        return ConvertValue(response, point.DataType);
    }

    private static byte[] BuildReadRequest(byte unitId, byte functionCode, ushort startAddress, ushort quantity)
    {
        var frame = new byte[12];
        var transactionId = (ushort)Random.Shared.Next(0, ushort.MaxValue);
        frame[0] = (byte)(transactionId >> 8);
        frame[1] = (byte)(transactionId & 0xFF);
        frame[2] = 0; frame[3] = 0;
        frame[4] = 0; frame[5] = 6;
        frame[6] = unitId;
        frame[7] = functionCode;
        frame[8] = (byte)(startAddress >> 8);
        frame[9] = (byte)(startAddress & 0xFF);
        frame[10] = (byte)(quantity >> 8);
        frame[11] = (byte)(quantity & 0xFF);
        return frame;
    }

    private async Task<byte[]> SendReceiveAsync(NetworkStream stream, byte[] request, CancellationToken ct)
    {
        await stream.WriteAsync(request, ct);
        await stream.FlushAsync(ct);

        // MBAP header: [0-1] Transaction ID, [2-3] Protocol ID, [4-5] Length, [6] Unit ID
        var header = new byte[7];
        await ReadExactAsync(stream, header, ct);

        var length = (header[4] << 8) | header[5];
        if (length < 1 || length > 256) throw new IOException($"异常响应长度: {length}");

        // length 包含 Unit ID，Unit ID 已在 header[6]，只需再读 length-1 字节的 PDU
        var pduLength = length - 1;
        if (pduLength < 1) throw new IOException($"异常 PDU 长度: {pduLength}");

        var response = new byte[pduLength];
        await ReadExactAsync(stream, response, ct);

        // response 是纯 PDU: [0]=FunctionCode, [1]=ByteCount, [2..]=Data
        if (response.Length >= 2 && (response[0] & 0x80) != 0)
        {
            var exCode = response.Length >= 2 ? response[1] : (byte)0;
            throw new Exception($"Modbus 异常: 功能码=0x{response[0]:X2}, 异常码=0x{exCode:X2}");
        }

        return response;
    }

    private async Task ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct);
            if (read == 0) throw new IOException("连接已关闭");
            offset += read;
        }
    }

    // response 是纯 PDU: [0]=FunctionCode, [1]=ByteCount, [2..]=Data
    private static object ConvertValue(byte[] response, string dataType)
    {
        if (response.Length < 2) return dataType == "Bool" ? false : (short)0;
        var byteCount = response[1];
        if (response.Length < 2 + byteCount || byteCount == 0) return dataType == "Bool" ? false : (short)0;
        var data = response[2..(2 + byteCount)];

        return dataType switch
        {
            "Int16" => data.Length >= 2 ? (short)((data[0] << 8) | data[1]) : (short)0,
            "Int32" => data.Length >= 4 ? (int)((data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3]) : 0,
            "UInt16" => data.Length >= 2 ? (ushort)((data[0] << 8) | data[1]) : (ushort)0,
            "Float32" => data.Length >= 4 ? ReadFloat32(data) : 0f,
            "Bool" => data.Length >= 2 ? (data[1] & 0x01) != 0 : false,
            _ => data.Length >= 2 ? (short)((data[0] << 8) | data[1]) : (short)0
        };
    }

    private static float ReadFloat32(byte[] data)
    {
        var bytes = new byte[4];
        bytes[0] = data[2]; bytes[1] = data[3];
        bytes[2] = data[0]; bytes[3] = data[1];
        return BitConverter.ToSingle(bytes);
    }

    public Task WriteAsync(string tagId, object value, CancellationToken ct)
    {
        _logger.LogInformation("写值 {TagId} = {Value} (暂未实现)", tagId, value);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct)
    {
        SetStatus(DriverStatus.Disconnected);
        return Task.CompletedTask;
    }

    private void SetStatus(DriverStatus status, string? message = null)
    {
        Status = status;
        StatusChanged?.Invoke(this, new DriverStatusChangedEventArgs(DriverId, status, message));
    }
}