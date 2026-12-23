using Microsoft.AspNetCore.Mvc.RazorPages;
using Nafas.Application.Abstractions;
using Nafas.Application.Models;

namespace Nafas.Web.Pages;

public class ModelInfoModel : PageModel
{
    private readonly IAiServiceClient _ai;

    public ModelInfoModel(IAiServiceClient ai) => _ai = ai;

    public AiModelInfo? Info { get; private set; }

    public async Task OnGetAsync(CancellationToken ct) => Info = await _ai.GetModelInfoAsync(ct);
}
