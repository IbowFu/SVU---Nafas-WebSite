using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Nafas.Application.Abstractions;
using Nafas.Application.Exceptions;
using Nafas.Application.Options;

namespace Nafas.Web.Pages;

[RequestSizeLimit(12 * 1024 * 1024)]
[EnableRateLimiting("analyze")]
public class AnalyzeModel : PageModel
{
    private readonly IAnalysisService _analysis;
    private readonly IStringLocalizer<SharedResource> _l;
    private readonly UploadOptions _upload;

    public AnalyzeModel(IAnalysisService analysis, IStringLocalizer<SharedResource> l, IOptions<UploadOptions> upload)
    {
        _analysis = analysis;
        _l = l;
        _upload = upload.Value;
    }

    public int MaxMb => _upload.MaxFileMb;

    /// <summary>Shown only on the no-JavaScript fallback path; the normal path returns JSON.</summary>
    public string? ErrorMessage { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(IFormFile? file, bool confirm, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return Fail(AnalysisErrorCodes.EmptyFile, StatusCodes.Status400BadRequest);
        if (!confirm) return Fail("confirm_required", StatusCodes.Status400BadRequest);
        if (file.Length > _upload.MaxFileBytes) return Fail(AnalysisErrorCodes.FileTooLarge, StatusCodes.Status413PayloadTooLarge);

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null) return Challenge();

        try
        {
            await using var input = file.OpenReadStream();
            using var buffer = new MemoryStream((int)file.Length);
            await input.CopyToAsync(buffer, ct);

            var record = await _analysis.AnalyzeAsync(userId, buffer.ToArray(), ct);
            var url = Url.Page("/Result", new { id = record.Id })!;
            return IsFetch ? new JsonResult(new { ok = true, redirect = url }) : Redirect(url);
        }
        catch (AnalysisException ex)
        {
            return Fail(ex.Code, MapStatus(ex.Code));
        }
    }

    private bool IsFetch => Request.Headers["X-Requested-With"] == "fetch";

    private IActionResult Fail(string code, int status)
    {
        var message = _l[$"err_{code}"].Value;
        if (IsFetch)
            return new JsonResult(new { ok = false, code, message }) { StatusCode = status };

        ErrorMessage = message;
        return Page();
    }

    private static int MapStatus(string code) => code switch
    {
        AnalysisErrorCodes.FileTooLarge => StatusCodes.Status413PayloadTooLarge,
        AnalysisErrorCodes.UnsupportedMediaType => StatusCodes.Status415UnsupportedMediaType,
        AnalysisErrorCodes.AiUnavailable => StatusCodes.Status503ServiceUnavailable,
        AnalysisErrorCodes.AiBadResponse => StatusCodes.Status502BadGateway,
        AnalysisErrorCodes.EmptyFile => StatusCodes.Status400BadRequest,
        _ => StatusCodes.Status422UnprocessableEntity
    };
}
