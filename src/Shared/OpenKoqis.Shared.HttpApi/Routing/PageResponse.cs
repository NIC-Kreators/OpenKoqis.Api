namespace OpenKoqis.Shared.HttpApi.Routing;

/// <summary>
/// One page of a larger result.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Items">The items on this page.</param>
/// <param name="Page">The 1-based page number.</param>
/// <param name="PageSize">The maximum number of items per page.</param>
/// <param name="PagesAvailable">The total number of pages.</param>
public sealed record PageResponse<T>(IReadOnlyList<T> Items, uint Page, uint PageSize, uint PagesAvailable);
