using IndustrialWebScada.Core.Models;

namespace IndustrialWebScada.Application;

public interface IHistoryRepository
{
    Task InsertBatchAsync(IEnumerable<HistoryRecord> records, CancellationToken ct = default);
    Task<List<HistoryRecord>> QueryAsync(string tagId, DateTime from, DateTime to, int maxPoints = 1000, CancellationToken ct = default);
    Task<int> CleanupAsync(DateTime before, CancellationToken ct = default);
    Task EnsureCreatedAsync(CancellationToken ct = default);
}

public interface IAlarmRepository
{
    Task InsertAsync(AlarmRecord record, CancellationToken ct = default);
    Task<List<AlarmRecord>> GetActiveAsync(CancellationToken ct = default);
    Task<List<AlarmRecord>> QueryAsync(DateTime from, DateTime to, CancellationToken ct = default);
    Task AcknowledgeAsync(int recordId, string user, CancellationToken ct = default);
    Task EnsureCreatedAsync(CancellationToken ct = default);
}