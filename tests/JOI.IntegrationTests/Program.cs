using JOI.TestKit;

// Integration tests hit the real NVIDIA NIM API and are opt-in:
//   JOI_NIM_API_KEY=nvapi-... dotnet run --project tests/JOI.IntegrationTests
// Without the key the suite reports SKIP and exits 0.
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("JOI_NIM_API_KEY")))
{
    Console.WriteLine("SKIP: JOI_NIM_API_KEY not set — integration tests require a real NVIDIA NIM API key.");
    Console.WriteLine("Set it and re-run: JOI_NIM_API_KEY=nvapi-... dotnet run --project tests/JOI.IntegrationTests");
    return 0;
}

return await TestRunner.RunAsync(typeof(Program).Assembly);
