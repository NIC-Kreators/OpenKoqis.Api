using ErrorOr;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Domain.Users.Errors;

/// <summary>
/// Errors produced while parsing a <see cref="Login"/> or one of its kinds.
/// </summary>
public static class LoginErrors
{
    public static Error Empty => Error.Validation(code: "Login.Empty");

    public static Error InvalidUsername => Error.Validation(code: "Login.InvalidUsername");

    public static Error InvalidEmail => Error.Validation(code: "Login.InvalidEmail");

    public static Error InvalidPhoneNumber => Error.Validation(code: "Login.InvalidPhoneNumber");
}
