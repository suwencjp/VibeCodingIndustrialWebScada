using IndustrialWebScada.Application;
using IndustrialWebScada.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.Infrastructure;

public class HistoryRepository : IHistoryRepository
{
    private readonly ScadaDbContext _db;
    private readonly ILogger<HistoryRepository> _logger;

    public HistoryRepository(ScadaDbContext db, ILogger<HistoryRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task EnsureCreatedAsync(CancellationToken ct = default)
    {
        await _db.Database.EnsureCreatedAsync(ct);
    }

    public async Task InsertBatchAsync(IEnumerable<HistoryRecord> records, CancellationToken ct = default)
    {
        await _db.HistoryRecords.AddRangeAsync(records, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<List<HistoryRecord>> QueryAsync(string tagId, DateTime from, DateTime to, int maxPoints = 1000, CancellationToken ct = default)
    {
        var query = _db.HistoryRecords
            .Where(h => h.TagId == tagId && h.Timestamp >= from && h.Timestamp <= to)
            .OrderBy(h => h.Timestamp);

        var count = await query.CountAsync(ct);
        if (count <= maxPoints)
            return await query.ToListAsync(ct);

        var step = count / maxPoints;
        return await query.Where((h, i) => i % step == 0).ToListAsync(ct);
    }

    public async Task<int> CleanupAsync(DateTime before, CancellationToken ct = default)
    {
        var records = await _db.HistoryRecords.Where(h => h.Timestamp < before).ToListAsync(ct);
        _db.HistoryRecords.RemoveRange(records);
        await _db.SaveChangesAsync(ct);
        return records.Count;
    }
}