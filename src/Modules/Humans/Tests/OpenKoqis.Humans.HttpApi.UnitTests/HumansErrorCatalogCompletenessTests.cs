using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OpenKoqis.Humans.Application.Features.Roles.Errors;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Humans.HttpApi.Resources;
using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.HttpApi.UnitTests;

public partial class HumansErrorCatalogCompletenessTests
{
    [Test]
    public void HumansErrorsCatalog_MatchesAllHumansErrorFactories()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .BuildServiceProvider();

        var localizer = provider.GetRequiredService<IStringLocalizer<HumansErrors>>();

        AssertCatalogCompleteness(
            localizer,
            [
                typeof(UserErrors).Assembly,
                typeof(RoleFeatureErrors).Assembly,
                typeof(HumansModule).Assembly,
            ]);
    }

    private static void AssertCatalogCompleteness(IStringLocalizer localizer, Assembly[] assemblies)
    {
        var produced = CollectProducedErrors(assemblies);

        var enEntries = ReadResourceEntries(localizer, CultureInfo.InvariantCulture);
        var ruEntries = ReadResourceEntries(localizer, CultureInfo.GetCultureInfo("ru"));
        var kkEntries = ReadResourceEntries(localizer, CultureInfo.GetCultureInfo("kk"));

        enEntries.Keys.Should().BeEquivalentTo(produced.Keys, "en (neutral) catalog keys must match produced error codes");
        ruEntries.Keys.Should().BeEquivalentTo(produced.Keys, "ru catalog keys must match produced error codes");
        kkEntries.Keys.Should().BeEquivalentTo(produced.Keys, "kk catalog keys must match produced error codes");

        foreach (var (code, (error, sampleStrings)) in produced)
        {
            var enText = enEntries[code];
            var ruText = ruEntries[code];
            var kkText = kkEntries[code];

            enText.Should().NotBeNullOrWhiteSpace($"en translation for '{code}' must not be empty");
            ruText.Should().NotBeNullOrWhiteSpace($"ru translation for '{code}' must not be empty");
            kkText.Should().NotBeNullOrWhiteSpace($"kk translation for '{code}' must not be empty");

            var metadataKeys = error.Metadata?.Keys.ToHashSet(StringComparer.Ordinal) ?? [];
            foreach (var placeholder in ExtractPlaceholders(enText))
                metadataKeys.Should().Contain(placeholder, $"en template for '{code}' references placeholder '{{{placeholder}}}'");

            foreach (var placeholder in ExtractPlaceholders(ruText))
                metadataKeys.Should().Contain(placeholder, $"ru template for '{code}' references placeholder '{{{placeholder}}}'");

            foreach (var placeholder in ExtractPlaceholders(kkText))
                metadataKeys.Should().Contain(placeholder, $"kk template for '{code}' references placeholder '{{{placeholder}}}'");

            var metadataValues = error.Metadata?.Values
                .Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))
                .ToHashSet(StringComparer.Ordinal) ?? [];

            foreach (var sample in sampleStrings)
            {
                metadataValues.Should().Contain(
                    sample,
                    $"'{code}' accepts sample value '{sample}', so it must be stored in Metadata");
            }
        }
    }

    private static Dictionary<string, (Error Error, List<string> SampleStrings)> CollectProducedErrors(
        Assembly[] assemblies)
    {
        var result = new Dictionary<string, (Error, List<string>)>(StringComparer.Ordinal);
        var sampleIndex = 0;

        var errorTypes = assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && t.IsAbstract && t.IsSealed && t.Name.EndsWith("Errors", StringComparison.Ordinal))
            .OrderBy(t => t.FullName, StringComparer.Ordinal);

        foreach (var type in errorTypes)
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (property.PropertyType != typeof(Error))
                    continue;

                var error = (Error)property.GetValue(null)!;
                result.TryAdd(error.Code, (error, [])).Should().BeTrue($"duplicate error code '{error.Code}'");
            }

            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (method.IsSpecialName || method.ReturnType != typeof(Error))
                    continue;

                var parameters = method.GetParameters();
                var args = new object?[parameters.Length];
                var sampleStrings = new List<string>(parameters.Length);

                for (var i = 0; i < parameters.Length; i++)
                {
                    var (arg, formatted) = CreateSampleArgument(parameters[i].ParameterType, ++sampleIndex);
                    args[i] = arg;
                    sampleStrings.Add(formatted);
                }

                var error = (Error)method.Invoke(null, args)!;
                result.TryAdd(error.Code, (error, sampleStrings)).Should().BeTrue($"duplicate error code '{error.Code}'");
            }
        }

        return result;
    }

    private static (object Value, string Formatted) CreateSampleArgument(Type parameterType, int index)
    {
        if (parameterType == typeof(string))
        {
            var value = $"sample-value-{index}";
            return (value, value);
        }

        if (parameterType == typeof(int))
        {
            var value = 100 + index;
            return (value, value.ToString(CultureInfo.InvariantCulture));
        }

        if (parameterType == typeof(uint))
        {
            var value = (uint)(200 + index);
            return (value, value.ToString(CultureInfo.InvariantCulture));
        }

        if (parameterType == typeof(UserId))
        {
            var value = UserId.New();
            return (value, value.ToString());
        }

        if (parameterType == typeof(RoleId))
        {
            var value = RoleId.New();
            return (value, value.ToString());
        }

        if (parameterType == typeof(Login))
        {
            var value = Login.Parse($"sampleuser{index}").Value;
            return (value, value.Value);
        }

        if (parameterType == typeof(Access))
        {
            var value = Access.Parse($"res{index}:read").Value;
            return (value, value.ToString());
        }

        throw new InvalidOperationException(
            $"Unsupported error factory parameter type '{parameterType.FullName}'. Add a sample generator for it.");
    }

    private static Dictionary<string, string> ReadResourceEntries(IStringLocalizer localizer, CultureInfo culture)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = culture;
        try
        {
            return localizer.GetAllStrings(includeParentCultures: false)
                .ToDictionary(s => s.Name, s => s.Value, StringComparer.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static IEnumerable<string> ExtractPlaceholders(string template)
        => PlaceholderPattern().Matches(template).Select(m => m.Groups[1].Value);

    [GeneratedRegex(@"\{([A-Za-z0-9_]+)\}")]
    private static partial Regex PlaceholderPattern();
}
