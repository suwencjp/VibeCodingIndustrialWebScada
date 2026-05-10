using IndustrialWebScada.Core.Models;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.Application;

/// <summary>
/// 泵站数据服务，负责从 TagValueStore 读取实时数据并转换为泵站 ViewModel
/// </summary>
public class PumpStationService
{
    private readonly TagValueStore _store;
    private readonly ILogger<PumpStationService> _logger;

    public PumpStationService(TagValueStore store, ILogger<PumpStationService> logger)
    {
        _store = store;
        _logger = logger;
    }

    /// <summary>
    /// 获取所有泵站的视图模型
    /// </summary>
    /// <param name="stationDeviceIds">泵站设备ID列表</param>
    public List<PumpStationViewModel> GetAllStations(IEnumerable<string> stationDeviceIds)
    {
        return stationDeviceIds.Select(BuildStationViewModel).ToList();
    }

    /// <summary>
    /// 获取单个泵站的视图模型
    /// </summary>
    public PumpStationViewModel? GetStation(string deviceId)
    {
        return BuildStationViewModel(deviceId);
    }

    /// <summary>
    /// 从 TagValueStore 中读取泵站的所有数据点，构建完整的 ViewModel
    /// </summary>
    private PumpStationViewModel BuildStationViewModel(string deviceId)
    {
        var station = new PumpStationViewModel
        {
            DeviceId = deviceId,
            Name = GetTagValue(deviceId, "STATION_NAME")?.Value?.ToString() ?? deviceId,
            CurrentLevel = GetDouble(deviceId, "CURRENT_LEVEL"),
            ControlMode = GetInt(deviceId, "CONTROL_MODEL"),
            LevelRange = GetDouble(deviceId, "WATER_LEVEL_RANGE"),
            PumpNum = GetInt(deviceId, "PUMP_NUM"),
            PumpSwitchTime = GetDouble(deviceId, "PUMP_SWITCH_TIME"),
            StartFeedbackTimeout = GetDouble(deviceId, "PUMP_START_FEEDBACK_TIMEOUT"),
            DelayTime = GetDouble(deviceId, "DELAY_TIME"),
            LastUpdate = DateTime.Now
        };

        // 读取启泵液位和停泵液位
        for (int i = 0; i < 4; i++)
        {
            station.LevelPumpOn[i] = GetDouble(deviceId, $"LEVEL_PUMP{i + 1}_ON");
            station.LevelPumpOff[i] = GetDouble(deviceId, $"LEVEL_PUMP{i + 1}_OFF");
        }

        // 构建 4 台泵的数据
        for (int i = 1; i <= 4; i++)
        {
            var pumpFault = GetTagValue(deviceId, $"PUMP{i}_FAULT")?.Value;
            var vfdFault = GetTagValue(deviceId, $"PUMP{i}_VFD_FAULT")?.Value;
            var vfdRunning = GetTagValue(deviceId, $"PUMP{i}_VFD_RUNNING")?.Value;

            var pump = new PumpViewModel
            {
                PumpIndex = i,
                State = PumpStatusHelper.CalculateState(pumpFault, vfdFault, vfdRunning),
                RemoteControl = GetBool(deviceId, $"PUMP{i}_REMOTE"),
                VfdRunning = GetBool(deviceId, $"PUMP{i}_VFD_RUNNING"),
                VfdFault = GetBool(deviceId, $"PUMP{i}_VFD_FAULT"),
                PumpFault = GetBool(deviceId, $"PUMP{i}_FAULT"),
                StartCommand = GetBool(deviceId, $"PUMP{i}_START_C_M"),
                CurrentRunTimeSec = GetDouble(deviceId, $"PUMP{i}_CURRENT_RUN_TIME_SEC"),
                CurrentRunTimeMin = GetDouble(deviceId, $"PUMP{i}_CURRENT_RUN_TIME_MIN"),
                AccRunTimeSec = GetDouble(deviceId, $"PUMP{i}_ACC_RUN_TIME_SEC"),
                AccRunTimeMin = GetDouble(deviceId, $"PUMP{i}_ACC_RUN_TIME_MIN"),
                FrequencySet = GetDouble(deviceId, $"PUMP{i}_FREQUENCE_SET"),
                FrequencyFeedback = GetDouble(deviceId, $"PUMP{i}_FREQUENCE"),
                Kwh = GetDouble(deviceId, $"PUMP{i}_KWH")
            };

            station.Pumps.Add(pump);
        }

        return station;
    }

    /// <summary>
    /// 获取指定设备指定 TagId 的 TagValue
    /// </summary>
    private TagValue? GetTagValue(string deviceId, string tagName)
    {
        var tagId = $"{deviceId}.{tagName}";
        var result = _store.Get(tagId);
        return result;
    }

    /// <summary>
    /// 获取指定 Tag 的 double 值
    /// </summary>
    private double GetDouble(string deviceId, string tagName)
    {
        var val = GetTagValue(deviceId, tagName);
        return val != null ? PumpStatusHelper.ToDouble(val.Value) : 0;
    }

    /// <summary>
    /// 获取指定 Tag 的 int 值
    /// </summary>
    private int GetInt(string deviceId, string tagName)
    {
        var val = GetTagValue(deviceId, tagName);
        if (val?.Value is int i) return i;
        if (val?.Value is short s) return s;
        if (val?.Value is double d) return (int)d;
        if (val?.Value is float f) return (int)f;
        return 0;
    }

    /// <summary>
    /// 获取指定 Tag 的 bool 值
    /// </summary>
    private bool GetBool(string deviceId, string tagName)
    {
        var val = GetTagValue(deviceId, tagName);
        if (val?.Value is bool b) return b;
        if (val?.Value is int i) return i != 0;
        if (val?.Value is short s) return s != 0;
        if (val?.Value is double d) return d != 0;
        return false;
    }
}