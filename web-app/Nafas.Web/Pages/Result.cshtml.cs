using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Nafas.Application.Abstractions;
using Nafas.Application.Models;
using Nafas.Domain.Entities;
using Nafas.Domain.Enums;

namespace Nafas.Web.Pages;

public class ResultModel : PageModel
{
    private readonly IAnalysisRepository _repo;
    private readonly IAnalysisService _analysis;
    private readonly IReportService _reports;
    private readonly IImageStorage _storage;

    public ResultModel(IAnalysisRepository repo, IAnalysisService analysis, IReportService reports, IImageStorage storage)
    {
        _repo = repo;
        _analysis = analysis;
        _reports = reports;
        _storage = storage;
    }

    public AnalysisRecord Record { get; private set; } = null!;
    public bool IsPneumonia => Record.Verdict == Verdict.Pneumonia;

    /// <summary>Lesion localization saved with the record. Null for records created before the upgrade.</summary>
    public AiLocalization? Localization { get; private set; }

    /// <summary>The localization block is shown only when a real detector result exists (not for "unavailable").</summary>
    public bool ShowLocalization => Localization is { Status: not LocalizationStatuses.DetectorUnavailable };

    /// <summary>Boxes in the browser widget's format (HTML-encoded by Razor when placed in an attribute).</summary>
    public string DetectionsJson => LocalizationJson.ToWidgetJson(Localization?.Detections ?? Array.Empty<AiDetection>());

    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        var record = await LoadAsync(id, ct);
        if (record is null) return NotFound();
        Record = record;
        Localization = LocalizationJson.TryParse(record.LocalizationJson);
        return Page();
    }

    public async Task<IActionResult> OnGetPdfAsync(Guid id, string? lang, CancellationToken ct)
    {
        var record = await LoadAsync(id, ct);
        if (record is null) return NotFound();

        var language = lang == "en" ? "en" : "ar";
        byte[] original, heatmap;
        try
        {
            original = await _storage.ReadAllBytesAsync(record.OriginalPath, ct);
            heatmap = await _storage.ReadAllBytesAsync(record.HeatmapPath, ct);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return NotFound();
        }

        // Optional: the boxes image + foci table. Any problem here just leaves the section out; the report still renders.
        var localization = LocalizationJson.TryParse(record.LocalizationJson);
        byte[]? localizedImage = null;
        if (!string.IsNullOrEmpty(record.LocalizedPath))
        {
            try { localizedImage = await _storage.ReadAllBytesAsync(record.LocalizedPath, ct); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        }

        var data = new ReportData(
            record.PublicCode, record.CreatedAtUtc, record.Verdict.ToString(), record.Confidence,
            record.PneumoniaProbability, record.Threshold, record.Borderline, record.InferenceMs,
            record.ModelVersion, original, heatmap,
            LocalizedImage: localizedImage,
            Detections: localization?.Detections,
            LocalizationStatus: localization?.Status,
            ReviewRequired: localization?.ReviewRequired ?? false,
            SecondaryAttempted: localization?.SecondaryAttempted ?? false);

        var pdf = _reports.BuildPdf(data, language);
        return File(pdf, "application/pdf", $"Nafas-{record.PublicCode}-{language}.pdf");
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id, CancellationToken ct)
    {
        if (UserId is null) return Challenge();
        await _analysis.DeleteAsync(id, UserId, ct);
        return RedirectToPage("/History");
    }

    private async Task<AnalysisRecord?> LoadAsync(Guid id, CancellationToken ct) =>
        UserId is null ? null : await _repo.GetForUserAsync(id, UserId, ct);
}
