using Microsoft.Extensions.Options;
using NoName_Hotel.Application.Services.AuthServices;

namespace NoName_Hotel.api.Authentication;

public sealed class PasswordRecoveryWorker(IServiceScopeFactory scopes, IOptions<PasswordRecoveryOptions> options,
    ILogger<PasswordRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.WorkerEnabled) return;
        var cleanupAt = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
                await service.ProcessNextAsync(stoppingToken);
                if (DateTimeOffset.UtcNow >= cleanupAt)
                {
                    await service.CleanupAsync(stoppingToken);
                    cleanupAt = DateTimeOffset.UtcNow.AddMinutes(10);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("Recovery worker unavailable ({ErrorType})", ex.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
