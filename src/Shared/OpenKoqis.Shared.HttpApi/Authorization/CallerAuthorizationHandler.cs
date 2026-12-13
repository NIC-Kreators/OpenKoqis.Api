using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.Application.Security;

namespace OpenKoqis.Shared.HttpApi.Authorization;

/// <summary>
/// Evaluates <see cref="CallerRequirement"/> and <see cref="AccessRequirement"/> by resolving the request's subject
/// (the JWT <c>sub</c> claim) to a <see cref="Caller"/> at most once per request.
/// </summary>
public sealed class CallerAuthorizationHandler(IHttpContextAccessor httpContextAccessor) : IAuthorizationHandler
{
    private const string SubjectClaimType = "sub";

    /// <inheritdoc />
    public async Task HandleAsync(AuthorizationHandlerContext context)
    {
        var requirements = context.PendingRequirements
            .Where(r => r is CallerRequirement or AccessRequirement)
            .ToList();
        if (requirements.Count == 0 || context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var subject = context.User.FindFirst(SubjectClaimType)?.Value;
        var httpContext = context.Resource as HttpContext ?? httpContextAccessor.HttpContext;
        if (string.IsNullOrEmpty(subject) || httpContext is null)
        {
            return;
        }

        var caller = await ResolveCallerAsync(httpContext, subject);
        if (caller is null)
        {
            return;
        }

        foreach (var requirement in requirements)
        {
            switch (requirement)
            {
                case CallerRequirement:
                    context.Succeed(requirement);
                    break;
                case AccessRequirement access when caller.Allows(access.Resource, access.Permission):
                    context.Succeed(requirement);
                    break;
            }
        }
    }

    private static async Task<Caller?> ResolveCallerAsync(HttpContext httpContext, string subject)
    {
        var feature = httpContext.Features.Get<ICallerFeature>();
        if (feature is not null)
        {
            return feature.Caller;
        }

        var resolver = httpContext.RequestServices.GetRequiredService<ICallerResolver>();
        var caller = await resolver.Resolve(subject, httpContext.RequestAborted);
        httpContext.Features.Set<ICallerFeature>(new CallerFeature(caller));
        return caller;
    }
}
