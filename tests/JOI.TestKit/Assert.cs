using System.Globalization;

namespace JOI.TestKit;

/// <summary>Minimal assertion helpers with useful failure messages.</summary>
public static class Assert
{
    public static void True(bool condition, string message = "Expected true")
    {
        if (!condition) throw new AssertionException(message);
    }

    public static void False(bool condition, string message = "Expected false")
    {
        if (condition) throw new AssertionException(message);
    }

    public static void Equal<T>(T expected, T actual, string? context = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new AssertionException(
                $"{context ?? "Values differ"}: expected <{Render(expected)}> but was <{Render(actual)}>");
        }
    }

    public static void NotNull(object? value, string message = "Expected non-null")
    {
        if (value is null) throw new AssertionException(message);
    }

    public static void Contains(string expectedSubstring, string? actual, string? context = null)
    {
        if (actual is null || !actual.Contains(expectedSubstring, StringComparison.Ordinal))
        {
            throw new AssertionException(
                $"{context ?? "Substring"}: expected to contain <{expectedSubstring}> in <{actual ?? "null"}>");
        }
    }

    public static void InRange(double value, double min, double max, string? context = null)
    {
        if (value < min || value > max)
        {
            throw new AssertionException(
                $"{context ?? "Range"}: {value.ToString(CultureInfo.InvariantCulture)} not in [{min}, {max}]");
        }
    }

    public static TException Throws<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new AssertionException($"Expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}");
        }
        throw new AssertionException($"Expected {typeof(TException).Name} but nothing was thrown");
    }

    public static async Task<TException> ThrowsAsync<TException>(Func<Task> action) where TException : Exception
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new AssertionException($"Expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}");
        }
        throw new AssertionException($"Expected {typeof(TException).Name} but nothing was thrown");
    }

    private static string Render<T>(T value) => value switch
    {
        null => "null",
        string s => s,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture) ?? "",
        _ => value.ToString() ?? ""
    };
}

public sealed class AssertionException : Exception
{
    public AssertionException(string message) : base(message)
    {
    }
}
