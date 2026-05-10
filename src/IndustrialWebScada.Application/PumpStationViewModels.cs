using IndustrialWebScada.Core.Models;

namespace IndustrialWebScada.Application;

/// <summary>
/// 单台泵的运行数据视图模型
/// </summary>
public class PumpViewModel
{
    /// <summary>泵编号（1-4）</summary>
    public int PumpIndex { get; set; }

    /// <summary>泵运行状态</summary>
    public PumpState State { get; set; }

    /// <summary>远控信号</summary>
    public bool RemoteControl { get; set; }

    /// <summary>变频运行信号</summary>
    public bool VfdRunning { get; set; }

    /// <summary>变频故障信号</summary>
    public bool VfdFault { get; set; }

    /// <summary>泵故障信号</summary>
    public bool PumpFault { get; set; }

    /// <summary>手动启停指令状态</summary>
    public bool StartCommand { get; set; }

    /// <summary>当前运行时间-秒</summary>
    public double CurrentRunTimeSec { get; set; }

    /// <summary>当前运行时间-分</summary>
    public double CurrentRunTimeMin { get; set; }

    /// <summary>累计运行时间-秒</summary>
    public double AccRunTimeSec { get; set; }

    /// <summary>累计运行时间-分</summary>
    public double AccRunTimeMin { get; set; }

    /// <summary>运行频率给定</summary>
    public double FrequencySet { get; set; }

    /// <summary>运行频率反馈</summary>
    public double FrequencyFeedback { get; set; }

    /// <summary>泵电量</summary>
    public double Kwh { get; set; }

    /// <summary>
    /// 格式化的当前运行时间，如 "12分34秒"
    /// </summary>
    public string CurrentRunTimeDisplay =>
        $"{(int)CurrentRunTimeMin}分{(int)CurrentRunTimeSec}秒";

    /// <summary>
    /// 格式化的累计运行时间，如 "123时45分"
    /// </summary>
    public string AccRunTimeDisplay
    {
        get
        {
            var totalSec = AccRunTimeMin * 60 + AccRunTimeSec;
            var hours = (int)(totalSec / 3600);
            var mins = (int)((totalSec % 3600) / 60);
            return $"{hours}时{mins}分";
        }
    }
}

/// <summary>
/// 泵站完整数据视图模型，包含 4 台泵和公共参数
/// </summary>
public class PumpStationViewModel
{
    /// <summary>设备ID</summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>泵站名称</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>当前液位</summary>
    public double CurrentLevel { get; set; }

    /// <summary>控制模式（0=手动，1=水位控制）</summary>
    public int ControlMode { get; set; }

    /// <summary>控制模式显示文本</summary>
    public string ControlModeText => PumpStatusHelper.GetControlModeText(ControlMode);

    /// <summary>液位量程</summary>
    public double LevelRange { get; set; }

    /// <summary>泵控制数量</summary>
    public int PumpNum { get; set; }

    /// <summary>定时切换泵时间</summary>
    public double PumpSwitchTime { get; set; }

    /// <summary>启动超时时间</summary>
    public double StartFeedbackTimeout { get; set; }

    /// <summary>延时启动时间</summary>
    public double DelayTime { get; set; }

    /// <summary>4 个启泵液位（LEVEL_PUMP1_ON ~ LEVEL_PUMP4_ON）</summary>
    public double[] LevelPumpOn { get; set; } = new double[4];

    /// <summary>4 个停泵液位（LEVEL_PUMP1_OFF ~ LEVEL_PUMP4_OFF）</summary>
    public double[] LevelPumpOff { get; set; } = new double[4];

    /// <summary>4 台泵的运行数据</summary>
    public List<PumpViewModel> Pumps { get; set; } = new();

    /// <summary>是否有任意泵处于故障状态</summary>
    public bool HasFault => Pumps.Any(p => p.State == PumpState.Fault);

    /// <summary>在线运行的泵数量</summary>
    public int RunningCount => Pumps.Count(p => p.State == PumpState.Running);

    /// <summary>故障泵数量</summary>
    public int FaultCount => Pumps.Count(p => p.State == PumpState.Fault);

    /// <summary>数据最后更新时间</summary>
    public DateTime LastUpdate { get; set; }
}