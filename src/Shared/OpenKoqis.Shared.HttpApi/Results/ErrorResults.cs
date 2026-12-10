using ErrorOr;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.HttpApi.Localization;

namespace OpenKoqis.Shared.HttpApi.Results;

/// <summary>
/// Maps <see cref="Error"/> lists to RFC 9457 problem responses.
/// </summary>
public static class ErrorResults
{
    /// <summary>
    /// Maps <paramref name="errors"/> to a problem response. The status comes from the first error's type; when every
    /// error is a validation error the response is a validation problem grouped by error code.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="errors"/> is empty.</exception>
    public static IResult ToProblem(this List<Error> errors) => ToProblem((IReadOnlyList<Error>)errors);

    /// <inheritdoc cref="ToProblem(List{Error})"/>
    public static IResult ToProblem(this IReadOnlyList<Error> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0)
        {
            throw new ArgumentException("At least one error is required.", nameof(errors));
        }

        return new LocalizedProblemResult(errors);
    }

    private sealed class LocalizedProblemResult(IReadOnlyList<Error> errors) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            var localizer = httpContext.RequestServices?.GetService<ErrorLocalizer>();

            string Describe(Error error) => localizer is null ? error.Description : localizer.Localize(error);

            IResult inner;
            if (errors.All(e => e.Type == ErrorType.Validation))
            {
                var validation = errors
                    .GroupBy(e => e.Code)
                    .ToDictionary(g => g.Key, g => g.Select(Describe).ToArray());
                inner = TypedResults.ValidationProblem(validation);
            }
            else
            {
                var statusCode = StatusCodeOf(errors[0].Type);
                var details = errors.Select(e => new ErrorDetail(e.Code, Describe(e), e.Metadata)).ToArray();
                inner = TypedResults.Problem(
                    statusCode: statusCode,
                    title: ReasonPhrase(statusCode),
                    detail: Describe(errors[0]),
                    extensions: new Dictionary<string, object?>
                    {
                        ["code"] = errors[0].Code,
                        ["errors"] = details,
                    });
            }

            return inner.ExecuteAsync(httpContext);
        }
    }

    private static int StatusCodeOf(ErrorType type) => type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status500InternalServerError,
    };

    private static string ReasonPhrase(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "Bad Request",
        StatusCodes.Status401Unauthorized => "Unauthorized",
        StatusCodes.Status403Forbidden => "Forbidden",
        StatusCodes.Status404NotFound => "Not Found",
        StatusCodes.Status409Conflict => "Conflict",
        _ => "Internal Server Error",
    };
}
