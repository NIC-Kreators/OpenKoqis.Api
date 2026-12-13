using System.Globalization;
using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using OpenKoqis.Shared.Application.Dto;
using OpenKoqis.Shared.HttpApi.Localization;
using OpenKoqis.Shared.HttpApi.Resources;

namespace OpenKoqis.Shared.HttpApi.UnitTests;

public class ErrorLocalizerTests
{
    private static string LocalizeWithCulture(ErrorLocalizer localizer, Error error, string cultureName)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);
        try
        {
            return localizer.Localize(error);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private static ErrorLocalizer CreateRealSharedLocalizer()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddErrorLocalization<SharedErrors>();
        var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<ErrorLocalizer>();
    }

    private static IStringLocalizer CreateStubLocalizer(Dictionary<string, Dictionary<string, string>> entries)
    {
        var localizer = Substitute.For<IStringLocalizer>();

        localizer[Arg.Any<string>()].Returns(call =>
        {
            var key = call.Arg<string>();
            if (!entries.TryGetValue(key, out var byCulture))
                return new LocalizedString(key, key, resourceNotFound: true);

            var current = CultureInfo.CurrentUICulture;
            while (true)
            {
                if (byCulture.TryGetValue(current.Name, out var template))
                    return new LocalizedString(key, template, resourceNotFound: false);

                if (current.Equals(CultureInfo.InvariantCulture))
                    return new LocalizedString(key, key, resourceNotFound: true);

                current = current.Parent;
            }
        });

        localizer.GetAllStrings(Arg.Any<bool>()).Returns(_ =>
            entries.Keys.Select(k => new LocalizedString(k, k, resourceNotFound: false)));

        return localizer;
    }

    [Test]
    public void Localize_English_UsesNeutralResxCatalog()
    {
        // Arrange
        var localizer = CreateRealSharedLocalizer();
        var error = PaginationErrors.PageSizeOutOfRange(500);

        // Act
        var en = LocalizeWithCulture(localizer, error, "en");
        var enUs = LocalizeWithCulture(localizer, error, "en-US");

        // Assert
        en.Should().Be("Page size must be between 1 and 500.");
        enUs.Should().Be("Page size must be between 1 and 500.");
    }

    [Test]
    public void Localize_RussianAndKazakh_FillsPlaceholdersWithCultureFormatting()
    {
        // Arrange
        var stub = CreateStubLocalizer(new Dictionary<string, Dictionary<string, string>>
        {
            ["Sample.WithValues"] = new()
            {
                [""] = "Value '{Name}': {Amount}.",
                ["ru"] = "Значение «{Name}»: {Amount} и {Unknown}.",
                ["kk"] = "«{Name}» мәні: {Amount}.",
            },
        });
        var localizer = new ErrorLocalizer([stub]);
        var error = Error.Validation(
            code: "Sample.WithValues",
            metadata: new Dictionary<string, object> { ["Name"] = "box", ["Amount"] = 12.5m });

        // Act
        var en = LocalizeWithCulture(localizer, error, "en");
        var ru = LocalizeWithCulture(localizer, error, "ru");
        var kk = LocalizeWithCulture(localizer, error, "kk");

        // Assert
        en.Should().Be($"Value 'box': {Convert.ToString(12.5m, CultureInfo.GetCultureInfo("en"))}.");
        ru.Should().Be($"Значение «box»: {Convert.ToString(12.5m, CultureInfo.GetCultureInfo("ru"))} и {{Unknown}}.");
        kk.Should().Be($"«box» мәні: {Convert.ToString(12.5m, CultureInfo.GetCultureInfo("kk"))}.");
    }

    [Test]
    public void Localize_SpecificCulture_ResolvesToNeutralCulture()
    {
        // Arrange
        var localizer = CreateRealSharedLocalizer();
        var error = PaginationErrors.PageSizeOutOfRange(250);

        // Act
        var ruRu = LocalizeWithCulture(localizer, error, "ru-RU");
        var kkKz = LocalizeWithCulture(localizer, error, "kk-KZ");

        // Assert
        ruRu.Should().Be("Размер страницы должен быть от 1 до 250.");
        kkKz.Should().Be("Бет өлшемі 1 мен 250 аралығында болуы тиіс.");
    }

    [Test]
    public void Localize_MissingCode_FallsBackToDescription()
    {
        // Arrange
        var localizer = CreateRealSharedLocalizer();
        var error = Error.NotFound("Sample.Missing", "Fallback description.");

        // Act
        var localized = LocalizeWithCulture(localizer, error, "ru");

        // Assert
        localized.Should().Be("Fallback description.");
    }

    [Test]
    public void Localize_UnknownPlaceholder_StaysVerbatim()
    {
        // Arrange
        var stub = CreateStubLocalizer(new Dictionary<string, Dictionary<string, string>>
        {
            ["Sample.Unknown"] = new() { [""] = "Value {Name} and {Unknown}." },
        });
        var localizer = new ErrorLocalizer([stub]);
        var error = Error.Validation(
            code: "Sample.Unknown",
            metadata: new Dictionary<string, object> { ["Name"] = "box" });

        // Act
        var localized = LocalizeWithCulture(localizer, error, "en");

        // Assert
        localized.Should().Be("Value box and {Unknown}.");
    }

    [Test]
    public void Constructor_DuplicateCodeAcrossCatalogs_Throws()
    {
        // Arrange
        var first = CreateStubLocalizer(new Dictionary<string, Dictionary<string, string>>
        {
            ["Dup.Code"] = new() { [""] = "First" },
        });
        var second = CreateStubLocalizer(new Dictionary<string, Dictionary<string, string>>
        {
            ["Dup.Code"] = new() { [""] = "Second" },
        });

        // Act
        var act = () => new ErrorLocalizer([first, second]);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*Dup.Code*");
    }
}
