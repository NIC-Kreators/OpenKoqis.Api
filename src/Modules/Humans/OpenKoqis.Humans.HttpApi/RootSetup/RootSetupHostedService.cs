using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application.Features.Users;

namespace OpenKoqis.Humans.HttpApi.RootSetup;

/// <summary>
/// Establishes the root setup token at startup: the configured token when there is one, otherwise a generated token
/// that is logged while no root administrator exists.
/// </summary>
internal sealed partial class RootSetupHostedService(
    IOptions<RootSetupOptions> options,
    RootSetupToken token,
    IServiceScopeFactory scopeFactory,
    ILogger<RootSetupHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var configured = options.Value.Token;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            token.Set(configured);
            LogConfiguredTokenInUse();
            return;
        }

        var generated = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        token.Set(generated);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            if (!await users.IsRootAlreadyExists(cancellationToken))
            {
                LogRootMissing(generated);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRootCheckFailed(exception, generated);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "The configured root setup token is in use.")]
    private partial void LogConfiguredTokenInUse();

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Root administrator does not exist. Use setup token {Token} with POST /api/v1/auth/root")]
    private partial void LogRootMissing(string token);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Could not check whether a root administrator exists. Setup token {Token} is valid for POST /api/v1/auth/root")]
    private partial void LogRootCheckFailed(Exception exception, string token);
}
