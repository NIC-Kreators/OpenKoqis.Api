using System.Globalization;
using System.Text.RegularExpressions;
using ErrorOr;
using Microsoft.Extensions.Localization;

namespace OpenKoqis.Shared.HttpApi.Localization;

/// <summary>
/// Translates <see cref="Error"/> codes using registered <see cref="IStringLocalizer"/> catalogs and substitutes
/// named <c>{Key}</c> placeholders from <see cref="Error.Metadata"/>.
/// </summary>
public sealed partial class ErrorLocalizer
{
    private readonly IReadOnlyList<IStringLocalizer> _localizers;

    public ErrorLocalizer(IEnumerable<IStringLocalizer> localizers)
    {
        ArgumentNullException.ThrowIfNull(localizers);
        _localizers = [.. localizers];

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var localizer in _localizers)
        {
            foreach (var entry in localizer.GetAllStrings(includeParentCultures: true))
            {
                if (!seen.Add(entry.Name))
                {
                    throw new InvalidOperationException(
                        $"Duplicate error code '{entry.Name}' is registered in multiple error catalogs.");
                }
            }
        }
    }

    /// <summary>
    /// Returns the localized message for <paramref name="error"/> in <see cref="CultureInfo.CurrentUICulture"/>,
    /// substituting <c>{Name}</c> placeholders from <see cref="Error.Metadata"/>.
    /// </summary>
    public string Localize(Error error)
    {
        foreach (var localizer in _localizers)
        {
            var localized = localizer[error.Code];
            if (!localized.ResourceNotFound)
                return Format(localized.Value, error.Metadata, CultureInfo.CurrentUICulture);
        }

        return error.Description;
    }

    private static string Format(
        string template,
        IReadOnlyDictionary<string, object>? metadata,
        CultureInfo culture)
    {
        if (metadata is null || metadata.Count == 0)
            return template;

        return PlaceholderPattern().Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            return metadata.TryGetValue(key, out var value)
                ? Convert.ToString(value, culture) ?? string.Empty
                : match.Value;
        });
    }

    [GeneratedRegex(@"\{([A-Za-z0-9_]+)\}")]
    private static partial Regex PlaceholderPattern();
}
