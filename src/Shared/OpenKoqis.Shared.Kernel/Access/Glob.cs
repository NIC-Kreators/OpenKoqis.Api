namespace OpenKoqis.Shared.Kernel.Access;

/// <summary>
/// Matching of names against patterns in which <c>*</c> stands for any run of characters.
/// </summary>
internal static class Glob
{
    /// <summary>
    /// Checks whether <paramref name="input"/> matches <paramref name="pattern"/>. A <c>*</c> in the pattern matches
    /// any run of characters, including the empty run; every other character matches itself, ordinally.
    /// </summary>
    /// <example>
    /// <c>bin*</c> matches <c>bin</c> and <c>bin-group</c> but not <c>xbin</c>; <c>b*n</c> matches <c>bn</c> and <c>bin</c>.
    /// </example>
    public static bool IsMatch(ReadOnlySpan<char> pattern, ReadOnlySpan<char> input)
    {
        var p = 0;
        var i = 0;
        var starPattern = -1;
        var starInput = 0;

        while (i < input.Length)
        {
            if (p < pattern.Length && pattern[p] == '*')
            {
                starPattern = p++;
                starInput = i;
            }
            else if (p < pattern.Length && pattern[p] == input[i])
            {
                p++;
                i++;
            }
            else if (starPattern >= 0)
            {
                p = starPattern + 1;
                i = ++starInput;
            }
            else
            {
                return false;
            }
        }

        while (p < pattern.Length && pattern[p] == '*')
            p++;

        return p == pattern.Length;
    }
}
