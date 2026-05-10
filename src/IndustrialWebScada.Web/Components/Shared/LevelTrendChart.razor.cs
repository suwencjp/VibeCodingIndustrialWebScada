using IndustrialWebScada.Application;
using IndustrialWebScada.Core.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IndustrialWebScada.Web.Components.Shared;

/// <summary>
/// 液位趋势图组件 code-behind，避免 Razor 中嵌入复杂 JS 字符串导致引号冲突
/// </summary>
public partial class LevelTrendChart : ComponentBase, IDisposable
{
    [Parameter] public string StationId { get; set; } = "";

    [Inject] private TagValueStore Store { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private string _chartId = $"chart_{Guid.NewGuid():N}";
    private Timer? _timer;
    private readonly List<(DateTime Time, double Level)> _dataPoints = new();
    private bool _chartInitialized;
    private int _pointCount;

    protected override void OnInitialized()
    {
        _timer = new Timer(_ =>
        {
            var tagId = $"{StationId}.CURRENT_LEVEL";
            var val = Store.Get(tagId);
            if (val?.Value != null)
            {
                var level = PumpStatusHelper.ToDouble(val.Value);
                _dataPoints.Add((DateTime.Now, level));

                var cutoff = DateTime.Now.AddHours(-1);
                while (_dataPoints.Count > 0 && _dataPoints[0].Time < cutoff)
                    _dataPoints.RemoveAt(0);

                while (_dataPoints.Count > 3600)
                    _dataPoints.RemoveAt(0);

                _pointCount = _dataPoints.Count;
            }

            InvokeAsync(UpdateChart);
        }, null, 1000, 1000);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await InitChart();
            _chartInitialized = true;
        }
    }

    private async Task InitChart()
    {
        try
        {
            var jsCode = BuildInitJs();
            await JS.InvokeVoidAsync("eval", jsCode);
        }
        catch { /* JS runtime may not be ready */ }
    }

    private string BuildInitJs()
    {
        var cid = _chartId;
        // 使用 verbatim string 避免 Razor 引号冲突
        return "if(typeof echarts!=='undefined'&&document.getElementById('" + cid + "'))" +
            "{window['" + cid + "_inst']=echarts.init(document.getElementById('" + cid + "'),'dark');" +
            "window['" + cid + "_inst'].setOption({" +
            "backgroundColor:'transparent'," +
            "grid:{left:55,right:25,top:25,bottom:35}," +
            "tooltip:{trigger:'axis'," +
            "backgroundColor:'rgba(19,34,53,0.95)',borderColor:'#1f3a56'," +
            "textStyle:{color:'#e0e8f0',fontSize:12}}," +
            "xAxis:{type:'time'," +
            "axisLabel:{color:'#607890',fontSize:10}," +
            "axisLine:{lineStyle:{color:'#1f3a56'}}," +
            "splitLine:{show:true,lineStyle:{color:'#0f1d2e',type:'dashed'}}}," +
            "yAxis:{type:'value',name:'m'," +
            "nameTextStyle:{color:'#607890',fontSize:11}," +
            "axisLabel:{color:'#607890',fontSize:10}," +
            "axisLine:{lineStyle:{color:'#1f3a56'}}," +
            "splitLine:{show:true,lineStyle:{color:'#0f1d2e',type:'dashed'}}}," +
            "series:[{type:'line',showSymbol:false,smooth:true,sampling:'lttb'," +
            "lineStyle:{color:'#00e5ff',width:2,shadowColor:'rgba(0,229,255,0.4)',shadowBlur:8}," +
            "areaStyle:{color:new echarts.graphic.LinearGradient(0,0,0,1,[" +
            "{offset:0,color:'rgba(0,229,255,0.25)'}," +
            "{offset:0.5,color:'rgba(0,229,255,0.08)'}," +
            "{offset:1,color:'rgba(0,229,255,0.01)'}])}," +
            "data:[]}]});" +
            "window.addEventListener('resize',function(){if(window['" + cid + "_inst'])window['" + cid + "_inst'].resize();});}";
    }

    private async Task UpdateChart()
    {
        if (!_chartInitialized) return;
        try
        {
            var dataPoints = _dataPoints.Select(p =>
                $"[{new DateTimeOffset(p.Time).ToUnixTimeMilliseconds()},{p.Level:F3}]");
            var dataJson = string.Join(",", dataPoints);
            var cid = _chartId;
            var js = "var inst=window['" + cid + "_inst'];if(inst){inst.setOption({series:[{data:[" + dataJson + "]}]});}";
            await JS.InvokeVoidAsync("eval", js);
        }
        catch { /* ignore JS errors */ }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        try
        {
            var cid = _chartId;
            var js = "var inst=window['" + cid + "_inst'];if(inst){inst.dispose();delete window['" + cid + "_inst'];}";
            JS.InvokeVoidAsync("eval", js);
        }
        catch { }
    }
}