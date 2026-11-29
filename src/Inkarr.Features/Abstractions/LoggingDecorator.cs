using System.Diagnostics;
using ErrorOr;
using Microsoft.Extensions.Logging;

namespace Inkarr.Features.Abstractions;

internal sealed partial class LoggingDecorator<TRequest, TResponse>(
    IHandler<TRequest, TResponse> inner,
    ILogger<LoggingDecorator<TRequest, TResponse>> logger) : IHandler<TRequest, TResponse>
{
    private static readonly string RequestName = typeof(TRequest).DeclaringType?.Name ?? typeof(TRequest).Name;

    public async Task<ErrorOr<TResponse>> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            var result = await inner.HandleAsync(request, cancellationToken);
            var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

            if (result.IsError)
            {
                LogUseCaseFailed(logger, RequestName, result.FirstError.Code, elapsedMs);
            }
            else
            {
                LogUseCaseCompleted(logger, RequestName, elapsedMs);
            }

            return result;
        }
        catch (Exception ex)
        {
            var elapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            LogUseCaseException(logger, ex, RequestName, elapsedMs);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Use case {UseCase} completed in {ElapsedMs:0.0} ms")]
    private static partial void LogUseCaseCompleted(ILogger logger, string useCase, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Use case {UseCase} returned error {ErrorCode} in {ElapsedMs:0.0} ms")]
    private static partial void LogUseCaseFailed(ILogger logger, string useCase, string errorCode, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Use case {UseCase} threw after {ElapsedMs:0.0} ms")]
    private static partial void LogUseCaseException(ILogger logger, Exception exception, string useCase, double elapsedMs);
}
