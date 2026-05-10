using IndustrialWebScada.Core.Models;
using Microsoft.AspNetCore.Components;

namespace IndustrialWebScada.Web.Components.Shared;

/// <summary>
/// 泵状态图标组件，根据泵状态显示不同颜色的圆形图标
/// 绿色=停止，红色=运行，黄色=故障
/// </summary>
public partial class PumpStatusIcon : ComponentBase
{
    [Parameter] public PumpState State { get; set; }
    [Parameter] public int PumpIndex { get; set; }
    [Parameter] public double Frequency { get; set; }
    [Parameter] public bool Compact { get; set; } = true;
}