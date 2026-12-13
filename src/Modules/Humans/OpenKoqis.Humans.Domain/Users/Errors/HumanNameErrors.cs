using ErrorOr;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Domain.Users.Errors;

/// <summary>
/// Errors produced while parsing a <see cref="HumanName"/>.
/// </summary>
public static class HumanNameErrors
{
    public const string FoundMetadataKey = "Found";

    public static Error WrongAmountOfWords(int found) => Error.Validation(
        code: "HumanName.WrongAmountOfWords",
        metadata: new Dictionary<string, object> { [FoundMetadataKey] = found });

    public static Error AllSymbolsShouldBeALetter => Error.Validation(code: "HumanName.AllSymbolsShouldBeALetter");
}
