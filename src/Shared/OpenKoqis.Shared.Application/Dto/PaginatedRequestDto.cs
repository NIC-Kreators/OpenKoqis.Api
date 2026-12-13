using ErrorOr;

namespace OpenKoqis.Shared.Application.Dto;

/// <summary>
/// Validated 1-based pagination parameters (<see cref="Page"/> and <see cref="PageSize"/>).
/// </summary>
public readonly record struct PaginatedRequestDto
{
    public const uint DefaultPageSize = 20;
    public const uint MaxPageSize = 1000;

    private readonly uint _page;
    private readonly uint _pageSize;

    public uint Page => _page == 0 ? 1 : _page;
    public uint PageSize => _pageSize == 0 ? DefaultPageSize : _pageSize;

    private PaginatedRequestDto(uint page, uint pageSize)
    {
        (_page, _pageSize) = (page, pageSize);
    }

    /// <summary>
    /// Creates a validated <see cref="PaginatedRequestDto"/>, rejecting zero page numbers or out-of-range page sizes.
    /// </summary>
    public static ErrorOr<PaginatedRequestDto> Create(uint page, uint pageSize)
    {
        if (page == 0)
            return PaginationErrors.PageZero;

        if (pageSize is 0 or > MaxPageSize)
            return PaginationErrors.PageSizeOutOfRange(MaxPageSize);

        return new PaginatedRequestDto(page, pageSize);
    }
}
