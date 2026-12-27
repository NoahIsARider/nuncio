using System.ComponentModel;
using System.Diagnostics;

namespace Nuncio.Tool;

/// <summary>The JSON, stderr and exit code from one <c>nuncio report --json</c> invocation.</summary>
internal sealed record NuncioInvocation(string Json, string StandardError, int ExitCode);

/// <summary>Runs <c>nuncio report --json</c> for <c>--repo</c>.</summary>
internal interface INuncioInvoker
{
    NuncioInvocation Invoke(string repo);
}

/// <summary>Raised when the nuncio binary cannot be started or produced nothing usable.</summary>
internal sealed class NuncioInvokerException : Exception
{
    public NuncioInvokerException(string message)
        : base(message)
    {
    }

    public NuncioInvokerException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Starts the nuncio binary named by <c>NUNCIO_BIN</c>, or <c>nuncio</c> on PATH, and asks it
/// for one repository's JSON report.
/// </summary>
internal sealed class ProcessNuncioInvoker : INuncioInvoker
{
    private readonly string _executable;

    public ProcessNuncioInvoker(string? executable = null)
    {
        if (!string.IsNullOrWhiteSpace(executable))
        {
            _executable = executable;
            return;
        }

        var fromEnvironment = Environment.GetEnvironmentVariable("NUNCIO_BIN");
        _executable = string.IsNullOrWhiteSpace(fromEnvironment) ? "nuncio" : fromEnvironment;
    }

    public NuncioInvocation Invoke(string repo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repo);

        var startInfo = new ProcessStartInfo(_executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("report");
        startInfo.ArgumentList.Add("--json");
        startInfo.ArgumentList.Add("--repo");
        startInfo.ArgumentList.Add(repo);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            throw new NuncioInvokerException(
                $"cannot start `{_executable}`; install nuncio or set NUNCIO_BIN: {exception.Message}",
                exception);
        }

        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();

        return new NuncioInvocation(
            stdout.GetAwaiter().GetResult(),
            stderr.GetAwaiter().GetResult(),
            process.ExitCode);
    }
}
