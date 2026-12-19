namespace JOI.TestKit;

/// <summary>Marks a public parameterless (optionally async) method as a test.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class TestAttribute : Attribute
{
}
