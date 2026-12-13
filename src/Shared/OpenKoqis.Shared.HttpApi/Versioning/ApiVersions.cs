using Asp.Versioning;

namespace OpenKoqis.Shared.HttpApi.Versioning;

/// <summary>
/// Lifecycle status of an advertised API version.
/// </summary>
public enum ApiVersionStatus
{
    /// <summary>
    /// Supported for new and existing clients.
    /// </summary>
    Active,

    /// <summary>
    /// Still served for backward compatibility, but scheduled for retirement.
    /// </summary>
    Deprecated,
}

/// <summary>
/// Metadata describing a single major API version exposed by the host.
/// </summary>
public sealed record ApiVersionDescriptor(
    ApiVersion Version,
    ApiVersionStatus Status = ApiVersionStatus.Active,
    DateTimeOffset? DeprecatedAt = null,
    DateTimeOffset? SunsetAt = null,
    Uri? MigrationGuide = null)
{
    /// <summary>
    /// The OpenAPI document / ApiExplorer group name for this version (e.g. <c>v1</c>).
    /// </summary>
    public string GroupName => ApiVersions.FormatGroupName(Version);

    /// <summary>
    /// Whether this version is deprecated.
    /// </summary>
    public bool IsDeprecated => Status == ApiVersionStatus.Deprecated;
}

/// <summary>
/// Provides the unified set of API versions exposed by the host.
/// </summary>
public interface IApiVersionCatalog
{
    /// <summary>
    /// All advertised API versions, ordered from oldest to newest.
    /// </summary>
    IReadOnlyList<ApiVersionDescriptor> All { get; }

    /// <summary>
    /// The newest active API version (or the newest version if all are deprecated).
    /// </summary>
    ApiVersionDescriptor Current { get; }
}

internal sealed class ApiVersionCatalog : IApiVersionCatalog
{
    public ApiVersionCatalog(IReadOnlyList<ApiVersionDescriptor> versions)
    {
        ArgumentNullException.ThrowIfNull(versions);
        if (versions.Count == 0)
        {
            throw new ArgumentException("At least one API version must be registered.", nameof(versions));
        }

        All = [.. versions.OrderBy(v => v.Version)];
        Current = All.LastOrDefault(v => !v.IsDeprecated) ?? All[^1];
    }

    public IReadOnlyList<ApiVersionDescriptor> All { get; }

    public ApiVersionDescriptor Current { get; }
}

/// <summary>
/// Central registry of OpenKoqis's unified major API versions.
/// </summary>
public static class ApiVersions
{
    /// <summary>
    /// API version 1 (<c>/api/v1/...</c>).
    /// </summary>
    public static readonly ApiVersion V1 = new(1);

    /// <summary>
    /// The default set of API versions exposed by the host.
    /// </summary>
    public static readonly IReadOnlyList<ApiVersionDescriptor> All =
    [
        new(V1, ApiVersionStatus.Active),
    ];

    /// <summary>
    /// Formats a major API version as its URL / OpenAPI group name (e.g. <c>v1</c>).
    /// </summary>
    public static string FormatGroupName(ApiVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return $"v{version.MajorVersion}";
    }
}
