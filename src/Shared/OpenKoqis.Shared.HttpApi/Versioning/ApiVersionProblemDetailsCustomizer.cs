using Asp.Versioning;
using ErrorOr;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.HttpApi.Localization;
using OpenKoqis.Shared.HttpApi.Results;

namespace OpenKoqis.Shared.HttpApi.Versioning;

/// <summary>
/// Localizes RFC 9457 problem details emitted by <c>Asp.Versioning.Http</c> using <see cref="ErrorLocalizer"/>
/// and attaches the standard <c>code</c> and <c>errors</c> extensions used across OpenKoqis.
/// </summary>
internal static class ApiVersionProblemDetailsCustomizer
{
    public static void Customize(ProblemDetailsContext context)
    {
        var type = context.ProblemDetails.Type;
        if (string.IsNullOrEmpty(type))
        {
            return;
        }

        var error = ResolveError(type, context.HttpContext);
        if (error is null)
        {
            return;
        }

        var localizer = context.HttpContext.RequestServices.GetService<ErrorLocalizer>();
        var description = localizer is null ? context.ProblemDetails.Detail ?? error.Value.Code : localizer.Localize(error.Value);

        context.ProblemDetails.Detail = description;
        context.ProblemDetails.Extensions["code"] = error.Value.Code;
        context.ProblemDetails.Extensions["errors"] = new[]
        {
            new ErrorDetail(error.Value.Code, description, error.Value.Metadata),
        };
    }

    private static Error? ResolveError(string problemType, HttpContext httpContext)
    {
        if (string.Equals(problemType, ProblemDetailsDefaults.Unsupported.Type, StringComparison.OrdinalIgnoreCase))
        {
            return ApiVersionErrors.Unsupported(GetRequestedVersion(httpContext));
        }

        if (string.Equals(problemType, ProblemDetailsDefaults.Invalid.Type, StringComparison.OrdinalIgnoreCase))
        {
            return ApiVersionErrors.Invalid(GetRequestedVersion(httpContext));
        }

        if (string.Equals(problemType, ProblemDetailsDefaults.Unspecified.Type, StringComparison.OrdinalIgnoreCase))
        {
            return ApiVersionErrors.Unspecified;
        }

        if (string.Equals(problemType, ProblemDetailsDefaults.Ambiguous.Type, StringComparison.OrdinalIgnoreCase))
        {
            return ApiVersionErrors.Ambiguous;
        }

        return null;
    }

    private static string GetRequestedVersion(HttpContext httpContext)
    {
        var raw = httpContext.Features.Get<IApiVersioningFeature>()?.RawRequestedApiVersion;
        return string.IsNullOrWhiteSpace(raw) ? "unknown" : raw;
    }
}
