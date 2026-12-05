namespace OpenKoqis.Shared.HttpApi.Routing;

/// <summary>
/// Paging parameters read from the query string. A <c>null</c> value means the endpoint applies its own default.
/// </summary>
/// <param name="Page">The 1-based page number.</param>
/// <param name="PageSize">The number of items per page.</param>
public sealed record PageQuery(uint? Page, uint? PageSize);
