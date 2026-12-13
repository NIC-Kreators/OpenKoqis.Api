using Microsoft.AspNetCore.Http;
using OpenKoqis.Shared.Application.Security;

namespace OpenKoqis.Shared.HttpApi.Authorization;

/// <summary>
/// Access to the caller behind the current request.
/// </summary>
public static class HttpContextCallerExtensions
{
    /// <summary>
    /// Returns the caller authorization resolved for the request.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The endpoint is not protected with <c>RequireCaller</c> or <c>RequireAccess</c>, or authorization has not run.
    /// </exception>
    public static Caller GetCaller(this HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        return httpContext.Features.Get<ICallerFeature>()?.Caller
            ?? throw new InvalidOperationException(
                "No caller is available for this request. Protect the endpoint with RequireCaller() or RequireAccess().");
    }
}
