using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace Nafas.Web.Localization;

/// <summary>Identity validation messages in the visitor's language (resx keys "idErr_*").</summary>
public sealed class LocalizedIdentityErrorDescriber : IdentityErrorDescriber
{
    private readonly IStringLocalizer<SharedResource> _l;

    public LocalizedIdentityErrorDescriber(IStringLocalizer<SharedResource> l) => _l = l;

    private IdentityError Err(string code, string key, params object[] args) =>
        new() { Code = code, Description = _l[key, args].Value };

    public override IdentityError DefaultError() => Err(nameof(DefaultError), "idErr_Default");
    public override IdentityError DuplicateEmail(string email) => Err(nameof(DuplicateEmail), "idErr_DuplicateEmail");
    public override IdentityError DuplicateUserName(string userName) => Err(nameof(DuplicateUserName), "idErr_DuplicateEmail");
    public override IdentityError InvalidEmail(string? email) => Err(nameof(InvalidEmail), "idErr_InvalidEmail");
    public override IdentityError InvalidUserName(string? userName) => Err(nameof(InvalidUserName), "idErr_InvalidEmail");
    public override IdentityError PasswordTooShort(int length) => Err(nameof(PasswordTooShort), "idErr_PasswordTooShort", length);
    public override IdentityError PasswordRequiresDigit() => Err(nameof(PasswordRequiresDigit), "idErr_PasswordRequiresDigit");
    public override IdentityError PasswordRequiresLower() => Err(nameof(PasswordRequiresLower), "idErr_PasswordRequiresLower");
    public override IdentityError PasswordRequiresUpper() => Err(nameof(PasswordRequiresUpper), "idErr_PasswordRequiresUpper");
    public override IdentityError PasswordRequiresNonAlphanumeric() => Err(nameof(PasswordRequiresNonAlphanumeric), "idErr_PasswordRequiresNonAlphanumeric");
    public override IdentityError PasswordMismatch() => Err(nameof(PasswordMismatch), "idErr_PasswordMismatch");
}
