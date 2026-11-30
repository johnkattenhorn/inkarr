namespace Inkarr.Infrastructure.Security;

public interface IRateLimiter
{
    bool IsBlocked(string bucket, string key, int maxAttempts, TimeSpan window);
    void RecordAttempt(string bucket, string key, TimeSpan window);
    bool TryConsume(string bucket, string key, int maxAttempts, TimeSpan window);
    void Reset(string bucket, string key);
}
