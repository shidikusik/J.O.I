namespace JOI.AI.Internal;

/// <summary>Exponential backoff with jitter for transient API failures.</summary>
public static class Backoff
{
    public static TimeSpan Delay(int attempt, TimeSpan? retryAfter = null, Random? random = null)
    {
        if (retryAfter is { } ra && ra > TimeSpan.Zero && ra < TimeSpan.FromSeconds(60))
        {
            return ra;
        }
        var rnd = random ?? Random.Shared;
        var baseMs = Math.Min(1000 * Math.Pow(2, attempt), 15000);
        var jitter = rnd.NextDouble() * 0.3 * baseMs;
        return TimeSpan.FromMilliseconds(baseMs + jitter);
    }
}
