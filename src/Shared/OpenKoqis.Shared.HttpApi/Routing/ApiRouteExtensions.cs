using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.HttpApi.Versioning;

namespace OpenKoqis.Shared.HttpApi.Routing;

/// <summary>
/// Versioned route groups shared by every module's endpoints.
/// </summary>
public static class ApiRouteExtensions
{
    private const string VersionedRoutePrefix = "/api/v{version:apiVersion}";

    /// <summary>
    /// Creates a route group mapped to <c>/api/v{version:apiVersion}</c> bound to the host's unified
    /// <see cref="ApiVersionSet"/> and pinned to <paramref name="version"/>.
    /// </summary>
    public static RouteGroupBuilder MapApiVersion(this IEndpointRouteBuilder endpoints, ApiVersion version)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(version);

        return endpoints
            .MapGroup(VersionedRoutePrefix)
            .WithApiVersionSet(BuildApiVersionSet(endpoints))
            .MapToApiVersion(version);
    }

    /// <summary>
    /// Creates a route group mapped to <c>/api/v{version:apiVersion}</c> bound to the host's unified
    /// <see cref="ApiVersionSet"/> and served on every version in <paramref name="versions"/>.
    /// Use this for endpoints whose contract is unchanged across multiple major versions.
    /// </summary>
    public static RouteGroupBuilder MapApiVersions(this IEndpointRouteBuilder endpoints, params ApiVersion[] versions)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(versions);
        if (versions.Length == 0)
        {
            throw new ArgumentException("At least one API version is required.", nameof(versions));
        }

        var group = endpoints
            .MapGroup(VersionedRoutePrefix)
            .WithApiVersionSet(BuildApiVersionSet(endpoints));

        foreach (var version in versions)
        {
            group.MapToApiVersion(version);
        }

        return group;
    }

    /// <summary>
    /// The route group every version 1 endpoint is mapped under: <c>/api/v1</c>.
    /// </summary>
    public static RouteGroupBuilder MapApiV1(this IEndpointRouteBuilder endpoints)
        => endpoints.MapApiVersion(ApiVersions.V1);

    private static ApiVersionSet BuildApiVersionSet(IEndpointRouteBuilder endpoints)
    {
        var catalog = endpoints.ServiceProvider.GetService<IApiVersionCatalog>();
        var versions = catalog?.All ?? ApiVersions.All;

        var builder = endpoints.NewApiVersionSet().ReportApiVersions();

        foreach (var descriptor in versions)
        {
            if (descriptor.IsDeprecated)
            {
                builder.HasDeprecatedApiVersion(descriptor.Version);
            }
            else
            {
                builder.HasApiVersion(descriptor.Version);
            }
        }

        return builder.Build();
    }
}
