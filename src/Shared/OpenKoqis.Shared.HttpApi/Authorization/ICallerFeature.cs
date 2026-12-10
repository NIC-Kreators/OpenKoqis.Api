using OpenKoqis.Shared.Application.Security;

namespace OpenKoqis.Shared.HttpApi.Authorization;

/// <summary>
/// Request feature holding the caller resolved for the current request.
/// </summary>
public interface ICallerFeature
{
    /// <summary>
    /// The caller the request's subject resolved to; <c>null</c> when the subject has no active user.
    /// </summary>
    Caller? Caller { get; }
}

internal sealed class CallerFeature(Caller? caller) : ICallerFeature
{
    public Caller? Caller { get; } = caller;
}
