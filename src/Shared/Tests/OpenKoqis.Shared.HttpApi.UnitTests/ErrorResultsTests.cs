using System.Globalization;
using System.Text.Json;
using AwesomeAssertions;
using ErrorOr;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.Application.Dto;
using OpenKoqis.Shared.HttpApi.Results;
using OpenKoqis.Shared.Kernel.Errors;

namespace OpenKoqis.Shared.HttpApi.UnitTests;

public class ErrorResultsTests
{
    private static async Task<(int Status, JsonElement Body)> Execute(
        IResult result,
        Action<IServiceCollection>? configure = null,
        CultureInfo? uiCulture = null)
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails();
        configure?.Invoke(services);
        await using var provider = services.BuildServiceProvider();

        var context = new DefaultHttpContext { RequestServices = provider };
        context.Response.Body = new MemoryStream();

        var previousUiCulture = CultureInfo.CurrentUICulture;
        if (uiCulture is not null)
            CultureInfo.CurrentUICulture = uiCulture;

        try
        {
            await result.ExecuteAsync(context);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousUiCulture;
        }

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        return (context.Response.StatusCode, document.RootElement.Clone());
    }

    /// <summary>
    /// A single error maps to the status code of its type.
    /// </summary>
    [Test]
    [Arguments(ErrorType.Unauthorized, 401)]
    [Arguments(ErrorType.Forbidden, 403)]
    [Arguments(ErrorType.NotFound, 404)]
    [Arguments(ErrorType.Conflict, 409)]
    [Arguments(ErrorType.Failure, 500)]
    [Arguments(ErrorType.Unexpected, 500)]
    public async Task ToProblem_SingleError_UsesStatusOfErrorType(ErrorType type, int expectedStatus)
    {
        // Arrange
        var errors = new List<Error> { Error.Custom((int)type, "Thing.Code", "Something happened.") };

        // Act
        var (status, body) = await Execute(errors.ToProblem());

        // Assert
        status.Should().Be(expectedStatus);
        body.GetProperty("status").GetInt32().Should().Be(expectedStatus);
        body.GetProperty("code").GetString().Should().Be("Thing.Code");
        body.GetProperty("detail").GetString().Should().Be("Something happened.");
    }

    /// <summary>
    /// Validation errors only produce a 400 validation problem whose errors are grouped by code.
    /// </summary>
    [Test]
    public async Task ToProblem_AllValidation_ReturnsValidationProblemGroupedByCode()
    {
        // Arrange
        IReadOnlyList<Error> errors =
        [
            Error.Validation("Name.Empty", "Name is required."),
            Error.Validation("Name.Empty", "Name must not be blank."),
            Error.Validation("Age.Negative", "Age must be positive."),
        ];

        // Act
        var (status, body) = await Execute(errors.ToProblem());

        // Assert
        status.Should().Be(400);
        var grouped = body.GetProperty("errors");
        grouped.GetProperty("Name.Empty").EnumerateArray().Select(e => e.GetString())
            .Should().BeEquivalentTo("Name is required.", "Name must not be blank.");
        grouped.GetProperty("Age.Negative").EnumerateArray().Select(e => e.GetString())
            .Should().BeEquivalentTo("Age must be positive.");
    }

    /// <summary>
    /// With mixed error types the first error decides the status, and every error is listed in the extensions.
    /// </summary>
    [Test]
    public async Task ToProblem_MixedErrors_UsesFirstErrorAndListsAll()
    {
        // Arrange
        var errors = new List<Error>
        {
            Error.NotFound("Bin.NotFound", "Bin was not found."),
            Error.Validation("Name.Empty", "Name is required."),
        };

        // Act
        var (status, body) = await Execute(errors.ToProblem());

        // Assert
        status.Should().Be(404);
        body.GetProperty("title").GetString().Should().Be("Not Found");
        body.GetProperty("detail").GetString().Should().Be("Bin was not found.");
        body.GetProperty("code").GetString().Should().Be("Bin.NotFound");
        var listed = body.GetProperty("errors").EnumerateArray().ToList();
        listed.Select(e => e.GetProperty("code").GetString()).Should().Equal("Bin.NotFound", "Name.Empty");
        listed.Select(e => e.GetProperty("description").GetString())
            .Should().Equal("Bin was not found.", "Name is required.");
    }

    /// <summary>
    /// Metadata is included for errors that carry it and omitted for those that do not.
    /// </summary>
    [Test]
    public async Task ToProblem_ErrorWithMetadata_IncludesMetadataOnlyWhenPresent()
    {
        // Arrange
        var errors = new List<Error>
        {
            Error.Conflict("Bin.Duplicate", "Already exists.", new Dictionary<string, object> { ["id"] = "abc" }),
            Error.Failure("Other.Failed", "Failed."),
        };

        // Act
        var (status, body) = await Execute(errors.ToProblem());

        // Assert
        status.Should().Be(409);
        var listed = body.GetProperty("errors").EnumerateArray().ToList();
        listed[0].GetProperty("metadata").GetProperty("id").GetString().Should().Be("abc");
        listed[1].TryGetProperty("metadata", out _).Should().BeFalse();
    }

    /// <summary>
    /// An empty error list is a programming error.
    /// </summary>
    [Test]
    public void ToProblem_NoErrors_Throws()
    {
        // Arrange
        IReadOnlyList<Error> errors = [];

        // Act
        var act = () => errors.ToProblem();

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// With Russian UI culture and a registered localizer, detail and errors[].description are localized while code and
    /// metadata stay unchanged.
    /// </summary>
    [Test]
    public async Task ToProblem_WithRussianCulture_LocalizesProblemWhilePreservingCodeAndMetadata()
    {
        // Arrange
        var errors = new List<Error>
        {
            Error.Forbidden(
                "Caller.AccessNotCovered",
                "You cannot grant 'bins:read': your own access does not cover it.",
                new Dictionary<string, object> { ["Access"] = "bins:read" }),
            AccessErrors.NoPermissions,
        };

        // Act
        var (status, body) = await Execute(
            errors.ToProblem(),
            s => s.AddSharedHttpApiSettings(),
            CultureInfo.GetCultureInfo("ru"));

        // Assert
        status.Should().Be(403);
        body.GetProperty("code").GetString().Should().Be("Caller.AccessNotCovered");
        body.GetProperty("detail").GetString().Should().Contain("bins:read").And.Contain("Невозможно выдать доступ");
        var listed = body.GetProperty("errors").EnumerateArray().ToList();
        listed[0].GetProperty("code").GetString().Should().Be("Caller.AccessNotCovered");
        listed[0].GetProperty("description").GetString().Should().Contain("Невозможно выдать доступ");
        listed[0].GetProperty("metadata").GetProperty("Access").GetString().Should().Be("bins:read");
        listed[1].GetProperty("description").GetString().Should().Contain("Доступ должен содержать");
    }

    /// <summary>
    /// With Russian UI culture and a registered localizer, validation problem values are localized while codes stay unchanged.
    /// </summary>
    [Test]
    public async Task ToProblem_ValidationWithRussianCulture_LocalizesMessages()
    {
        // Arrange
        IReadOnlyList<Error> errors = [PaginationErrors.PageSizeOutOfRange(500)];

        // Act
        var (status, body) = await Execute(
            errors.ToProblem(),
            s => s.AddSharedHttpApiSettings(),
            CultureInfo.GetCultureInfo("ru"));

        // Assert
        status.Should().Be(400);
        var messages = body.GetProperty("errors")
            .GetProperty("PaginatedRequest.PageSizeOutOfRange")
            .EnumerateArray()
            .Select(e => e.GetString())
            .ToArray();
        messages.Should().Equal("Размер страницы должен быть от 1 до 500.");
    }

    /// <summary>
    /// With English UI culture and a registered localizer, validation problem values are resolved from the neutral resx.
    /// </summary>
    [Test]
    public async Task ToProblem_ValidationWithEnglishCulture_LocalizesFromNeutralResx()
    {
        // Arrange
        IReadOnlyList<Error> errors = [PaginationErrors.PageSizeOutOfRange(500)];

        // Act
        var (status, body) = await Execute(
            errors.ToProblem(),
            s => s.AddSharedHttpApiSettings(),
            CultureInfo.GetCultureInfo("en"));

        // Assert
        status.Should().Be(400);
        var messages = body.GetProperty("errors")
            .GetProperty("PaginatedRequest.PageSizeOutOfRange")
            .EnumerateArray()
            .Select(e => e.GetString())
            .ToArray();
        messages.Should().Equal("Page size must be between 1 and 500.");
    }

    /// <summary>
    /// Without a registered localizer, Russian UI culture falls back to the error's raw Description.
    /// </summary>
    [Test]
    public async Task ToProblem_WithoutRegisteredLocalizer_UsesErrorDescription()
    {
        // Arrange
        IReadOnlyList<Error> errors = [Error.Validation("Custom.Code", "Raw fallback description.")];

        // Act
        var (status, body) = await Execute(
            errors.ToProblem(),
            uiCulture: CultureInfo.GetCultureInfo("ru"));

        // Assert
        status.Should().Be(400);
        var messages = body.GetProperty("errors")
            .GetProperty("Custom.Code")
            .EnumerateArray()
            .Select(e => e.GetString())
            .ToArray();
        messages.Should().Equal("Raw fallback description.");
    }
}
