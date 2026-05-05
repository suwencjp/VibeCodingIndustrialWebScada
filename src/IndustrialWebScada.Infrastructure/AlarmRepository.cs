using IndustrialWebScada.Application;
using IndustrialWebScada.Core.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IndustrialWebScada.Infrastructure;

public class AlarmRepository : IAlarmRepository
{
    private readonly ScadaDbContext _db;
    private readonly ILogger<AlarmRepository> _logger;

    public AlarmRepository(ScadaDbContext db, ILogger<AlarmRepository> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task EnsureCreatedAsync(CancellationToken ct = default)
    {
        await _db.Database.EnsureCreatedAsync(ct);
    }

    public async Task InsertAsync(AlarmRecord record, CancellationToken ct = default)
    {
        await _db.AlarmRecords.AddAsync(record, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<List<AlarmRecord>> GetActiveAsync(CancellationToken ct = default)
    {
        return await _db.AlarmRecords
            .Where(a => !a.IsAcknowledged && !a.IsCleared)
            .OrderByDescending(a => a.Timestamp)
            .ToListAsync(ct);
    }

    public async Task<List<AlarmRecord>> QueryAsync(DateTime from, DateTime to, CancellationToken ct = default)
    {
        return await _db.AlarmRecords
            .Where(a => a.Timestamp >= from && a.Timestamp <= to)
            .OrderByDescending(a => a.Timestamp)
            .ToListAsync(ct);
    }

    public async Task AcknowledgeAsync(int recordId, string user, CancellationToken ct = default)
    {
        var record = await _db.AlarmRecords.FindAsync(new object[] { recordId }, ct);
        if (record is not null)
        {
            record.IsAcknowledged = true;
            record.AckTime = DateTime.UtcNow;
            record.AckUser = user;
            await _db.SaveChangesAsync(ct);
        }
    }
}