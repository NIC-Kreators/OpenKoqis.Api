using Microsoft.AspNetCore.Authorization;

namespace OpenKoqis.Shared.HttpApi.Authorization;

/// <summary>
/// Requires the caller to hold <paramref name="Permission"/> on <paramref name="Resource"/>.
/// </summary>
/// <param name="Resource">The resource the endpoint operates on.</param>
/// <param name="Permission">The permission the endpoint needs on that resource.</param>
public sealed record AccessRequirement(string Resource, string Permission) : IAuthorizationRequirement;
