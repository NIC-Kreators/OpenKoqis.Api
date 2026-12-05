using AwesomeAssertions;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using OpenKoqis.Shared.Application.Dto;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Keycloak;

public class KeycloakIdentityProviderTests : HumansIntegrationTest
{
    private static string ShortPassword => new('x', KeycloakAdmin.MinPasswordLength - 1);

    private static string UniqueLetters(int length)
        => new([.. UniqueSuffix().Take(length).Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16)))]);

    private static IIdentityProvider ProviderOf(AsyncServiceScope scope)
        => scope.ServiceProvider.GetRequiredService<IIdentityProvider>();

    private static async Task<Identity> CreateIdentityAsync(IIdentityProvider provider, Login login)
    {
        var created = await provider.Create(login, Password);
        created.IsError.Should().BeFalse();
        return created.Value;
    }

    /// <summary>
    /// A username Keycloak accepts that is not a valid OpenKoqis login: it starts with a digit.
    /// </summary>
    private static string NotALoginUsername(string? prefix = null) => $"9{prefix ?? UniqueLetters(8)}.{UniqueLetters(8)}";

    /// <summary>
    /// Creates a user outside OpenKoqis; by default with an LDAP-style dotted username such as <c>john.doe</c>.
    /// </summary>
    private async Task<(string Id, string Username, string Email)> CreateForeignUserAsync(string? username = null)
    {
        username ??= $"{UniqueLetters(8)}.{UniqueLetters(8)}";
        var email = UniqueEmail();
        var id = await Fixture.KeycloakAdmin.CreateForeignUserAsync(username, email, Password);
        return (id, username, email);
    }

    /// <summary>
    /// Creating an identity with a username login returns an enabled identity with that login that exists in Keycloak.
    /// </summary>
    [Test]
    public async Task Create_UsernameLogin_ReturnsEnabledIdentityStoredInKeycloak()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<Identity> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).Create(login, Password);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Login.Should().Be(login);
        result.Value.IsEnabled.Should().BeTrue();
        var stored = await Fixture.KeycloakAdmin.FindUserAsync(result.Value.Id);
        stored.Should().NotBeNull();
        stored!["enabled"]!.GetValue<bool>().Should().BeTrue();
    }

    /// <summary>
    /// Creating an identity with an email login returns an identity with that login and stores the email on the
    /// Keycloak user.
    /// </summary>
    [Test]
    public async Task Create_EmailLogin_ReturnsEnabledIdentityWithEmailStoredInKeycloak()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueEmail());
        ErrorOr<Identity> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).Create(login, Password);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Login.Should().Be(login);
        result.Value.IsEnabled.Should().BeTrue();
        var stored = await Fixture.KeycloakAdmin.FindUserAsync(result.Value.Id);
        stored.Should().NotBeNull();
        stored!["email"]!.GetValue<string>().Should().Be(login.Value);
    }

    /// <summary>
    /// Creating an identity with a phone number login returns an enabled identity with that login that exists in
    /// Keycloak.
    /// </summary>
    [Test]
    public async Task Create_PhoneLogin_ReturnsEnabledIdentityStoredInKeycloak()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniquePhoneNumber());
        ErrorOr<Identity> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).Create(login, Password);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Login.Should().Be(login);
        result.Value.IsEnabled.Should().BeTrue();
        (await Fixture.KeycloakAdmin.FindUserAsync(result.Value.Id)).Should().NotBeNull();
    }

    /// <summary>
    /// Creating a second identity with a login that is taken fails with <c>AlreadyExists</c>.
    /// </summary>
    [Test]
    public async Task Create_LoginAlreadyTaken_FailsWithAlreadyExists()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<Identity> result;

        await using (var scope = host.NewScope())
            await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).Create(login, Password);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(IdentityErrors.AlreadyExists(login).Code);
    }

    /// <summary>
    /// Creating an identity with a password that violates the realm's policy fails with <c>PasswordRejected</c> and
    /// creates nothing.
    /// </summary>
    [Test]
    public async Task Create_PasswordViolatesPolicy_FailsWithPasswordRejectedAndCreatesNothing()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<Identity> result;
        Identity? found;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).Create(login, ShortPassword);

        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindByLogin(login);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(IdentityErrors.PasswordRejected("x").Code);
        found.Should().BeNull();
    }

    /// <summary>
    /// An identity created with a username login is found by that login with the same id, login and enabled flag.
    /// </summary>
    [Test]
    public async Task FindByLogin_UsernameLogin_FindsCreatedIdentity()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        Identity created;
        Identity? found;

        await using (var scope = host.NewScope())
            created = await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindByLogin(login);

        // Assert
        found.Should().NotBeNull();
        found!.Id.Should().Be(created.Id);
        found.Login.Should().Be(login);
        found.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// An identity created with an email login is found by that login with the same id, login and enabled flag.
    /// </summary>
    [Test]
    public async Task FindByLogin_EmailLogin_FindsCreatedIdentity()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueEmail());
        Identity created;
        Identity? found;

        await using (var scope = host.NewScope())
            created = await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindByLogin(login);

        // Assert
        found.Should().NotBeNull();
        found!.Id.Should().Be(created.Id);
        found.Login.Should().Be(login);
        found.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// An identity created with a phone number login is found by that login with the same id, login and enabled flag.
    /// </summary>
    [Test]
    public async Task FindByLogin_PhoneLogin_FindsCreatedIdentity()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniquePhoneNumber());
        Identity created;
        Identity? found;

        await using (var scope = host.NewScope())
            created = await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindByLogin(login);

        // Assert
        found.Should().NotBeNull();
        found!.Id.Should().Be(created.Id);
        found.Login.Should().Be(login);
        found.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// A login nobody has is not found.
    /// </summary>
    [Test]
    public async Task FindByLogin_UnknownLogin_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        Identity? found;

        // Act
        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindByLogin(LoginOf(UniqueUsername()));

        // Assert
        found.Should().BeNull();
    }

    /// <summary>
    /// A user created outside OpenKoqis with an LDAP-style dotted username is found by that username, and the
    /// identity's login is the username.
    /// </summary>
    [Test]
    public async Task FindByLogin_ForeignUserWithDottedUsername_ReturnsIdentityWithUsernameLogin()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var foreign = await CreateForeignUserAsync();
        var login = LoginOf(foreign.Username);
        Identity? found;

        // Act
        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindByLogin(login);

        // Assert
        found.Should().NotBeNull();
        found!.Id.Should().Be(foreign.Id);
        found.Login.Should().BeOfType<Username>();
        found.Login.Should().Be(login);
        found.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// A user created outside OpenKoqis with a username that is not a valid login is found by its email, and the
    /// identity's login is that email.
    /// </summary>
    [Test]
    public async Task FindByLogin_ForeignUserWithInvalidUsernameByEmail_ReturnsIdentityWithEmailLogin()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var foreign = await CreateForeignUserAsync(NotALoginUsername());
        var login = LoginOf(foreign.Email);
        Identity? found;

        // Act
        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindByLogin(login);

        // Assert
        found.Should().NotBeNull();
        found!.Id.Should().Be(foreign.Id);
        found.Login.Should().BeOfType<Email>();
        found.Login.Should().Be(login);
        found.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// An identity is found by its provider-side id with the same login and enabled flag.
    /// </summary>
    [Test]
    public async Task FindById_ExistingIdentity_ReturnsIdentity()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        Identity created;
        Identity? found;

        await using (var scope = host.NewScope())
            created = await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindById(created.Id);

        // Assert
        found.Should().NotBeNull();
        found!.Id.Should().Be(created.Id);
        found.Login.Should().Be(login);
        found.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// An id nobody has is not found.
    /// </summary>
    [Test]
    public async Task FindById_UnknownId_ReturnsNull()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        Identity? found;

        // Act
        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindById(Guid.NewGuid().ToString());

        // Assert
        found.Should().BeNull();
    }

    /// <summary>
    /// Searching a shared username prefix returns exactly the identities that carry it, with their logins and
    /// enabled flags.
    /// </summary>
    [Test]
    public async Task SearchByLogin_SharedPrefix_ReturnsOnlyMatchingIdentities()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var prefix = $"s{UniqueSuffix()[..10]}";
        var logins = new[] { "a", "b", "c" }.Select(s => LoginOf(prefix + s)).ToArray();
        PaginatedResponseDto<Identity> page;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);

            foreach (var login in logins)
                await CreateIdentityAsync(provider, login);

            await CreateIdentityAsync(provider, LoginOf(UniqueUsername()));
        }

        // Act
        await using (var scope = host.NewScope())
            page = await ProviderOf(scope).SearchByLogin(prefix);

        // Assert
        page.Data.Select(i => i.Login).Should().BeEquivalentTo(logins);
        page.Data.Should().OnlyContain(i => i.IsEnabled);
        page.PagesAvailable.Should().Be(1);
    }

    /// <summary>
    /// Searching with a page size of 2 splits three matches into a page of two and a page of one, and reports two
    /// pages available.
    /// </summary>
    [Test]
    public async Task SearchByLogin_PageSizeTwo_SplitsMatchesAcrossPages()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var prefix = $"s{UniqueSuffix()[..10]}";
        var logins = new[] { "a", "b", "c" }.Select(s => LoginOf(prefix + s)).ToArray();
        PaginatedResponseDto<Identity> first;
        PaginatedResponseDto<Identity> second;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);

            foreach (var login in logins)
                await CreateIdentityAsync(provider, login);
        }

        // Act
        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            first = await provider.SearchByLogin(prefix, PaginatedRequestDto.Create(1, 2).Value);
            second = await provider.SearchByLogin(prefix, PaginatedRequestDto.Create(2, 2).Value);
        }

        // Assert
        first.Data.Should().HaveCount(2);
        second.Data.Should().HaveCount(1);
        first.PagesAvailable.Should().Be(2);
        second.PagesAvailable.Should().Be(2);
        first.Data.Concat(second.Data).Select(i => i.Login).Should().BeEquivalentTo(logins);
    }

    /// <summary>
    /// Search matches a fragment from the middle of a login, not only its start.
    /// </summary>
    [Test]
    public async Task SearchByLogin_FragmentFromMiddle_FindsIdentities()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var prefix = $"s{UniqueSuffix()[..10]}";
        var fragment = prefix[3..9];
        var logins = new[] { "a", "b", "c" }.Select(s => LoginOf(prefix + s)).ToArray();
        PaginatedResponseDto<Identity> page;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);

            foreach (var login in logins)
                await CreateIdentityAsync(provider, login);
        }

        // Act
        await using (var scope = host.NewScope())
            page = await ProviderOf(scope).SearchByLogin(fragment);

        // Assert
        page.Data.Select(i => i.Login).Should().BeEquivalentTo(logins);
    }

    /// <summary>
    /// A user created outside OpenKoqis with an LDAP-style dotted username is found by a fragment of it and comes back
    /// with the username as the login.
    /// </summary>
    [Test]
    public async Task SearchByLogin_ForeignUserWithDottedUsername_ReturnsIdentityWithUsernameLogin()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var first = UniqueLetters(10);
        var foreign = await CreateForeignUserAsync($"{first}.{UniqueLetters(8)}");
        PaginatedResponseDto<Identity> page;

        // Act
        await using (var scope = host.NewScope())
            page = await ProviderOf(scope).SearchByLogin(first);

        // Assert
        var identity = page.Data.Should().ContainSingle().Subject;
        identity.Id.Should().Be(foreign.Id);
        identity.Login.Should().BeOfType<Username>();
        identity.Login.Should().Be(LoginOf(foreign.Username));
        identity.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// A user created outside OpenKoqis with a username that is not a valid login is found by a fragment of that
    /// username and comes back with its email as the login.
    /// </summary>
    [Test]
    public async Task SearchByLogin_ForeignUserWithInvalidUsername_ReturnsIdentityWithEmailLogin()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var first = UniqueLetters(10);
        var foreign = await CreateForeignUserAsync(NotALoginUsername(first));
        PaginatedResponseDto<Identity> page;

        // Act
        await using (var scope = host.NewScope())
            page = await ProviderOf(scope).SearchByLogin(first);

        // Assert
        var identity = page.Data.Should().ContainSingle().Subject;
        identity.Id.Should().Be(foreign.Id);
        identity.Login.Should().BeOfType<Email>();
        identity.Login.Should().Be(LoginOf(foreign.Email));
        identity.IsEnabled.Should().BeTrue();
    }

    /// <summary>
    /// Search reports a disabled identity as not enabled.
    /// </summary>
    [Test]
    public async Task SearchByLogin_DisabledIdentity_ReportsItAsNotEnabled()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        PaginatedResponseDto<Identity> page;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            var created = await CreateIdentityAsync(provider, login);
            (await provider.SetEnabled(created.Id, false)).IsError.Should().BeFalse();
        }

        // Act
        await using (var scope = host.NewScope())
            page = await ProviderOf(scope).SearchByLogin(login.Value);

        // Assert
        var identity = page.Data.Should().ContainSingle().Subject;
        identity.Login.Should().Be(login);
        identity.IsEnabled.Should().BeFalse();
    }

    /// <summary>
    /// A term that matches no login returns an empty page and no pages available.
    /// </summary>
    [Test]
    public async Task SearchByLogin_TermMatchesNothing_ReturnsEmptyPage()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        PaginatedResponseDto<Identity> page;

        // Act
        await using (var scope = host.NewScope())
            page = await ProviderOf(scope).SearchByLogin($"nomatch{UniqueSuffix()}");

        // Assert
        page.Data.Should().BeEmpty();
        page.PagesAvailable.Should().Be(0);
    }

    /// <summary>
    /// Valid credentials yield a non-empty access token and refresh token.
    /// </summary>
    [Test]
    public async Task RequestTokens_ValidCredentials_ReturnsTokens()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<TokensDto> result;

        await using (var scope = host.NewScope())
            await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RequestTokens(login, Password);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.AccessToken.Should().NotBeNullOrEmpty();
        result.Value.RefreshToken.Should().NotBeNullOrEmpty();
    }

    /// <summary>
    /// The access token is issued for the OpenKoqis client and its subject is the identity id.
    /// </summary>
    [Test]
    public async Task RequestTokens_ValidCredentials_AccessTokenCarriesAudienceAndIdentityIdAsSubject()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        Identity identity;
        ErrorOr<TokensDto> result;

        await using (var scope = host.NewScope())
            identity = await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RequestTokens(login, Password);

        // Assert
        result.IsError.Should().BeFalse();
        var token = new JsonWebToken(result.Value.AccessToken);
        token.Audiences.Should().Contain(KeycloakAdmin.ClientId);
        token.Subject.Should().Be(identity.Id);
    }

    /// <summary>
    /// A user created outside OpenKoqis with an LDAP-style dotted username can sign in with that username.
    /// </summary>
    [Test]
    public async Task RequestTokens_ForeignUserWithDottedUsername_ReturnsTokens()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var foreign = await CreateForeignUserAsync();
        ErrorOr<TokensDto> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RequestTokens(LoginOf(foreign.Username), Password);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.AccessToken.Should().NotBeNullOrEmpty();
        result.Value.RefreshToken.Should().NotBeNullOrEmpty();
    }

    /// <summary>
    /// A user created outside OpenKoqis with a username that is not a valid login can sign in with its email.
    /// </summary>
    [Test]
    public async Task RequestTokens_ForeignUserWithEmailLogin_ReturnsTokens()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var foreign = await CreateForeignUserAsync(NotALoginUsername());
        ErrorOr<TokensDto> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RequestTokens(LoginOf(foreign.Email), Password);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.AccessToken.Should().NotBeNullOrEmpty();
        result.Value.RefreshToken.Should().NotBeNullOrEmpty();
    }

    /// <summary>
    /// A wrong password fails with <c>InvalidCredentials</c>.
    /// </summary>
    [Test]
    public async Task RequestTokens_WrongPassword_FailsWithInvalidCredentials()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<TokensDto> result;

        await using (var scope = host.NewScope())
            await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RequestTokens(login, Password + "-wrong");

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(IdentityErrors.InvalidCredentials.Code);
    }

    /// <summary>
    /// A login nobody has fails with <c>InvalidCredentials</c>, indistinguishable from a wrong password.
    /// </summary>
    [Test]
    public async Task RequestTokens_UnknownLogin_FailsWithInvalidCredentials()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        ErrorOr<TokensDto> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RequestTokens(LoginOf(UniqueUsername()), Password);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(IdentityErrors.InvalidCredentials.Code);
    }

    /// <summary>
    /// A disabled identity with the right password fails with <c>InvalidCredentials</c>.
    /// </summary>
    [Test]
    public async Task RequestTokens_DisabledIdentity_FailsWithInvalidCredentials()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<TokensDto> result;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            var created = await CreateIdentityAsync(provider, login);
            (await provider.SetEnabled(created.Id, false)).IsError.Should().BeFalse();
        }

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RequestTokens(login, Password);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(IdentityErrors.InvalidCredentials.Code);
    }

    /// <summary>
    /// A valid refresh token is exchanged for a new non-empty pair whose access token differs from the first one.
    /// </summary>
    [Test]
    public async Task RefreshTokens_ValidRefreshToken_ReturnsNewTokens()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        TokensDto original;
        ErrorOr<TokensDto> result;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            await CreateIdentityAsync(provider, login);
            original = (await provider.RequestTokens(login, Password)).Value;
        }

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RefreshTokens(original.RefreshToken);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.AccessToken.Should().NotBeNullOrEmpty();
        result.Value.RefreshToken.Should().NotBeNullOrEmpty();
        result.Value.AccessToken.Should().NotBe(original.AccessToken);
    }

    /// <summary>
    /// A string that is not a refresh token fails with <c>InvalidRefreshToken</c>.
    /// </summary>
    [Test]
    public async Task RefreshTokens_GarbageToken_FailsWithInvalidRefreshToken()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        ErrorOr<TokensDto> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RefreshTokens($"garbage-{UniqueSuffix()}");

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(IdentityErrors.InvalidRefreshToken.Code);
    }

    /// <summary>
    /// A refresh token that was revoked fails with <c>InvalidRefreshToken</c>.
    /// </summary>
    [Test]
    public async Task RefreshTokens_RevokedToken_FailsWithInvalidRefreshToken()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        TokensDto tokens;
        ErrorOr<TokensDto> result;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            await CreateIdentityAsync(provider, login);
            tokens = (await provider.RequestTokens(login, Password)).Value;
            (await provider.RevokeTokens(tokens.RefreshToken)).IsError.Should().BeFalse();
        }

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RefreshTokens(tokens.RefreshToken);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(IdentityErrors.InvalidRefreshToken.Code);
    }

    /// <summary>
    /// Revoking a valid refresh token succeeds.
    /// </summary>
    [Test]
    public async Task RevokeTokens_ValidRefreshToken_Succeeds()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        TokensDto tokens;
        ErrorOr<Success> result;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            await CreateIdentityAsync(provider, login);
            tokens = (await provider.RequestTokens(login, Password)).Value;
        }

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RevokeTokens(tokens.RefreshToken);

        // Assert
        result.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Revoking a string that is not a refresh token succeeds.
    /// </summary>
    [Test]
    public async Task RevokeTokens_GarbageToken_Succeeds()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        ErrorOr<Success> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RevokeTokens($"garbage-{UniqueSuffix()}");

        // Assert
        result.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Revoking a refresh token that is already revoked succeeds.
    /// </summary>
    [Test]
    public async Task RevokeTokens_AlreadyRevokedToken_Succeeds()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        TokensDto tokens;
        ErrorOr<Success> result;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            await CreateIdentityAsync(provider, login);
            tokens = (await provider.RequestTokens(login, Password)).Value;
            (await provider.RevokeTokens(tokens.RefreshToken)).IsError.Should().BeFalse();
        }

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).RevokeTokens(tokens.RefreshToken);

        // Assert
        result.IsError.Should().BeFalse();
    }

    /// <summary>
    /// After the password is set, the old password no longer signs in and the new one does.
    /// </summary>
    [Test]
    public async Task SetPassword_ValidPassword_ReplacesOldPassword()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        var newPassword = Password + "-changed";
        ErrorOr<Success> result;
        ErrorOr<TokensDto> withOld;
        ErrorOr<TokensDto> withNew;
        Identity created;

        await using (var scope = host.NewScope())
            created = await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).SetPassword(created.Id, newPassword);

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            withOld = await provider.RequestTokens(login, Password);
            withNew = await provider.RequestTokens(login, newPassword);
        }

        // Assert
        result.IsError.Should().BeFalse();
        withOld.IsError.Should().BeTrue();
        withOld.FirstError.Code.Should().Be(IdentityErrors.InvalidCredentials.Code);
        withNew.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Setting a password for an id nobody has fails with <c>NotFoundById</c>.
    /// </summary>
    [Test]
    public async Task SetPassword_UnknownId_FailsWithNotFoundById()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var id = Guid.NewGuid().ToString();
        ErrorOr<Success> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).SetPassword(id, Password);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(IdentityErrors.NotFoundById(id).Code);
    }

    /// <summary>
    /// A password that violates the realm's policy fails with <c>PasswordRejected</c> and leaves the old password
    /// working.
    /// </summary>
    [Test]
    public async Task SetPassword_PasswordViolatesPolicy_FailsWithPasswordRejectedAndKeepsOldPassword()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<Success> result;
        ErrorOr<TokensDto> withOld;
        Identity created;

        await using (var scope = host.NewScope())
            created = await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).SetPassword(created.Id, ShortPassword);

        await using (var scope = host.NewScope())
            withOld = await ProviderOf(scope).RequestTokens(login, Password);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be(IdentityErrors.PasswordRejected("x").Code);
        withOld.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Disabling an identity reports it as not enabled in Keycloak and through the provider, and sign-in fails with
    /// <c>InvalidCredentials</c>.
    /// </summary>
    [Test]
    public async Task SetEnabled_False_DisablesIdentityAndRejectsSignIn()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<Success> result;
        Identity created;
        Identity? found;
        ErrorOr<TokensDto> signIn;

        await using (var scope = host.NewScope())
            created = await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).SetEnabled(created.Id, false);

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            found = await provider.FindById(created.Id);
            signIn = await provider.RequestTokens(login, Password);
        }

        // Assert
        result.IsError.Should().BeFalse();
        found.Should().NotBeNull();
        found!.IsEnabled.Should().BeFalse();
        var stored = await Fixture.KeycloakAdmin.FindUserAsync(created.Id);
        stored!["enabled"]!.GetValue<bool>().Should().BeFalse();
        signIn.IsError.Should().BeTrue();
        signIn.FirstError.Code.Should().Be(IdentityErrors.InvalidCredentials.Code);
    }

    /// <summary>
    /// Disabling an identity ends its sessions, so a refresh token issued before no longer works.
    /// </summary>
    [Test]
    public async Task SetEnabled_False_InvalidatesRefreshTokensIssuedBefore()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        TokensDto tokens;
        ErrorOr<TokensDto> refreshed;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            var created = await CreateIdentityAsync(provider, login);
            tokens = (await provider.RequestTokens(login, Password)).Value;

            // Act
            (await provider.SetEnabled(created.Id, false)).IsError.Should().BeFalse();
        }

        await using (var scope = host.NewScope())
            refreshed = await ProviderOf(scope).RefreshTokens(tokens.RefreshToken);

        // Assert
        refreshed.IsError.Should().BeTrue();
        refreshed.FirstError.Code.Should().Be(IdentityErrors.InvalidRefreshToken.Code);
    }

    /// <summary>
    /// Enabling a disabled identity again lets it sign in.
    /// </summary>
    [Test]
    public async Task SetEnabled_TrueAfterFalse_AllowsSignIn()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<Success> result;
        Identity created;
        Identity? found;
        ErrorOr<TokensDto> signIn;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            created = await CreateIdentityAsync(provider, login);
            (await provider.SetEnabled(created.Id, false)).IsError.Should().BeFalse();
        }

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).SetEnabled(created.Id, true);

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            found = await provider.FindById(created.Id);
            signIn = await provider.RequestTokens(login, Password);
        }

        // Assert
        result.IsError.Should().BeFalse();
        found!.IsEnabled.Should().BeTrue();
        (await Fixture.KeycloakAdmin.FindUserAsync(created.Id))!["enabled"]!.GetValue<bool>().Should().BeTrue();
        signIn.IsError.Should().BeFalse();
    }

    /// <summary>
    /// Enabling or disabling an id nobody has fails with <c>NotFoundById</c>.
    /// </summary>
    [Test]
    public async Task SetEnabled_UnknownId_FailsWithNotFoundById()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var id = Guid.NewGuid().ToString();
        ErrorOr<Success> disabling;
        ErrorOr<Success> enabling;

        // Act
        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            disabling = await provider.SetEnabled(id, false);
            enabling = await provider.SetEnabled(id, true);
        }

        // Assert
        disabling.IsError.Should().BeTrue();
        disabling.FirstError.Code.Should().Be(IdentityErrors.NotFoundById(id).Code);
        enabling.IsError.Should().BeTrue();
        enabling.FirstError.Code.Should().Be(IdentityErrors.NotFoundById(id).Code);
    }

    /// <summary>
    /// Deleting an identity removes it from the provider and from Keycloak.
    /// </summary>
    [Test]
    public async Task Delete_ExistingIdentity_RemovesIdentity()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var login = LoginOf(UniqueUsername());
        ErrorOr<Deleted> result;
        Identity created;
        Identity? found;

        await using (var scope = host.NewScope())
            created = await CreateIdentityAsync(ProviderOf(scope), login);

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).Delete(created.Id);

        await using (var scope = host.NewScope())
            found = await ProviderOf(scope).FindById(created.Id);

        // Assert
        result.IsError.Should().BeFalse();
        found.Should().BeNull();
        (await Fixture.KeycloakAdmin.FindUserAsync(created.Id)).Should().BeNull();
    }

    /// <summary>
    /// Deleting an identity that was already deleted succeeds, so compensating calls can be retried.
    /// </summary>
    [Test]
    public async Task Delete_AlreadyDeletedIdentity_Succeeds()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        ErrorOr<Deleted> result;
        Identity created;

        await using (var scope = host.NewScope())
        {
            var provider = ProviderOf(scope);
            created = await CreateIdentityAsync(provider, LoginOf(UniqueUsername()));
            (await provider.Delete(created.Id)).IsError.Should().BeFalse();
        }

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).Delete(created.Id);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Should().Be(Result.Deleted);
    }

    /// <summary>
    /// Deleting an id nobody ever had succeeds.
    /// </summary>
    [Test]
    public async Task Delete_UnknownId_Succeeds()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        ErrorOr<Deleted> result;

        // Act
        await using (var scope = host.NewScope())
            result = await ProviderOf(scope).Delete(Guid.NewGuid().ToString());

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Should().Be(Result.Deleted);
    }
}
