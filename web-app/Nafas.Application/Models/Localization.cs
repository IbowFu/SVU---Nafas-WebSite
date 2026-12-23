using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nafas.Application.Models;

/// <summary>Values of AnalysisRecord.LocalizationStatus (same strings as the AI service's localization.status).</summary>
public static class LocalizationStatuses
{
    public const string Localized = "localized";
    public const string DiffuseNoBox = "diffuse_no_box";
    public const string Negative = "negative";
    public const string DetectorUnavailable = "detector_unavailable";

    public static bool IsKnown(string? status) =>
        status is Localized or DiffuseNoBox or Negative or DetectorUnavailable;
}

/// <summary>One box. Coordinates are FRACTIONS (0..1) of the original image, measured from its top-left corner.</summary>
public sealed record AiDetection(
    double X, double Y, double Width, double Height, double Confidence, string RegionAr, string RegionEn)
{
    /// <summary>Same acceptance rules as the browser widget, so a malformed box is dropped everywhere.</summary>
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

/// <summary>Detector card of /model-info. Experimental thresholds and metrics, not clinical performance indicators.</summary>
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

/// <summary>
/// Persistence + browser formats for localization. Stored JSON is camelCase and versioned implicitly by its fields;
/// the browser widget wants the AI service's own snake_case box keys.
/// </summary>
public static class LocalizationJson
{
    private static readonly JsonSerializerOptions Stored = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping   // keep Arabic readable in the DB
    };

    public static string Serialize(AiLocalization localization) => JsonSerializer.Serialize(localization, Stored);

    /// <summary>Never throws: unreadable or unknown data simply means "no localization to show".</summary>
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

    /// <summary>JSON array for the widget: [{x,y,width,height,confidence,region_ar,region_en}, ...].</summary>
    public static string ToWidgetJson(IEnumerable<AiDetection> detections) =>
        JsonSerializer.Serialize(
            detections.Where(d => d.IsValid).Select(d => new Dictionary<string, object>
            {
                ["x"] = d.X, ["y"] = d.Y, ["width"] = d.Width, ["height"] = d.Height, ["confidence"] = d.Confidence,
                ["region_ar"] = d.RegionAr, ["region_en"] = d.RegionEn
            }),
            new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}
