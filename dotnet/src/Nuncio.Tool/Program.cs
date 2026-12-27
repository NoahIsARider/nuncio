using System.Reflection;
using Nuncio.Report;
using ReportModel = Nuncio.Report.Report;

namespace Nuncio.Tool;

internal static class Program
{
    private const int ExitClean = 0;
    private const int ExitFindings = 1;
    private const int ExitLost = 2;
    private const int ExitUnknownSchema = 3;
    private const int ExitOperational = 4;

    public static int Main(string[] args) => Run(args, Console.In, Console.Out, Console.Error);

    internal static int Run(
        string[] args,
        TextReader stdin,
        TextWriter stdout,
        TextWriter stderr,
        INuncioInvoker? invoker = null)
    {
        var options = CommandLine.Parse(args);
        if (options.Error is not null)
        {
            stderr.WriteLine("nuncio-report: " + options.Error);
            stderr.WriteLine();
            CommandLine.WriteUsage(stderr);
            return ExitOperational;
        }

        if (options.Help)
        {
            CommandLine.WriteUsage(stdout);
            return ExitClean;
        }

        if (options.Version)
        {
            stdout.WriteLine("nuncio-report " + ToolVersion());
            return ExitClean;
        }

        string json;
        try
        {
            json = LoadJson(options, stdin, stderr, invoker);
        }
        catch (NuncioInvokerException exception)
        {
            stderr.WriteLine("nuncio-report: " + exception.Message);
            return ExitOperational;
        }
        catch (IOException exception)
        {
            stderr.WriteLine("nuncio-report: " + exception.Message);
            return ExitOperational;
        }
        catch (UnauthorizedAccessException exception)
        {
            stderr.WriteLine("nuncio-report: " + exception.Message);
            return ExitOperational;
        }

        ReportModel report;
        try
        {
            report = ReportModel.Parse(json);
        }
        catch (UnsupportedReportVersionException exception)
        {
            stderr.WriteLine("nuncio-report: " + exception.Message);
            return ExitUnknownSchema;
        }
        catch (ReportSchemaException exception)
        {
            stderr.WriteLine("nuncio-report: " + exception.Message);
            return ExitOperational;
        }

        var violations = report.ValidateSafety();
        foreach (var violation in violations)
        {
            stderr.WriteLine("nuncio-report: unsafe: " + violation);
        }

        stdout.Write(options.Markdown ? MarkdownRenderer.Render(report) : TableRenderer.Render(report));

        if (report.HasLost)
        {
            return ExitLost;
        }

        var exit = violations.Count > 0 ? ExitFindings : ExitClean;
        switch (options.FailOn)
        {
            case FailOn.Findings when report.HasFindings:
            case FailOn.Divergence when report.HasDivergence:
                exit = ExitFindings;
                break;
        }

        return exit;
    }

    private static string LoadJson(
        Options options,
        TextReader stdin,
        TextWriter stderr,
        INuncioInvoker? invoker)
    {
        if (options.Repo is not null)
        {
            var runner = invoker ?? new ProcessNuncioInvoker();
            var invocation = runner.Invoke(options.Repo);
            if (!string.IsNullOrWhiteSpace(invocation.StandardError))
            {
                stderr.Write(invocation.StandardError);
                if (!invocation.StandardError.EndsWith('\n'))
                {
                    stderr.WriteLine();
                }
            }

            if (string.IsNullOrWhiteSpace(invocation.Json))
            {
                throw new NuncioInvokerException(
                    $"`nuncio report --json --repo {options.Repo}` produced no JSON (exit {invocation.ExitCode}).");
            }

            return invocation.Json;
        }

        if (options.Input == "-")
        {
            return stdin.ReadToEnd();
        }

        return File.ReadAllText(options.Input!);
    }

    private static string ToolVersion()
    {
        var assembly = typeof(Program).Assembly;
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3)
            ?? "0.0.0";
    }
}
