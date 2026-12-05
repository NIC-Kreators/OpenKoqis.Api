using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.HttpApi.RootSetup;

namespace OpenKoqis.Humans.HttpApi.UnitTests;

public class RootSetupHostedServiceTests
{
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly CapturingLogger _logger = new();
    private readonly RootSetupToken _token = new();

    private RootSetupHostedService CreateService(string? configuredToken)
    {
        var scopeFactory = new ServiceCollection()
            .AddSingleton(_users)
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        return new RootSetupHostedService(
            Options.Create(new RootSetupOptions { Token = configuredToken }),
            _token,
            scopeFactory,
            _logger);
    }

    [Test]
    public async Task StartAsync_ConfiguredToken_IsUsedAndNotGenerated()
    {
        await CreateService("configured-token").StartAsync(CancellationToken.None);

        _token.Value.Should().Be("configured-token");
        await _users.DidNotReceiveWithAnyArgs().IsRootAlreadyExists(default);
    }

    [Test]
    public async Task StartAsync_ConfiguredToken_IsNeverLogged()
    {
        await CreateService("configured-token").StartAsync(CancellationToken.None);

        _logger.Entries.Should().NotBeEmpty();
        _logger.Entries.Should().OnlyContain(e => !e.Message.Contains("configured-token"));
        _logger.Entries.Should().NotContain(e => e.Level >= LogLevel.Warning);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task StartAsync_NoConfiguredToken_GeneratesBase64UrlToken(string? configured)
    {
        _users.IsRootAlreadyExists(Arg.Any<CancellationToken>()).Returns(true);

        await CreateService(configured).StartAsync(CancellationToken.None);

        _token.Value.Should().HaveLength(43).And.MatchRegex("^[A-Za-z0-9_-]{43}$");
    }

    [Test]
    public async Task StartAsync_NoRootExists_LogsWarningWithGeneratedToken()
    {
        _users.IsRootAlreadyExists(Arg.Any<CancellationToken>()).Returns(false);

        await CreateService(null).StartAsync(CancellationToken.None);

        var warning = _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Warning).Subject;
        warning.Message.Should().Contain(_token.Value!).And.Contain("POST /api/v1/auth/root");
    }

    [Test]
    public async Task StartAsync_RootExists_LogsNothing()
    {
        _users.IsRootAlreadyExists(Arg.Any<CancellationToken>()).Returns(true);

        await CreateService(null).StartAsync(CancellationToken.None);

        _logger.Entries.Should().BeEmpty();
    }

    [Test]
    public async Task StartAsync_RootCheckFails_LogsWarningWithExceptionAndToken()
    {
        var failure = new InvalidOperationException("database unavailable");
        _users.IsRootAlreadyExists(Arg.Any<CancellationToken>()).ThrowsAsync(failure);

        await CreateService(null).StartAsync(CancellationToken.None);

        var warning = _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Warning).Subject;
        warning.Exception.Should().BeSameAs(failure);
        warning.Message.Should().Contain(_token.Value!);
    }

    private sealed class CapturingLogger : ILogger<RootSetupHostedService>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception), exception));
    }
}
