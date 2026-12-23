using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Nafas.Application.Abstractions;
using Nafas.Application.Models;
using Nafas.Application.ViewModels;
using Nafas.Domain.Enums;

namespace Nafas.Web.Pages;

public class HistoryModel : PageModel
{
    private readonly IAnalysisRepository _repo;

    public HistoryModel(IAnalysisRepository repo) => _repo = repo;

    public void OnGet() { }

    /// <summary>GET /History?handler=Data&amp;q=&amp;verdict=&amp;from=&amp;to=&amp;page=1</summary>
    public async Task<IActionResult> OnGetDataAsync(string? q, string? verdict, string? from, string? to, int page = 1, CancellationToken ct = default)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();

        Verdict? v = verdict?.ToLowerInvariant() switch
        {
            "pneumonia" => Verdict.Pneumonia,
            "normal" => Verdict.Normal,
            _ => null
        };

        var query = new HistoryQuery(
            Search: q,
            Verdict: v,
            FromUtc: ParseDay(from),
            ToUtc: ParseDay(to)?.AddDays(1),   // "to" is inclusive
            Page: page,
            PageSize: 12);

        var result = await _repo.QueryAsync(userId, query, ct);
        return new JsonResult(new HistoryPageViewModel(
            result.Items.Select(HistoryItemViewModel.From).ToList(), result.Total, result.Page, result.HasMore));
    }

    /// <summary>GET /History?handler=Stats</summary>
    public async Task<IActionResult> OnGetStatsAsync(CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Unauthorized();

        var s = await _repo.GetUserStatsAsync(userId, ct);
        return new JsonResult(new StatsViewModel(
            s.Total, s.Pneumonia, s.Normal, Math.Round(s.AverageConfidence, 4),
            s.Last30Days.Select(d => new StatsViewModel.DailyPoint(d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d.Count)).ToList()));
    }

    private static DateTime? ParseDay(string? value) =>
        DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d)
            ? d
            : null;
}
