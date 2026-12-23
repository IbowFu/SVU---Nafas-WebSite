using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using Nafas.Infrastructure.Identity;
using Nafas.Web.Infrastructure;

namespace Nafas.Web.Pages.Account;

[EnableRateLimiting("auth")]
public class LoginModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IStringLocalizer<SharedResource> _l;

    public LoginModel(SignInManager<ApplicationUser> signIn, IStringLocalizer<SharedResource> l)
    {
        _signIn = signIn;
        _l = l;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public string? Error { get; private set; }

    public class InputModel
    {
        [Required(ErrorMessage = "val_required"), EmailAddress(ErrorMessage = "val_email")]
        [Display(Name = "field_email")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "val_required"), DataType(DataType.Password)]
        [Display(Name = "field_password")]
        public string Password { get; set; } = string.Empty;

        public bool RememberMe { get; set; }
    }

    public IActionResult OnGet() =>
        User.Identity?.IsAuthenticated == true ? LocalRedirect(Endpoints.SafeLocalUrl(ReturnUrl)) : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var result = await _signIn.PasswordSignInAsync(Input.Email, Input.Password, Input.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
            return LocalRedirect(Endpoints.SafeLocalUrl(ReturnUrl is null or "" ? "/Analyze" : ReturnUrl));

        Error = result.IsLockedOut ? _l["login_locked"].Value : _l["login_invalid"].Value;
        return Page();
    }
}
