using Nafas.Domain.Entities;
using Nafas.Domain.Enums;

namespace Nafas.Application.ViewModels;

/// <summary>Shape returned by the History JSON endpoint (camelCased by ASP.NET).</summary>
public sealed record HistoryItemViewModel(
    Guid Id,
    string Code,
    DateTime CreatedAtUtc,
    string Verdict,          // "normal" | "pneumonia"  (css/i18n key)
    double Confidence,
    double Probability,
    bool Borderline,
    string OriginalUrl,
    string HeatmapUrl)
{
    public static HistoryItemViewModel From(AnalysisRecord r) => new(
        r.Id,
        r.PublicCode,
        DateTime.SpecifyKind(r.CreatedAtUtc, DateTimeKind.Utc),
        r.Verdict == Domain.Enums.Verdict.Pneumonia ? "pneumonia" : "normal",
        Math.Round(r.Confidence, 4),
        Math.Round(r.PneumoniaProbability, 4),
        r.Borderline,
        $"/files/original/{r.Id}",
        $"/files/heatmap/{r.Id}");
}

public sealed record HistoryPageViewModel(
    IReadOnlyList<HistoryItemViewModel> Items,
    int Total,
    int Page,
    bool HasMore);

public sealed record StatsViewModel(
    int Total,
    int Pneumonia,
    int Normal,
    double AverageConfidence,
    IReadOnlyList<StatsViewModel.DailyPoint> Daily)
{
    public sealed record DailyPoint(string Date, int Count);
}
