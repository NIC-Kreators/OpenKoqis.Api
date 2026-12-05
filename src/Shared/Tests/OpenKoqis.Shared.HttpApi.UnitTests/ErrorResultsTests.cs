using System.Text.Json;
using AwesomeAssertions;
using ErrorOr;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.HttpApi.Results;

namespace OpenKoqis.Shared.HttpApi.UnitTests;

public class ErrorResultsTests
{
    private static async Task<(int Status, JsonElement Body)> Execute(IResult result)
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();

        await result.ExecuteAsync(context);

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
}
