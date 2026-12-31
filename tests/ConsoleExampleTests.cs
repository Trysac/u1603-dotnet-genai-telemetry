using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Xunit;

namespace Trysac.DotnetGenaiTelemetry.Tests;

[Collection("telemetry")]
public sealed class ConsoleExampleTests
{
    [Fact]
    public async Task ConsoleExamplePrintsTrace()
    {
        var root = FindRepositoryRoot();
        var example = Path.Combine(root, "docs", "console-example.cs");
        Assert.True(File.Exists(example), "console example not found at " + example);
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add("run");
        startInfo.ArgumentList.Add(example);

        using var process = Process.Start(startInfo);
        Assert.NotNull(process);
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        var printed = await stdoutTask;
        var error = await stderrTask;
        Assert.True(
            process.ExitCode == 0,
            "console example exited with code " + process.ExitCode.ToString(CultureInfo.InvariantCulture) + ": " + error);
        Assert.Contains("Activity", printed, StringComparison.Ordinal);
        Assert.Contains("gen_ai.operation.name", printed, StringComparison.Ordinal);
        Assert.Contains("gpt-4", printed, StringComparison.Ordinal);
        Assert.Contains("Recorded metrics", printed, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot([CallerFilePath] string sourceFile = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(sourceFile) ?? Directory.GetCurrentDirectory());
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Library.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Library.sln not found from " + sourceFile);
    }
}
