using System.Diagnostics.CodeAnalysis;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Follows;

namespace Inkarr.Api.Background;

internal sealed partial class FollowPollingWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<FollowPollingWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunTickAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful host shutdown.
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Background polling boundary isolates unexpected tick failures so the hosted service continues running.")]
    private async Task RunTickAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<IHandler<CheckFollows.Request, CheckFollows.Response>>();
            var result = await handler.HandleAsync(new CheckFollows.Request(), stoppingToken);
            if (!result.IsError && result.Value.NewBooksRequested > 0)
            {
                LogNewFollowBooks(logger, result.Value.NewBooksRequested);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogFollowPollError(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Follow check auto-requested {Count} new eBook(s)")]
    private static partial void LogNewFollowBooks(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Follow polling tick failed")]
    private static partial void LogFollowPollError(ILogger logger, Exception exception);
}
