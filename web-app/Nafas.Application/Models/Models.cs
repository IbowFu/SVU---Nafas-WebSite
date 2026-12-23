namespace Nafas.Application.Models;

public sealed record AiPredictionResult(
    string Label,
    double Confidence,
    double ProbabilityPneumonia,
    double Threshold,
    bool Borderline,
    string HeatmapBase64,
    string HeatmapMediaType,
    double InferenceMs,
    string ModelVersion,
    // ---- additive (lesion localization); null when the AI service has no detector or is an older version ----
    AiLocalization? Localization = null,
    string? LocalizedImageBase64 = null,
    string? DetectorVersion = null);

public sealed record ProcessedImage(byte[] Bytes, int Width, int Height);

public sealed record ConfusionMatrix(int TrueNegative, int FalsePositive, int FalseNegative, int TruePositive);

public sealed record AiMetrics(
    double Accuracy,
    double Precision,
    double Recall,
    double Specificity,
    double F1,
    double RocAuc,
    int SampleCount,
    ConfusionMatrix? Confusion);

public sealed record AiModelInfo(
    string Name,
    string Version,
    string? Backbone,
    long Parameters,
    IReadOnlyList<int> InputShape,
    double Threshold,
    string? ThresholdPolicy,
    AiMetrics? Test,
    int TrainCount,
    int ValCount,
    int TestCount,
    string? TrainedAt,
    string? Dataset,
    string? IntendedPopulation,
    IReadOnlyList<string> Limitations,
    AiDetectorInfo? Detector = null);      // additive: the YOLO localization detector card (null = not reported)

public sealed record ReportData(
    string PublicCode,
    DateTime CreatedAtUtc,
    string Verdict,                 // "Normal" | "Pneumonia"
    double Confidence,
    double PneumoniaProbability,
    double Threshold,
    bool Borderline,
    int InferenceMs,
    string ModelVersion,
    byte[] OriginalImage,
    byte[] HeatmapImage,
    // ---- additive: lesion localization section of the PDF (all optional) ----
    byte[]? LocalizedImage = null,
    IReadOnlyList<AiDetection>? Detections = null,
    string? LocalizationStatus = null,
    bool ReviewRequired = false,
    bool SecondaryAttempted = false);

public sealed record DailyCount(DateOnly Date, int Count);

public sealed record UserStats(
    int Total,
    int Pneumonia,
    int Normal,
    double AverageConfidence,
    IReadOnlyList<DailyCount> Last30Days);

public sealed record GlobalStats(
    int TotalAnalyses,
    int Pneumonia,
    int Normal,
    int ActiveUsersLast30Days,
    IReadOnlyList<DailyCount> Last30Days);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public bool HasMore => (long)Page * PageSize < Total;
}

public sealed record HistoryQuery(
    string? Search = null,
    Nafas.Domain.Enums.Verdict? Verdict = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    int Page = 1,
    int PageSize = 12);

public sealed record AdminUserInfo(
    string Id,
    string Email,
    string DisplayName,
    string Role,
    bool IsLocked,
    DateTime CreatedAtUtc,
    int AnalysisCount);
