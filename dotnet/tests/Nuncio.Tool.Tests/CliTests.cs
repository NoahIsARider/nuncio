namespace Nuncio.Tool.Tests;

public sealed class CliTests
{
    private const string UnsafeJson =
        """
        {"version":1,"repo":"alice/example","generated_at":"2025-09-27T19:06:40Z","dry_run":false,"platforms":[],"refs":[{"ref":"refs/heads/main","class":"equal","peers":[],"actions":[{"kind":"force-push","platform":"github","ref":"refs/heads/main","from_sha":"a","to_sha":"b"}]}],"actions":[],"outcomes":[],"lost_commits":0,"lost_complete":true,"snapshots":[],"merge_attempts":null,"findings":0}
        """;

    [Fact]
    public void CleanReportFromStdin_ExitsZero()
    {
        var result = Run(["-"], TestData.Clean);

        Assert.Equal(0, result.Exit);
        Assert.Contains("alice/example", result.Out);
        Assert.Contains("lost commits        0", result.Out);
        Assert.Equal("", result.Err);
    }

    [Fact]
    public void GoldenReport_DefaultsToExitOne()
    {
        var result = Run([TestData.FilePath("sample-report.json")]);

        Assert.Equal(1, result.Exit);
        Assert.Equal(TestData.SampleText(), result.Out);
        Assert.Equal("", result.Err);
    }

    [Fact]
    public void FailOnLost_IgnoresFindings()
    {
        var result = Run([TestData.FilePath("sample-report.json"), "--fail-on", "lost"]);

        Assert.Equal(0, result.Exit);
        Assert.Equal(TestData.SampleText(), result.Out);
    }

    [Fact]
    public void FailOnDivergence_UsesExitOne()
    {
        var result = Run([TestData.FilePath("sample-report.json"), "--fail-on=divergence"]);

        Assert.Equal(1, result.Exit);
    }

    [Fact]
    public void UnknownLost_ExitsTwoEvenWhenOnlyDivergenceIsGated()
    {
        var result = Run(["-", "--fail-on", "divergence"], TestData.LostUnknownJson());

        Assert.Equal(2, result.Exit);
        Assert.Contains("unknown (2 objects unavailable", result.Out);
        Assert.Equal("", result.Err);
    }

    [Fact]
    public void FailOnLost_ReportsTwo()
    {
        var result = Run(["-", "--fail-on", "lost"], TestData.LostUnknownJson());

        Assert.Equal(2, result.Exit);
    }

    [Fact]
    public void UnsafeReport_ExitsOneAndExplainsWhy()
    {
        var result = Run(["-"], UnsafeJson);

        Assert.Equal(1, result.Exit);
        Assert.Contains("unsafe:", result.Err);
        Assert.Contains("destructive-without-snapshot", result.Err);
        Assert.Contains("force-push", result.Err);
    }

    [Fact]
    public void UnsupportedVersion_ExitsThree()
    {
        var json = TestData.Clean.Replace("\"version\":1", "\"version\":9", StringComparison.Ordinal);

        var result = Run(["-"], json);

        Assert.Equal(3, result.Exit);
        Assert.Contains("unsupported nuncio report schema version 9", result.Err);
        Assert.Equal("", result.Out);
    }

    [Fact]
    public void MissingFile_ExitsFour()
    {
        var result = Run([TestData.FilePath("does-not-exist.json")]);

        Assert.Equal(4, result.Exit);
        Assert.Contains("nuncio-report:", result.Err);
    }

    [Fact]
    public void MalformedJson_ExitsFour()
    {
        var result = Run(["-"], "{");

        Assert.Equal(4, result.Exit);
        Assert.Contains("not valid JSON", result.Err);
    }

    [Fact]
    public void ReportArray_ExitsFourWithGuidance()
    {
        var result = Run(["-"], "[]");

        Assert.Equal(4, result.Exit);
        Assert.Contains("array", result.Err);
        Assert.Contains("--repo", result.Err);
    }

    [Fact]
    public void MarkdownFlag_EmitsMarkdown()
    {
        var result = Run(["-", "--md"], TestData.Clean);

        Assert.Equal(0, result.Exit);
        Assert.Contains("| REF | CLASS | NOTICE |", result.Out);
        Assert.DoesNotContain("  REF ", result.Out);
    }

    [Fact]
    public void Repo_UsesNuncioAndParsesItsJson()
    {
        var invoker = new FakeInvoker(new NuncioInvocation(TestData.Clean, "", 0));

        var result = Run(["--repo", "alice/example"], "", invoker);

        Assert.Equal(0, result.Exit);
        Assert.Equal("alice/example", invoker.Repo);
        Assert.Contains("alice/example", result.Out);
    }

    [Fact]
    public void Repo_ForwardsNuncioStderrButTrustsValidJson()
    {
        var invoker = new FakeInvoker(new NuncioInvocation(TestData.Clean, "nuncio: warning\n", 1));

        var result = Run(["--repo", "alice/example"], "", invoker);

        Assert.Equal(0, result.Exit);
        Assert.Equal("nuncio: warning\n", result.Err);
    }

    [Fact]
    public void Repo_WithoutJson_ExitsFour()
    {
        var invoker = new FakeInvoker(new NuncioInvocation("", "nuncio: boom\n", 2));

        var result = Run(["--repo", "alice/example"], "", invoker);

        Assert.Equal(4, result.Exit);
        Assert.Contains("produced no JSON", result.Err);
        Assert.Contains("nuncio: boom", result.Err);
    }

    [Fact]
    public void UsageErrors_ExitFour()
    {
        var cases = new[]
        {
            Array.Empty<string>(),
            new[] { "--unknown" },
            new[] { "--fail-on", "everything", "-" },
            new[] { "a.json", "b.json" },
            new[] { "--repo", "alice/example", "-" },
        };

        foreach (var args in cases)
        {
            var result = Run(args, TestData.Clean);

            Assert.Equal(4, result.Exit);
            Assert.Contains("nuncio-report:", result.Err);
            Assert.Contains("usage:", result.Err);
        }
    }

    [Fact]
    public void Help_ExitsZero()
    {
        var result = Run(["--help"]);

        Assert.Equal(0, result.Exit);
        Assert.Contains("usage:", result.Out);
        Assert.Contains("--fail-on", result.Out);
    }

    [Fact]
    public void Version_ExitsZero()
    {
        var result = Run(["--version"]);

        Assert.Equal(0, result.Exit);
        Assert.StartsWith("nuncio-report 0.1.0", result.Out);
    }

    private static Result Run(string[] args, string stdin = "", INuncioInvoker? invoker = null)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = Program.Run(args, new StringReader(stdin), stdout, stderr, invoker);
        return new Result(exit, stdout.ToString(), stderr.ToString());
    }

    private sealed record Result(int Exit, string Out, string Err);

    private sealed class FakeInvoker : INuncioInvoker
    {
        private readonly NuncioInvocation _invocation;

        public FakeInvoker(NuncioInvocation invocation) => _invocation = invocation;

        public string? Repo { get; private set; }

        public NuncioInvocation Invoke(string repo)
        {
            Repo = repo;
            return _invocation;
        }
    }
}
