using System.Diagnostics.CodeAnalysis;
using Inkarr.Features.Abstractions;
using Inkarr.Features.Requests;

namespace Inkarr.Api.Background;

internal sealed partial class RequestPollingWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<RequestPollingWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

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
            var handler = scope.ServiceProvider.GetRequiredService<IHandler<PollActiveRequests.Request, PollActiveRequests.Response>>();
            var result = await handler.HandleAsync(new PollActiveRequests.Request(), stoppingToken);
            if (!result.IsError && result.Value.CompletedCount > 0)
            {
                LogCompleted(logger, result.Value.CompletedCount);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogPollError(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Request poll marked {Count} book(s) available")]
    private static partial void LogCompleted(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Active request polling tick failed")]
    private static partial void LogPollError(ILogger logger, Exception exception);
}
