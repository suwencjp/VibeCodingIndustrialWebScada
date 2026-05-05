using IndustrialWebScada.Application;
using IndustrialWebScada.Core.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.BackgroundServices;

public class AlarmMonitorService : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly TagValueStore _store;
    private readonly AlarmEngine _alarmEngine;
    private readonly IHubContext<ScadaHub> _hubContext;
    private readonly ILogger<AlarmMonitorService> _logger;

    public AlarmMonitorService(
        IServiceProvider sp,
        TagValueStore store,
        AlarmEngine alarmEngine,
        IHubContext<ScadaHub> hubContext,
        ILogger<AlarmMonitorService> logger)
    {
        _sp = sp;
        _store = store;
        _alarmEngine = alarmEngine;
        _hubContext = hubContext;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _logger.LogInformation("报警监控服务启动");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var snapshot = _store.GetAll();
                var alarmRecords = _alarmEngine.Evaluate(snapshot);

                foreach (var record in alarmRecords)
                {
                    using var scope = _sp.CreateScope();
                    var alarmRepo = scope.ServiceProvider.GetRequiredService<IAlarmRepository>();
                    await alarmRepo.InsertAsync(record, ct);

                    await _hubContext.Clients.All.SendAsync("AlarmUpdate", new
                    {
                        record.Id,
                        record.TagId,
                        record.RuleId,
                        Type = record.Type.ToString(),
                        Severity = record.Severity.ToString(),
                        record.Message,
                        record.TriggerValue,
                        record.Threshold,
                        Timestamp = record.Timestamp.ToString("O"),
                        record.IsCleared
                    }, ct);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "报警监控异常");
            }

            await Task.Delay(1000, ct);
        }
    }
}