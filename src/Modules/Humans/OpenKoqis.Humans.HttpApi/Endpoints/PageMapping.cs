using OpenKoqis.Shared.Application.Dto;
using OpenKoqis.Shared.HttpApi.Routing;

namespace OpenKoqis.Humans.HttpApi.Endpoints;

internal static class PageMapping
{
    /// <summary>
    /// Applies the default page (1) and page size when the query leaves them out.
    /// </summary>
    public static (uint Page, uint PageSize) Resolve(PageQuery query)
        => (query.Page ?? 1, query.PageSize ?? PaginatedRequestDto.DefaultPageSize);

    public static PageResponse<TOut> ToResponse<TIn, TOut>(
        PaginatedResponseDto<TIn> page,
        uint requestedPage,
        uint requestedPageSize,
        Func<TIn, TOut> map)
        => new([.. page.Data.Select(map)], requestedPage, requestedPageSize, page.PagesAvailable);
}
