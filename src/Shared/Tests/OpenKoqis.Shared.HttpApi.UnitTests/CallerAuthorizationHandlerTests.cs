using System.Security.Claims;
using AwesomeAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.HttpApi.Authorization;
using OpenKoqis.Shared.Kernel.Ids;
using KernelAccess = OpenKoqis.Shared.Kernel.Access.Access;

namespace OpenKoqis.Shared.HttpApi.UnitTests;

public class CallerAuthorizationHandlerTests
{
    private readonly ICallerResolver _resolver = Substitute.For<ICallerResolver>();
    private readonly DefaultHttpContext _httpContext = new();
    private readonly CallerAuthorizationHandler _handler = new(new HttpContextAccessor());

    public CallerAuthorizationHandlerTests()
    {
        _httpContext.RequestServices = new ServiceCollection().AddSingleton(_resolver).BuildServiceProvider();
    }

    private static Caller CallerWith(params string[] access) => new(
        UserId.New(),
        false,
        access.Select(a => KernelAccess.Parse(a).Value).ToHashSet());

    private static ClaimsPrincipal Authenticated(string? subject = "idp-1")
    {
        var claims = subject is null ? [] : new[] { new Claim("sub", subject) };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private AuthorizationHandlerContext ContextFor(ClaimsPrincipal user, params IAuthorizationRequirement[] requirements)
        => new(requirements, user, _httpContext);

    private void ResolvesTo(Caller? caller)
        => _resolver.Resolve("idp-1", Arg.Any<CancellationToken>()).Returns(caller);

    /// <summary>
    /// A request without an authenticated user fails without touching the resolver.
    /// </summary>
    [Test]
    public async Task Handle_Unauthenticated_DoesNotSucceedAndSkipsResolver()
    {
        // Arrange
        var context = ContextFor(new ClaimsPrincipal(new ClaimsIdentity()), new CallerRequirement());

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await _resolver.DidNotReceiveWithAnyArgs().Resolve(default!, default);
    }

    /// <summary>
    /// An authenticated user without a <c>sub</c> claim cannot be resolved to a caller.
    /// </summary>
    [Test]
    public async Task Handle_NoSubjectClaim_DoesNotSucceed()
    {
        // Arrange
        var context = ContextFor(Authenticated(subject: null), new CallerRequirement());

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await _resolver.DidNotReceiveWithAnyArgs().Resolve(default!, default);
    }

    /// <summary>
    /// A subject no active user is linked to does not satisfy any requirement.
    /// </summary>
    [Test]
    public async Task Handle_UnknownSubject_DoesNotSucceed()
    {
        // Arrange
        ResolvesTo(null);
        var context = ContextFor(Authenticated(), new CallerRequirement(), new AccessRequirement("user", "read"));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        context.PendingRequirements.Should().HaveCount(2);
    }

    /// <summary>
    /// The root is allowed every access requirement.
    /// </summary>
    [Test]
    public async Task Handle_Root_SucceedsAnyAccess()
    {
        // Arrange
        ResolvesTo(new Caller(UserId.New(), true, new HashSet<KernelAccess>()));
        var context = ContextFor(Authenticated(), new AccessRequirement("anything", "whatever"));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    /// <summary>
    /// A caller holding <c>user:read</c> satisfies that requirement.
    /// </summary>
    [Test]
    public async Task Handle_CallerHoldsAccess_Succeeds()
    {
        // Arrange
        ResolvesTo(CallerWith("user:read"));
        var context = ContextFor(Authenticated(), new AccessRequirement("user", "read"));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    /// <summary>
    /// A caller holding only <c>user:read</c> does not satisfy <c>user:delete</c>.
    /// </summary>
    [Test]
    public async Task Handle_CallerLacksAccess_DoesNotSucceed()
    {
        // Arrange
        ResolvesTo(CallerWith("user:read"));
        var context = ContextFor(Authenticated(), new AccessRequirement("user", "delete"));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    /// <summary>
    /// A wildcard permission satisfies any permission on that resource.
    /// </summary>
    [Test]
    public async Task Handle_WildcardPermission_Succeeds()
    {
        // Arrange
        ResolvesTo(CallerWith("user:*"));
        var context = ContextFor(Authenticated(), new AccessRequirement("user", "delete"));

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    /// <summary>
    /// The caller requirement is satisfied by any resolved caller, even one with no access.
    /// </summary>
    [Test]
    public async Task Handle_CallerRequirement_SucceedsForAnyResolvedCaller()
    {
        // Arrange
        ResolvesTo(CallerWith());
        var context = ContextFor(Authenticated(), new CallerRequirement());

        // Act
        await _handler.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
    }

    /// <summary>
    /// Several requirements evaluated for one request resolve the caller once.
    /// </summary>
    [Test]
    public async Task Handle_TwoRequirements_ResolvesCallerOnce()
    {
        // Arrange
        ResolvesTo(CallerWith("user:read", "bin:read"));
        var first = ContextFor(Authenticated(), new AccessRequirement("user", "read"));
        var second = ContextFor(Authenticated(), new AccessRequirement("bin", "read"), new CallerRequirement());

        // Act
        await _handler.HandleAsync(first);
        await _handler.HandleAsync(second);

        // Assert
        first.HasSucceeded.Should().BeTrue();
        second.HasSucceeded.Should().BeTrue();
        await _resolver.Received(1).Resolve("idp-1", Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// After authorization the resolved caller is available from the request.
    /// </summary>
    [Test]
    public async Task GetCaller_AfterAuthorization_ReturnsResolvedCaller()
    {
        // Arrange
        var caller = CallerWith("user:read");
        ResolvesTo(caller);
        await _handler.HandleAsync(ContextFor(Authenticated(), new CallerRequirement()));

        // Act
        var result = _httpContext.GetCaller();

        // Assert
        result.Should().BeSameAs(caller);
    }

    /// <summary>
    /// Without authorization having resolved a caller, asking for it fails with a clear message.
    /// </summary>
    [Test]
    public void GetCaller_BeforeAuthorization_Throws()
    {
        // Act
        var act = () => _httpContext.GetCaller();

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*RequireCaller*");
    }
}
