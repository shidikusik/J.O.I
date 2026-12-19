using JOI.Infrastructure.Logging;
using JOI.TestKit;
using Microsoft.Extensions.Logging;

namespace JOI.UnitTests;

public sealed class FileLoggerTests
{
    [Test]
    public void Writes_lines_and_rotates()
    {
        var path = Path.Combine(Path.GetTempPath(), $"joi-log-{Guid.NewGuid():N}.log");
        try
        {
            using (var provider = new FileLoggerProvider(path, maxBytes: 400))
            {
                var logger = provider.CreateLogger("Tests");
                for (var i = 0; i < 50; i++)
                {
                    logger.LogInformation("line {Index} — some padding text to force rotation quickly", i);
                }
            }
            Assert.True(File.Exists(path), "log file exists");
            var text = File.ReadAllText(path);
            Assert.Contains("line 49", text);
            Assert.Contains("[Information]", text);
            Assert.Contains("Tests:", text);
        }
        finally
        {
            try { File.Delete(path); } catch { }
            try { File.Delete(path + ".1"); } catch { }
        }
    }
}
