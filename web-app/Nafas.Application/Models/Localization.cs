using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nafas.Application.Models;

public static class LocalizationStatuses
{
    public const string Localized = "localized";
    public const string DiffuseNoBox = "diffuse_no_box";
    public const string Negative = "negative";
    public const string DetectorUnavailable = "detector_unavailable";

    public static bool IsKnown(string? status) =>
        status is Localized or DiffuseNoBox or Negative or DetectorUnavailable;
}

public sealed record AiDetection(
    double X, double Y, double Width, double Height, double Confidence, string RegionAr, string RegionEn)
{
        public bool IsValid =>
        double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) && double.IsFinite(Height) && double.IsFinite(Confidence)
        && X >= 0 && Y >= 0 && Width > 0 && Height > 0
        && X + Width <= 1.000001 && Y + Height <= 1.000001
        && Confidence is >= 0 and <= 1;
}

public sealed record AiLocalization(
    string Status,
    bool ClassifierPositive,
    IReadOnlyList<AiDetection> Detections,
    bool SecondaryAttempted,
    bool ReviewRequired,
    string? Warning)
{
    public bool HasBoxes => Detections.Count > 0;
}

public sealed record AiDetectorInfo(
    bool IsAvailable,
    string? Runtime,
    string? Version,
    string? Architecture,
    int ImgSize,
    double ConfThreshold,
    double IouThreshold,
    IReadOnlyDictionary<string, double> Metrics,
    string? Dataset,
    string? TrainedAt,
    IReadOnlyList<string> Limitations);

public static class LocalizationJson
{
    private static readonly JsonSerializerOptions Stored = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping       };

    public static string Serialize(AiLocalization localization) => JsonSerializer.Serialize(localization, Stored);

        public static AiLocalization? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var raw = JsonSerializer.Deserialize<AiLocalization>(json, Stored);
            if (raw is null || !LocalizationStatuses.IsKnown(raw.Status)) return null;
            var boxes = (raw.Detections ?? Array.Empty<AiDetection>()).Where(d => d is not null && d.IsValid).ToList();
            return raw with { Detections = boxes };
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

        public static string ToWidgetJson(IEnumerable<AiDetection> detections) =>
        JsonSerializer.Serialize(
            detections.Where(d => d.IsValid).Select(d => new Dictionary<string, object>
            {
                ["x"] = d.X, ["y"] = d.Y, ["width"] = d.Width, ["height"] = d.Height, ["confidence"] = d.Confidence,
                ["region_ar"] = d.RegionAr, ["region_en"] = d.RegionEn
            }),
            new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}
