using ErrorOr;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Dto;

namespace OpenKoqis.Humans.Infrastructure.Keycloak;

/// <summary>
/// The Humans module's adapter to Keycloak: accounts, credentials and tokens as <see cref="IIdentityProvider"/>, and
/// roles and access pushed onto the module's own client as <see cref="IAccessProjection"/>. Both go through the same
/// realm, client and service-account connection.
/// </summary>
internal sealed class KeycloakApi(
    HttpClient httpClient,
    IOptions<KeycloakOptions> options,
    ILogger<KeycloakApi> logger) : IIdentityProvider, IAccessProjection
{
    private readonly HttpClient _httpClient = httpClient;
    private readonly IOptions<KeycloakOptions> _options = options;
    private readonly ILogger<KeycloakApi> _logger = logger;

    public Task<Identity?> FindByLogin(Login login, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<Identity?> FindById(string identityId, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<PaginatedResponseDto<Identity>> SearchByLogin(string term, PaginatedRequestDto pageRequest = default, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<TokensDto>> RequestTokens(Login login, string password, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<TokensDto>> RefreshTokens(string refreshToken, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<Success>> RevokeTokens(string refreshToken, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<Identity>> Create(Login login, string password, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<Success>> SetPassword(string identityId, string password, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<Success>> SetEnabled(string identityId, bool isEnabled, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<Deleted>> Delete(string identityId, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<Success>> RoleChanged(Role role, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<Success>> RoleDeleted(RoleId roleId, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<ErrorOr<Success>> UserAccessChanged(User user, Role? role, CancellationToken ct = default)
        => throw new NotImplementedException();
}
