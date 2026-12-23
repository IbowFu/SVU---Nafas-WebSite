using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Nafas.Web.Pages.Account;

public class AccessDeniedModel : PageModel
{
    public void OnGet() => Response.StatusCode = StatusCodes.Status403Forbidden;
}
