using System.Text.Json.Serialization;

namespace OpenKoqis.Shared.HttpApi.Results;

/// <summary>
/// One error in the <c>errors</c> extension of a problem response.
/// </summary>
/// <param name="Code">The error code.</param>
/// <param name="Description">The human-readable description.</param>
/// <param name="Metadata">Extra data attached to the error; omitted when there is none.</param>
public sealed record ErrorDetail(
    string Code,
    string Description,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, object>? Metadata);
