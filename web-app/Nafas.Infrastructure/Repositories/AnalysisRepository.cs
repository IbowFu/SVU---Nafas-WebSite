using Microsoft.EntityFrameworkCore;
using Nafas.Application.Abstractions;
using Nafas.Application.Models;
using Nafas.Domain.Entities;
using Nafas.Domain.Enums;
using Nafas.Infrastructure.Data;

namespace Nafas.Infrastructure.Repositories;

public sealed class AnalysisRepository : IAnalysisRepository
{
    private readonly NafasDbContext _db;

    public AnalysisRepository(NafasDbContext db) => _db = db;

    public async Task AddAsync(AnalysisRecord record, CancellationToken ct = default)
    {
        _db.Analyses.Add(record);
        await _db.SaveChangesAsync(ct);
    }

    public Task<bool> PublicCodeExistsAsync(string code, CancellationToken ct = default) =>
        _db.Analyses.AnyAsync(a => a.PublicCode == code, ct);

    /// <summary>Always scoped by user: a user can never load someone else's record.</summary>
    public Task<AnalysisRecord?> GetForUserAsync(Guid id, string userId, CancellationToken ct = default) =>
        _db.Analyses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId, ct);

    public async Task<PagedResult<AnalysisRecord>> QueryAsync(string userId, HistoryQuery query, CancellationToken ct = default)
    {
        var q = _db.Analyses.AsNoTracking().Where(a => a.UserId == userId);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim().ToUpperInvariant();
            q = q.Where(a => a.PublicCode.Contains(s));
        }
        if (query.Verdict is { } verdict) q = q.Where(a => a.Verdict == verdict);
        if (query.FromUtc is { } from) q = q.Where(a => a.CreatedAtUtc >= from);
        if (query.ToUtc is { } to) q = q.Where(a => a.CreatedAtUtc < to);

        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 50);

        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(a => a.CreatedAtUtc)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(ct);

        return new PagedResult<AnalysisRecord>(items, total, page, size);
    }

    public async Task<UserStats> GetUserStatsAsync(string userId, CancellationToken ct = default)
    {
        var mine = _db.Analyses.AsNoTracking().Where(a => a.UserId == userId);

        var total = await mine.CountAsync(ct);
        var pneumonia = await mine.CountAsync(a => a.Verdict == Verdict.Pneumonia, ct);
        var average = total == 0 ? 0d : await mine.AverageAsync(a => a.Confidence, ct);

        var since = DateTime.UtcNow.Date.AddDays(-29);
        var recent = await mine.Where(a => a.CreatedAtUtc >= since).Select(a => a.CreatedAtUtc).ToListAsync(ct);

        return new UserStats(total, pneumonia, total - pneumonia, average, FillDays(recent, since));
    }

    public async Task<GlobalStats> GetGlobalStatsAsync(CancellationToken ct = default)
    {
        var all = _db.Analyses.AsNoTracking();

        var total = await all.CountAsync(ct);
        var pneumonia = await all.CountAsync(a => a.Verdict == Verdict.Pneumonia, ct);

        var since = DateTime.UtcNow.Date.AddDays(-29);
        var recentQuery = all.Where(a => a.CreatedAtUtc >= since);
        var recent = await recentQuery.Select(a => a.CreatedAtUtc).ToListAsync(ct);
        var active = await recentQuery.Select(a => a.UserId).Distinct().CountAsync(ct);

        return new GlobalStats(total, pneumonia, total - pneumonia, active, FillDays(recent, since));
    }

    public async Task RemoveAsync(AnalysisRecord record, CancellationToken ct = default)
    {
        _db.Analyses.Remove(record);
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>One entry per day for the last 30 days (zeros included) so charts have no gaps.</summary>
    private static IReadOnlyList<DailyCount> FillDays(IEnumerable<DateTime> timestamps, DateTime firstDay)
    {
        var counts = timestamps
            .GroupBy(t => DateOnly.FromDateTime(t))
            .ToDictionary(g => g.Key, g => g.Count());

        var start = DateOnly.FromDateTime(firstDay);
        return Enumerable.Range(0, 30)
            .Select(i => start.AddDays(i))
            .Select(d => new DailyCount(d, counts.GetValueOrDefault(d)))
            .ToList();
    }
}
