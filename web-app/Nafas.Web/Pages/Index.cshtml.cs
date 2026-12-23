using Microsoft.AspNetCore.Mvc.RazorPages;
using Nafas.Application.Abstractions;
using Nafas.Application.Models;

namespace Nafas.Web.Pages;

public class IndexModel : PageModel
{
    private readonly IAiServiceClient _ai;

    public IndexModel(IAiServiceClient ai) => _ai = ai;

    /// <summary>Real held-out test metrics, shown only when the AI service is reachable (never invented).</summary>
    public AiModelInfo? Info { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => Info = await _ai.GetModelInfoAsync(ct);
}
