using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Nafas.Application.Abstractions;
using Nafas.Application.Exceptions;
using Nafas.Application.Models;
using Polly.Timeout;

namespace Nafas.Infrastructure.Ai;

/// <summary>
/// Typed HttpClient for the Python service. Timeout + retry live in the HttpClient pipeline
/// (see DependencyInjection). The request body is a ByteArrayContent, so retries can re-send it.
/// </summary>
public sealed class AiServiceClient : IAiServiceClient
{
    private const string ModelInfoCacheKey = "ai:model-info";

    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly ILogger<AiServiceClient> _log;

    public AiServiceClient(HttpClient http, IMemoryCache cache, ILogger<AiServiceClient> log)
    {
        _http = http;
        _cache = cache;
        _log = log;
    }

    // ---------------------------------------------------------------- predict
    public async Task<AiPredictionResult> PredictAsync(byte[] image, string fileName, CancellationToken ct = default)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(image);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", fileName);

        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync("predict", content, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // the user left the page: not an AI failure
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or TimeoutRejectedException)
        {
            _log.LogError(ex, "AI service unreachable or timed out.");
            throw new AnalysisException(AnalysisErrorCodes.AiUnavailable, "AI service unreachable.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw await MapErrorAsync(response, ct);

            PredictDto? dto;
            try
            {
                dto = await response.Content.ReadFromJsonAsync<PredictDto>(ct);
            }
            catch (JsonException ex)
            {
                throw new AnalysisException(AnalysisErrorCodes.AiBadResponse, "Invalid JSON from AI service.", ex);
            }

            if (dto is null || string.IsNullOrEmpty(dto.Label) || string.IsNullOrEmpty(dto.HeatmapBase64))
                throw new AnalysisException(AnalysisErrorCodes.AiBadResponse, "Incomplete response from AI service.");

            return new AiPredictionResult(
                dto.Label, dto.Confidence, dto.ProbabilityPneumonia, dto.Threshold, dto.Borderline,
                dto.HeatmapBase64, dto.HeatmapMediaType ?? "image/jpeg", dto.InferenceMs,
                dto.ModelVersion ?? "unknown",
                MapLocalization(dto.Localization), dto.LocalizedImageBase64, dto.DetectorVersion);
        }
    }

    /// <summary>
    /// Lenient on purpose: localization is optional extra information. Anything unexpected (older AI service, unknown
    /// status, malformed boxes) yields null / fewer boxes, and never fails the classification.
    /// </summary>
    internal static AiLocalization? MapLocalization(LocalizationDto? dto)
    {
        if (dto is null || !LocalizationStatuses.IsKnown(dto.Status)) return null;

        var boxes = new List<AiDetection>();
        if (dto.Status == LocalizationStatuses.Localized)
        {
            foreach (var d in dto.Detections ?? new List<DetectionDto>())
            {
                var box = new AiDetection(d.X, d.Y, d.Width, d.Height, d.Confidence, d.RegionAr ?? string.Empty, d.RegionEn ?? string.Empty);
                if (box.IsValid) boxes.Add(box);
            }
            if (boxes.Count == 0) return null;               // "localized" without a usable box: treat as no information
        }

        return new AiLocalization(dto.Status, dto.ClassifierPositive, boxes, dto.SecondaryAttempted, dto.ReviewRequired, dto.Warning);
    }

    private async Task<AnalysisException> MapErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        string? code = null;
        try
        {
            var err = await response.Content.ReadFromJsonAsync<ErrorDto>(ct);
            code = err?.Error?.Code;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            // body was not our error shape; fall through
        }

        _log.LogWarning("AI service returned {Status} ({Code}).", (int)response.StatusCode, code);

        // 4xx validation problems are the user's to fix; auth/5xx/unknown mean the service is unusable.
        var userFixable = (int)response.StatusCode is >= 400 and < 500
                          && response.StatusCode != HttpStatusCode.Unauthorized
                          && code is not null
                          && AnalysisErrorCodes.All.Contains(code);

        return userFixable
            ? new AnalysisException(code!)
            : new AnalysisException(AnalysisErrorCodes.AiUnavailable, $"AI service returned {(int)response.StatusCode}.");
    }

    // ------------------------------------------------------------- model info
    public async Task<AiModelInfo?> GetModelInfoAsync(CancellationToken ct = default)
    {
        return await _cache.GetOrCreateAsync(ModelInfoCacheKey, async entry =>
        {
            var info = await FetchModelInfoAsync(ct);
            // Successful lookups are cached for a while; failures only briefly so recovery is quick.
            entry.AbsoluteExpirationRelativeToNow = info is null ? TimeSpan.FromSeconds(20) : TimeSpan.FromMinutes(10);
            return info;
        });
    }

    private async Task<AiModelInfo?> FetchModelInfoAsync(CancellationToken ct)
    {
        // The landing page calls this, so it must never hang when the AI service is down.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            using var response = await _http.GetAsync("model-info", cts.Token);
            if (!response.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cts.Token));
            return ParseModelInfo(doc.RootElement);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or TimeoutRejectedException or JsonException)
        {
            _log.LogWarning(ex, "Could not read /model-info from the AI service.");
            return null;
        }
    }

    internal static AiModelInfo ParseModelInfo(JsonElement root)
    {
        var arch = Obj(root, "architecture");
        var split = Obj(root, "split");
        var test = Obj(Obj(Obj(root, "metrics"), "test"), "at_selected_threshold");
        var testRoot = Obj(Obj(root, "metrics"), "test");

        AiMetrics? metrics = null;
        if (test.ValueKind == JsonValueKind.Object)
        {
            ConfusionMatrix? cm = null;
            if (test.TryGetProperty("confusion_matrix", out var m) && m.ValueKind == JsonValueKind.Array && m.GetArrayLength() == 2)
            {
                var r0 = m[0];
                var r1 = m[1];
                cm = new ConfusionMatrix(r0[0].GetInt32(), r0[1].GetInt32(), r1[0].GetInt32(), r1[1].GetInt32());
            }

            metrics = new AiMetrics(
                Dbl(test, "accuracy"), Dbl(test, "precision"), Dbl(test, "recall"), Dbl(test, "specificity"),
                Dbl(test, "f1"), Dbl(testRoot, "roc_auc"), (int)Dbl(testRoot, "n"), cm);
        }

        var shape = new List<int>();
        if (arch.ValueKind == JsonValueKind.Object && arch.TryGetProperty("input_shape", out var sh) && sh.ValueKind == JsonValueKind.Array)
            shape.AddRange(sh.EnumerateArray().Select(e => e.GetInt32()));

        var limitations = new List<string>();
        if (root.TryGetProperty("limitations", out var lim) && lim.ValueKind == JsonValueKind.Array)
            limitations.AddRange(lim.EnumerateArray().Select(e => e.GetString() ?? string.Empty).Where(s => s.Length > 0));

        return new AiModelInfo(
            Str(root, "name") ?? "Nafas",
            Str(root, "version") ?? "unknown",
            Str(arch, "backbone"),
            (long)Dbl(arch, "parameters"),
            shape,
            Dbl(root, "threshold"),
            Str(root, "threshold_policy"),
            metrics,
            (int)Dbl(split, "train"), (int)Dbl(split, "val"), (int)Dbl(split, "test"),
            Str(root, "trained_at"),
            Str(root, "dataset"),
            Str(root, "intended_population"),
            limitations,
            ParseDetector(Obj(root, "detector")));
    }

    /// <summary>The optional "detector" block of /model-info (absent on an older AI service => null).</summary>
    internal static AiDetectorInfo? ParseDetector(JsonElement d)
    {
        if (d.ValueKind != JsonValueKind.Object) return null;

        var metrics = new Dictionary<string, double>();
        var m = Obj(d, "metrics");
        if (m.ValueKind == JsonValueKind.Object)
            foreach (var p in m.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Number))
                metrics[p.Name] = p.Value.GetDouble();

        var limits = new List<string>();
        if (d.TryGetProperty("limitations", out var lim) && lim.ValueKind == JsonValueKind.Array)
            limits.AddRange(lim.EnumerateArray().Select(e => e.GetString() ?? string.Empty).Where(x => x.Length > 0));

        return new AiDetectorInfo(
            d.TryGetProperty("is_available", out var av) && av.ValueKind == JsonValueKind.True,
            Str(d, "runtime"), Str(d, "version"), Str(d, "architecture"),
            (int)Dbl(d, "img_size"), Dbl(d, "conf_threshold"), Dbl(d, "iou_threshold"),
            metrics, Str(d, "dataset"), Str(d, "trained_at"), limits);
    }

    private static JsonElement Obj(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

    private static double Dbl(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble() : 0d;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    // -------------------------------------------------------------------- DTOs
    private sealed class PredictDto
    {
        [JsonPropertyName("label")] public string Label { get; set; } = string.Empty;
        [JsonPropertyName("confidence")] public double Confidence { get; set; }
        [JsonPropertyName("probability_pneumonia")] public double ProbabilityPneumonia { get; set; }
        [JsonPropertyName("threshold")] public double Threshold { get; set; }
        [JsonPropertyName("borderline")] public bool Borderline { get; set; }
        [JsonPropertyName("heatmap_base64")] public string HeatmapBase64 { get; set; } = string.Empty;
        [JsonPropertyName("heatmap_media_type")] public string? HeatmapMediaType { get; set; }
        [JsonPropertyName("inference_ms")] public double InferenceMs { get; set; }
        [JsonPropertyName("model_version")] public string? ModelVersion { get; set; }

        // additive fields (absent from an older AI service)
        [JsonPropertyName("localization")] public LocalizationDto? Localization { get; set; }
        [JsonPropertyName("localized_image_base64")] public string? LocalizedImageBase64 { get; set; }
        [JsonPropertyName("detector_version")] public string? DetectorVersion { get; set; }
    }

    internal sealed class LocalizationDto
    {
        [JsonPropertyName("status")] public string Status { get; set; } = string.Empty;
        [JsonPropertyName("classifier_positive")] public bool ClassifierPositive { get; set; }
        [JsonPropertyName("detections")] public List<DetectionDto>? Detections { get; set; }
        [JsonPropertyName("secondary_attempted")] public bool SecondaryAttempted { get; set; }
        [JsonPropertyName("review_required")] public bool ReviewRequired { get; set; }
        [JsonPropertyName("warning")] public string? Warning { get; set; }
    }

    internal sealed class DetectionDto
    {
        [JsonPropertyName("x")] public double X { get; set; }
        [JsonPropertyName("y")] public double Y { get; set; }
        [JsonPropertyName("width")] public double Width { get; set; }
        [JsonPropertyName("height")] public double Height { get; set; }
        [JsonPropertyName("confidence")] public double Confidence { get; set; }
        [JsonPropertyName("region_ar")] public string? RegionAr { get; set; }
        [JsonPropertyName("region_en")] public string? RegionEn { get; set; }
    }

    private sealed class ErrorDto
    {
        [JsonPropertyName("error")] public ErrorBody? Error { get; set; }
    }

    private sealed class ErrorBody
    {
        [JsonPropertyName("code")] public string? Code { get; set; }
    }
}
