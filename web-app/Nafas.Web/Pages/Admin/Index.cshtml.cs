using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;
using Nafas.Application.Abstractions;
using Nafas.Application.Models;

namespace Nafas.Web.Pages.Admin;

public class IndexModel : PageModel
{
    private readonly IAnalysisRepository _analyses;
    private readonly IUserAdminService _admin;
    private readonly IStringLocalizer<SharedResource> _l;

    public IndexModel(IAnalysisRepository analyses, IUserAdminService admin, IStringLocalizer<SharedResource> l)
    {
        _analyses = analyses;
        _admin = admin;
        _l = l;
    }

    public GlobalStats Stats { get; private set; } = new(0, 0, 0, 0, Array.Empty<DailyCount>());
    public IReadOnlyList<AdminUserInfo> Users { get; private set; } = Array.Empty<AdminUserInfo>();
    public IReadOnlyDictionary<string, int> RoleCounts { get; private set; } = new Dictionary<string, int>();
    public string DailyJson { get; private set; } = "[]";

    [TempData] public string? Flash { get; set; }
    [TempData] public string? FlashError { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Stats = await _analyses.GetGlobalStatsAsync(ct);
        Users = await _admin.ListUsersAsync(ct);
        RoleCounts = await _admin.CountByRoleAsync(ct);
        DailyJson = JsonSerializer.Serialize(
            Stats.Last30Days.Select(d => new { date = d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), count = d.Count }));
    }

    public async Task<IActionResult> OnPostSetRoleAsync(string userId, string role, CancellationToken ct)
    {
        var error = await _admin.SetRoleAsync(Me, userId, role, ct);
        Report(error);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostToggleLockAsync(string userId, bool locked, CancellationToken ct)
    {
        var error = await _admin.SetLockedAsync(Me, userId, locked, ct);
        Report(error);
        return RedirectToPage();
    }

    private string Me => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    private void Report(string? error)
    {
        if (error is null) Flash = _l["admin_saved"].Value;
        else FlashError = _l[$"admin_err_{error}"].Value;
    }
}
