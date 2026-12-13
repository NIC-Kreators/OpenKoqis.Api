namespace OpenKoqis.Shared.Application.Dto;

/// <summary>
/// A page of query results together with the total number of available pages.
/// </summary>
public readonly record struct PaginatedResponseDto<T>(IReadOnlyList<T> Data, uint PagesAvailable);
