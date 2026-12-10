using ErrorOr;

namespace OpenKoqis.Humans.Domain.Roles.Errors;

/// <summary>
/// Errors produced by <see cref="Role"/> invariants.
/// </summary>
public static class RoleErrors
{
    public const string NameMetadataKey = "Name";

    public static Error InvalidName => Error.Validation(code: "Role.InvalidName");

    public static Error AtLeastOneAccessShouldBeDefined => Error.Validation(code: "Role.AtLeastOneAccessShouldBeDefined");

    public static Error CouldntDetermineCreator => Error.Validation(code: "Role.CouldntDetermineCreator");

    /// <summary>
    /// Another persisted role already has the same name, compared case-insensitively.
    /// </summary>
    public static Error NameAlreadyExists(string name) => Error.Conflict(
        code: "Role.NameAlreadyExists",
        metadata: new Dictionary<string, object> { [NameMetadataKey] = name });
}
