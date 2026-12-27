namespace Nuncio.Tool;

internal static class CommandLine
{
    public static Options Parse(IReadOnlyList<string> args)
    {
        string? input = null;
        string? repo = null;
        var markdown = false;
        var failOn = FailOn.Findings;
        var help = false;
        var version = false;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            string? inlineValue = null;
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                var equals = arg.IndexOf('=');
                if (equals > 2)
                {
                    inlineValue = arg[(equals + 1)..];
                    arg = arg[..equals];
                }
            }

            switch (arg)
            {
                case "--md":
                    if (inlineValue is not null)
                    {
                        return Options.Failure("--md takes no value.");
                    }

                    markdown = true;
                    break;

                case "--fail-on":
                    if (!TryValue(args, ref i, inlineValue, "--fail-on", out var modeText, out var failOnError))
                    {
                        return Options.Failure(failOnError);
                    }

                    switch (modeText.ToLowerInvariant())
                    {
                        case "findings":
                            failOn = FailOn.Findings;
                            break;
                        case "divergence":
                            failOn = FailOn.Divergence;
                            break;
                        case "lost":
                            failOn = FailOn.Lost;
                            break;
                        default:
                            return Options.Failure($"--fail-on must be divergence, lost or findings, not \"{modeText}\".");
                    }

                    break;

                case "--repo":
                    if (!TryValue(args, ref i, inlineValue, "--repo", out var repoText, out var repoError))
                    {
                        return Options.Failure(repoError);
                    }

                    if (repo is not null)
                    {
                        return Options.Failure("--repo was given more than once.");
                    }

                    repo = repoText;
                    break;

                case "--help":
                case "-h":
                    if (inlineValue is not null)
                    {
                        return Options.Failure(arg + " takes no value.");
                    }

                    help = true;
                    break;

                case "--version":
                    if (inlineValue is not null)
                    {
                        return Options.Failure("--version takes no value.");
                    }

                    version = true;
                    break;

                case "--":
                    for (var rest = i + 1; rest < args.Count; rest++)
                    {
                        if (input is not null)
                        {
                            return Options.Failure("only one report file may be given.");
                        }

                        input = args[rest];
                    }

                    i = args.Count;
                    break;

                default:
                    if (arg.Length > 1 && arg[0] == '-')
                    {
                        return Options.Failure($"unknown option \"{arg}\".");
                    }

                    if (input is not null)
                    {
                        return Options.Failure("only one report file may be given.");
                    }

                    input = arg;
                    break;
            }
        }

        if (help || version)
        {
            return new Options { Help = help, Version = version };
        }

        if (repo is not null && input is not null)
        {
            return Options.Failure("give either a report file/stdin or --repo, not both.");
        }

        if (repo is null && input is null)
        {
            return Options.Failure("a report file, - for stdin, or --repo <owner/name> is required.");
        }

        if (string.IsNullOrWhiteSpace(repo) && repo is not null)
        {
            return Options.Failure("--repo needs a non-empty owner/name.");
        }

        if (string.IsNullOrWhiteSpace(input) && input is not null)
        {
            return Options.Failure("the report path is empty.");
        }

        return new Options
        {
            Input = input,
            Repo = repo,
            Markdown = markdown,
            FailOn = failOn,
        };
    }

    public static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("nuncio-report — typed reader and CI gate for `nuncio report --json`");
        writer.WriteLine();
        writer.WriteLine("usage:");
        writer.WriteLine("  nuncio-report <report.json|-> [--md] [--fail-on divergence|lost|findings]");
        writer.WriteLine("  nuncio-report --repo <owner/name> [--md] [--fail-on divergence|lost|findings]");
        writer.WriteLine();
        writer.WriteLine("options:");
        writer.WriteLine("  --md            render Markdown, ready for $GITHUB_STEP_SUMMARY");
        writer.WriteLine("  --fail-on ...   which condition fails the process; default: findings");
        writer.WriteLine("  --repo ...      run `nuncio report --json --repo ...` and read its output");
        writer.WriteLine("  -h, --help      show this help");
        writer.WriteLine("  --version       show the tool version");
        writer.WriteLine();
        writer.WriteLine("exit codes: 0 clean, 1 findings, 2 lost commits,");
        writer.WriteLine("            3 unsupported report schema version, 4 unreadable input or usage error");
    }

    private static bool TryValue(
        IReadOnlyList<string> args,
        ref int index,
        string? inlineValue,
        string flag,
        out string value,
        out string error)
    {
        if (inlineValue is not null)
        {
            if (inlineValue.Length == 0)
            {
                value = "";
                error = flag + " needs a value.";
                return false;
            }

            value = inlineValue;
            error = "";
            return true;
        }

        if (index + 1 >= args.Count)
        {
            value = "";
            error = flag + " needs a value.";
            return false;
        }

        value = args[index + 1];
        index++;
        error = "";
        return true;
    }
}

internal enum FailOn
{
    Findings,
    Divergence,
    Lost,
}

internal sealed class Options
{
    public string? Input { get; init; }

    public string? Repo { get; init; }

    public bool Markdown { get; init; }

    public FailOn FailOn { get; init; } = FailOn.Findings;

    public bool Help { get; init; }

    public bool Version { get; init; }

    public string? Error { get; init; }

    public static Options Failure(string message) => new() { Error = message };
}
