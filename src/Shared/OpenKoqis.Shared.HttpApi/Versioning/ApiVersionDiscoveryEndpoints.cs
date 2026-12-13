using Asp.Versioning;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.HttpApi.Localization;
using OpenKoqis.Shared.HttpApi.Results;

namespace OpenKoqis.Shared.HttpApi.Versioning;

/// <summary>
/// Metadata for a single advertised API version returned by <c>GET /api/versions</c>.
/// </summary>
public sealed record ApiVersionInfoResponse(
    string Version,
    string Status,
    DateTimeOffset? DeprecatedAt,
    DateTimeOffset? SunsetAt,
    Uri? MigrationGuide);

/// <summary>
/// Response payload for <c>GET /api/versions</c>.
/// </summary>
public sealed record ApiVersionsResponse(
    string Current,
    IReadOnlyList<ApiVersionInfoResponse> Versions);

/// <summary>
/// Maps the unversioned API version discovery endpoint (<c>GET /api/versions</c>) and localized fallback handling
/// for unsupported or malformed URL-segment API versions.
/// </summary>
public static class ApiVersionDiscoveryEndpoints
{
    /// <summary>
    /// Maps <c>GET /api/versions</c> so self-hosted clients can inspect supported, deprecated, and sunset API versions,
    /// plus a lowest-priority fallback for <c>/api/v{requestedVersion}/{**remainder}</c> that returns localized RFC 9457
    /// problem details when the requested version is unsupported or invalid.
    /// </summary>
    public static IEndpointRouteBuilder MapApiVersionDiscovery(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGet("/api/versions", GetVersions)
            .AllowAnonymous()
            .ExcludeFromDescription()
            .WithName("GetApiVersions");

        endpoints.Map("/api/v{requestedVersion}/{**remainder}", HandleUnmatchedVersion)
            .WithOrder(int.MaxValue)
            .AllowAnonymous()
            .ExcludeFromDescription();

        return endpoints;
    }

    private static IResult GetVersions(IApiVersionCatalog catalog)
    {
        IReadOnlyList<ApiVersionInfoResponse> versions =
        [
            .. catalog.All.Select(v => new ApiVersionInfoResponse(
                v.GroupName,
                v.IsDeprecated ? "deprecated" : "active",
                v.DeprecatedAt,
                v.SunsetAt,
                v.MigrationGuide)),
        ];

        return TypedResults.Ok(new ApiVersionsResponse(catalog.Current.GroupName, versions));
    }

    private static IResult HandleUnmatchedVersion(
        string requestedVersion,
        HttpContext httpContext,
        IApiVersionCatalog catalog)
    {
        if (!ApiVersionParser.Default.TryParse(requestedVersion, out var parsed))
        {
            AppendVersionHeaders(httpContext, catalog);
            return BuildLocalizedProblem(
                httpContext,
                StatusCodes.Status400BadRequest,
                "Bad Request",
                ApiVersionErrors.Invalid(requestedVersion));
        }

        if (catalog.All.Any(v => v.Version == parsed))
        {
            return TypedResults.NotFound();
        }

        AppendVersionHeaders(httpContext, catalog);
        return BuildLocalizedProblem(
            httpContext,
            StatusCodes.Status404NotFound,
            "Not Found",
            ApiVersionErrors.Unsupported(requestedVersion));
    }

    private static void AppendVersionHeaders(HttpContext httpContext, IApiVersionCatalog catalog)
    {
        var supported = catalog.All
            .Where(v => !v.IsDeprecated)
            .Select(v => v.Version.ToString())
            .ToArray();

        if (supported.Length > 0)
        {
            httpContext.Response.Headers["api-supported-versions"] = string.Join(", ", supported);
        }

        var deprecated = catalog.All
            .Where(v => v.IsDeprecated)
            .Select(v => v.Version.ToString())
            .ToArray();

        if (deprecated.Length > 0)
        {
            httpContext.Response.Headers["api-deprecated-versions"] = string.Join(", ", deprecated);
        }
    }

    private static IResult BuildLocalizedProblem(
        HttpContext httpContext,
        int statusCode,
        string title,
        Error error)
    {
        var localizer = httpContext.RequestServices.GetService<ErrorLocalizer>();
        var detail = localizer is null ? error.Code : localizer.Localize(error);

        return TypedResults.Problem(
            statusCode: statusCode,
            title: title,
            detail: detail,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = error.Code,
                ["errors"] = new[] { new ErrorDetail(error.Code, detail, error.Metadata) },
            });
    }
}
