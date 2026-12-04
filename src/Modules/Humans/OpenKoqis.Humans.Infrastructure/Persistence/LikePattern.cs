namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// Builds <c>LIKE</c> patterns from user-supplied text.
/// </summary>
internal static class LikePattern
{
    /// <summary>
    /// Returns a pattern matching values that contain <paramref name="term"/> literally. <c>\</c>, <c>%</c> and
    /// <c>_</c> in the term are escaped with Postgres's default escape character.
    /// </summary>
    public static string Contains(string term)
        => $"%{term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
}
