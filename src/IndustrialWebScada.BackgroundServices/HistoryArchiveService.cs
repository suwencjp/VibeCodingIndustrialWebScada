using IndustrialWebScada.Application;
using IndustrialWebScada.Core.Configuration;
using IndustrialWebScada.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.BackgroundServices;

public class HistoryArchiveService : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly TagValueStore _store;
    private readonly ScadaConfig _config;
    private readonly ILogger<HistoryArchiveService> _logger;

    public HistoryArchiveService(
        IServiceProvider sp,
        TagValueStore store,
        ScadaConfig config,
        ILogger<HistoryArchiveService> logger)
    {
        _sp = sp;
        _store = store;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _logger.LogInformation("历史归档服务启动, 间隔 {Interval}s", _config.History.ArchiveIntervalSeconds);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var snapshot = _store.GetAll();
                var historyRecords = new List<HistoryRecord>();

                foreach (var (tagId, tagValue) in snapshot)
                {
                    if (tagValue.Quality != QualityCode.Good || tagValue.Value is null)
                        continue;

                    if (!double.TryParse(tagValue.Value.ToString(), out var numericValue))
                        continue;

                    historyRecords.Add(new HistoryRecord
                    {
                        TagId = tagId,
                        Value = numericValue,
                        Quality = tagValue.Quality,
                        Timestamp = tagValue.Timestamp
                    });
                }

                if (historyRecords.Count > 0)
                {
                    using var scope = _sp.CreateScope();
                    var historyRepo = scope.ServiceProvider.GetRequiredService<IHistoryRepository>();
                    await historyRepo.InsertBatchAsync(historyRecords, ct);
                    _logger.LogDebug("归档 {Count} 条历史记录", historyRecords.Count);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "历史归档异常");
            }

            await Task.Delay(_config.History.ArchiveIntervalSeconds * 1000, ct);
        }
    }
}