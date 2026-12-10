using ErrorOr;

namespace OpenKoqis.Humans.HttpApi.Endpoints;

internal static class AuthErrors
{
    public static Error MissingSubject { get; } = Error.Unauthorized(code: "Auth.MissingSubject");
}
