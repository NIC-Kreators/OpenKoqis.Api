using Microsoft.AspNetCore.Authorization;

namespace OpenKoqis.Shared.HttpApi.Authorization;

/// <summary>
/// Requires the request's subject to resolve to an active caller, whatever access they hold.
/// </summary>
public sealed class CallerRequirement : IAuthorizationRequirement;
