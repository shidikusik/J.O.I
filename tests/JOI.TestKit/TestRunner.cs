using System.Diagnostics;
using System.Reflection;

namespace JOI.TestKit;

/// <summary>
/// Reflection-based test runner (no external packages): discovers public
/// parameterless methods marked [Test] on classes whose name ends with "Tests".
/// </summary>
public static class TestRunner
{
    public static async Task<int> RunAsync(Assembly assembly, string? filter = null)
    {
        var testClasses = assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Name.EndsWith("Tests", StringComparison.Ordinal))
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ToList();

        var passed = 0;
        var failed = 0;
        var skipped = 0;
        var failures = new List<string>();
        var total = new Stopwatch();

        foreach (var type in testClasses)
        {
            var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                .Where(m => m.GetCustomAttribute<TestAttribute>() is not null)
                .OrderBy(m => m.Name, StringComparer.Ordinal)
                .ToList();
            if (methods.Count == 0) continue;

            Console.WriteLine();
            Console.WriteLine($"── {type.Name}");

            foreach (var method in methods)
            {
                var name = $"{type.Name}.{method.Name}";
                if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                {
                    skipped++;
                    continue;
                }

                var sw = Stopwatch.StartNew();
                try
                {
                    object? instance = method.IsStatic ? null : Activator.CreateInstance(type);
                    var result = method.Invoke(instance, null);
                    if (result is Task task) await task.ConfigureAwait(false);
                    (instance as IDisposable)?.Dispose();
                    sw.Stop();
                    passed++;
                    Console.WriteLine($"  PASS  {method.Name} ({sw.ElapsedMilliseconds} ms)");
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    failed++;
                    var root = ex is TargetInvocationException { InnerException: not null } tie
                        ? tie.InnerException!
                        : ex;
                    Console.WriteLine($"  FAIL  {method.Name} ({sw.ElapsedMilliseconds} ms)");
                    Console.WriteLine($"        {root.GetType().Name}: {root.Message}");
                    if (root is not AssertionException)
                    {
                        Console.WriteLine("        " + (root.StackTrace?.Split('\n').FirstOrDefault() ?? ""));
                    }
                    failures.Add($"{name}: {root.Message}");
                }
            }
        }

        total.Stop();
        Console.WriteLine();
        Console.WriteLine($"passed: {passed}, failed: {failed}, filtered out: {skipped}  ({total.ElapsedMilliseconds} ms)");
        if (failures.Count > 0)
        {
            Console.WriteLine("failures:");
            foreach (var f in failures) Console.WriteLine("  - " + f);
        }
        return failed == 0 ? 0 : 1;
    }
}
