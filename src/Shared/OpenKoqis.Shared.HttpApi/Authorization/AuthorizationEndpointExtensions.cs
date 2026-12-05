using Microsoft.AspNetCore.Builder;

namespace OpenKoqis.Shared.HttpApi.Authorization;

/// <summary>
/// Endpoint conventions that protect endpoints with caller-based authorization.
/// </summary>
public static class AuthorizationEndpointExtensions
{
    /// <summary>
    /// Requires an authenticated caller holding <paramref name="permission"/> on <paramref name="resource"/>. May be
    /// chained to require several accesses.
    /// </summary>
    public static TBuilder RequireAccess<TBuilder>(this TBuilder builder, string resource, string permission)
        where TBuilder : IEndpointConventionBuilder
        => builder.RequireAuthorization(policy => policy
            .RequireAuthenticatedUser()
            .AddRequirements(new AccessRequirement(resource, permission)));

    /// <summary>
    /// Requires an authenticated request whose subject resolves to an active caller.
    /// </summary>
    public static TBuilder RequireCaller<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
        => builder.RequireAuthorization(policy => policy
            .RequireAuthenticatedUser()
            .AddRequirements(new CallerRequirement()));
}
