using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using Nafas.Domain.Constants;
using Nafas.Infrastructure.Identity;
using Nafas.Web.Infrastructure;

namespace Nafas.Web.Pages.Account;

[EnableRateLimiting("auth")]
public class RegisterModel : PageModel
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;

    private readonly IStringLocalizer<SharedResource> _l;

    public RegisterModel(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, IStringLocalizer<SharedResource> l)
    {
        _users = users;
        _signIn = signIn;
        _l = l;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "val_required"), StringLength(120, ErrorMessage = "val_maxlen")]
        [Display(Name = "field_name")]
        public string DisplayName { get; set; } = string.Empty;

        [Required(ErrorMessage = "val_required"), EmailAddress(ErrorMessage = "val_email")]
        [Display(Name = "field_email")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "val_required"), DataType(DataType.Password)]
        [Display(Name = "field_password")]
        public string Password { get; set; } = string.Empty;

        [DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "val_compare")]
        [Display(Name = "field_confirm_password")]
        public string ConfirmPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "val_required")]
        [Display(Name = "field_role")]
        public string Role { get; set; } = AppRoles.Doctor;
    }

    public IActionResult OnGet() =>
        User.Identity?.IsAuthenticated == true ? LocalRedirect("/Analyze") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        // Admin can never be self-selected.
        if (!AppRoles.SelfRegistrable.Contains(Input.Role))
            ModelState.AddModelError("Input.Role", _l["val_role"].Value);

        if (!ModelState.IsValid) return Page();

        var user = new ApplicationUser
        {
            UserName = Input.Email,
            Email = Input.Email,
            DisplayName = Input.DisplayName.Trim()
        };

        var created = await _users.CreateAsync(user, Input.Password);
        if (!created.Succeeded)
        {
            foreach (var error in created.Errors) ModelState.AddModelError(string.Empty, error.Description);
            return Page();
        }

        await _users.AddToRoleAsync(user, Input.Role);
        await _signIn.SignInAsync(user, isPersistent: false);
        return LocalRedirect(Endpoints.SafeLocalUrl(ReturnUrl is null or "" ? "/Analyze" : ReturnUrl));
    }
}
