using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nafas.Application.Abstractions;
using Nafas.Application.Exceptions;
using Nafas.Application.Models;
using Nafas.Application.Options;
using Nafas.Domain.Entities;
using Nafas.Domain.Enums;

namespace Nafas.Application.Services;

/// <summary>
/// Upload flow: validate -> sanitize -> AI service -> store files -> persist record.
/// If persisting fails after files were written, the files are removed again.
/// </summary>
public sealed class AnalysisService : IAnalysisService
{
    private readonly IImageProcessor _processor;
    private readonly IAiServiceClient _ai;
    private readonly IImageStorage _storage;
    private readonly IAnalysisRepository _repo;
    private readonly UploadOptions _upload;
    private readonly ILogger<AnalysisService> _log;

    public AnalysisService(
        IImageProcessor processor,
        IAiServiceClient ai,
        IImageStorage storage,
        IAnalysisRepository repo,
        IOptions<UploadOptions> upload,
        ILogger<AnalysisService> log)
    {
        _processor = processor;
        _ai = ai;
        _storage = storage;
        _repo = repo;
        _upload = upload.Value;
        _log = log;
    }

    public async Task<AnalysisRecord> AnalyzeAsync(string userId, byte[] upload, CancellationToken ct = default)
    {
        if (upload.Length == 0)
            throw new AnalysisException(AnalysisErrorCodes.EmptyFile);
        if (upload.Length > _upload.MaxFileBytes)
            throw new AnalysisException(AnalysisErrorCodes.FileTooLarge);

        var processed = _processor.Sanitize(upload);

        var ai = await _ai.PredictAsync(processed.Bytes, "xray.png", ct);

        var verdict = ai.Label.ToUpperInvariant() switch
        {
            "PNEUMONIA" => Verdict.Pneumonia,
            "NORMAL" => Verdict.Normal,
            _ => throw new AnalysisException(AnalysisErrorCodes.AiBadResponse, $"Unknown label '{ai.Label}'.")
        };

        byte[] heatmap;
        try
        {
            heatmap = Convert.FromBase64String(ai.HeatmapBase64);
        }
        catch (FormatException ex)
        {
            throw new AnalysisException(AnalysisErrorCodes.AiBadResponse, "Heatmap is not valid base64.", ex);
        }

        // Optional: the image with the detector's boxes (for the PDF). A bad payload never fails the analysis.
        byte[]? localized = null;
        if (!string.IsNullOrEmpty(ai.LocalizedImageBase64))
        {
            try { localized = Convert.FromBase64String(ai.LocalizedImageBase64); }
            catch (FormatException) { _log.LogWarning("Ignoring an invalid localized image from the AI service."); }
        }

        var heatExt = ai.HeatmapMediaType.Contains("png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";

        string? originalPath = null;
        string? heatmapPath = null;
        string? localizedPath = null;
        try
        {
            originalPath = await _storage.SaveAsync(userId, "original", processed.Bytes, ".png", ct);
            heatmapPath = await _storage.SaveAsync(userId, "heatmap", heatmap, heatExt, ct);
            if (localized is { Length: > 0 })
                localizedPath = await _storage.SaveAsync(userId, "localized", localized, ".jpg", ct);

            var record = new AnalysisRecord
            {
                PublicCode = await NewUniqueCodeAsync(ct),
                UserId = userId,
                CreatedAtUtc = DateTime.UtcNow,
                Verdict = verdict,
                Confidence = ai.Confidence,
                PneumoniaProbability = ai.ProbabilityPneumonia,
                Threshold = ai.Threshold,
                Borderline = ai.Borderline,
                InferenceMs = (int)Math.Round(ai.InferenceMs),
                ModelVersion = ai.ModelVersion,
                OriginalPath = originalPath,
                HeatmapPath = heatmapPath,
                HeatmapContentType = heatExt == ".png" ? "image/png" : "image/jpeg",
                LocalizationStatus = ai.Localization?.Status,
                LocalizationJson = ai.Localization is null ? null : LocalizationJson.Serialize(ai.Localization),
                LocalizedPath = localizedPath,
                DetectorVersion = ai.Localization is { Status: not LocalizationStatuses.DetectorUnavailable } ? ai.DetectorVersion : null
            };
            await _repo.AddAsync(record, ct);
            return record;
        }
        catch
        {
            if (originalPath is not null) await SafeDeleteAsync(originalPath);
            if (heatmapPath is not null) await SafeDeleteAsync(heatmapPath);
            if (localizedPath is not null) await SafeDeleteAsync(localizedPath);
            throw;
        }
    }

    public async Task<bool> DeleteAsync(Guid id, string userId, CancellationToken ct = default)
    {
        var record = await _repo.GetForUserAsync(id, userId, ct);
        if (record is null) return false;

        await _repo.RemoveAsync(record, ct);
        await SafeDeleteAsync(record.OriginalPath);
        await SafeDeleteAsync(record.HeatmapPath);
        if (!string.IsNullOrEmpty(record.LocalizedPath)) await SafeDeleteAsync(record.LocalizedPath);
        return true;
    }

    private async Task<string> NewUniqueCodeAsync(CancellationToken ct)
    {
        for (var i = 0; i < 8; i++)
        {
            var code = PublicCodeGenerator.Generate();
            if (!await _repo.PublicCodeExistsAsync(code, ct)) return code;
        }
        // Astronomically unlikely; widen the code instead of failing.
        return PublicCodeGenerator.Generate(8);
    }

    private async Task SafeDeleteAsync(string path)
    {
        try { await _storage.DeleteAsync(path); }
        catch (Exception ex) { _log.LogWarning(ex, "Could not delete stored file {Path}", path); }
    }
}
