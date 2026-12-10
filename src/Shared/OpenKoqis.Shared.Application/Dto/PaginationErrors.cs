using ErrorOr;

namespace OpenKoqis.Shared.Application.Dto;

/// <summary>
/// Errors produced while validating a <see cref="PaginatedRequestDto"/>.
/// </summary>
public static class PaginationErrors
{
    public const string MaxPageSizeMetadataKey = "MaxPageSize";

    public static Error PageZero => Error.Validation(code: "PaginatedRequest.PageZero");

    public static Error PageSizeOutOfRange(uint maxPageSize) => Error.Validation(
        code: "PaginatedRequest.PageSizeOutOfRange",
        metadata: new Dictionary<string, object> { [MaxPageSizeMetadataKey] = maxPageSize });
}
