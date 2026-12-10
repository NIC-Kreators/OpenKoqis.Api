using ErrorOr;

namespace OpenKoqis.Humans.HttpApi.RootSetup;

internal static class RootSetupErrors
{
    public static Error InvalidToken { get; } = Error.Forbidden(code: "RootSetup.InvalidToken");
}
