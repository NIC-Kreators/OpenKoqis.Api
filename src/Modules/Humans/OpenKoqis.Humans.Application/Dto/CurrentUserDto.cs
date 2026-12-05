namespace OpenKoqis.Humans.Application.Dto;

/// <summary>
/// The signed-in user together with the access they hold.
/// </summary>
public record CurrentUserDto
{
    public required UserDto User { get; init; }

    /// <summary>
    /// The access the user holds from their role and dedicated access combined, each written as
    /// <c>resource:permission,permission</c> and ordered by resource. Empty for the root user, who is allowed
    /// everything.
    /// </summary>
    public required IReadOnlyList<string> EffectiveAccess { get; init; }
}
