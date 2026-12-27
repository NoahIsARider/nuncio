using ReportModel = Nuncio.Report.Report;

namespace Nuncio.Tool.Tests;

public sealed class MarkdownRendererTests
{
    [Fact]
    public void Markdown_HasATableAndTheProofLines()
    {
        var markdown = MarkdownRenderer.Render(TestData.Sample());

        Assert.Contains("## alice/example", markdown);
        Assert.Contains("| REF | CLASS | NOTICE |", markdown);
        Assert.Contains("| `refs/heads/main` | equal | - |", markdown);
        Assert.Contains("| `refs/heads/feat/http2` | divergence |", markdown);
        Assert.Contains("- **Lost commits:** 0", markdown);
        Assert.Contains("- **Findings:** 2", markdown);
        Assert.Contains("- **Snapshots written:** refs/nuncio/snapshot/feat/http2/1759000000 (codeberg, github)", markdown);
    }

    [Fact]
    public void Markdown_EscapesPipesInNoticeText()
    {
        var json = """
            {"version":1,"repo":"alice/example","generated_at":"2025-09-27T19:06:40Z","dry_run":false,"platforms":[],"refs":[{"ref":"refs/pull/7/head","class":"namespace","peers":[],"notices":[{"kind":"namespace","text":"left | right"}],"blocked":"namespace:refs/pull/*"}],"actions":[],"outcomes":[],"lost_commits":0,"lost_complete":true,"snapshots":[],"merge_attempts":null,"findings":1}
            """;

        var markdown = MarkdownRenderer.Render(ReportModel.Parse(json));

        Assert.Contains("left \\| right", markdown);
        Assert.DoesNotContain("left | right", markdown);
    }

    [Fact]
    public void Markdown_UnknownLostUsesUnknownText()
    {
        var markdown = MarkdownRenderer.Render(ReportModel.Parse(TestData.LostUnknownJson()));

        Assert.Contains("- **Lost commits:** unknown (2 objects unavailable: deadbeef, cafebabe)", markdown);
    }

    [Fact]
    public void Markdown_DryRunIsMarked()
    {
        var json = TestData.SampleJson()
            .Replace("\"dry_run\": false", "\"dry_run\": true", StringComparison.Ordinal);

        var markdown = MarkdownRenderer.Render(ReportModel.Parse(json));

        Assert.Contains("## alice/example (dry run)", markdown);
    }
}
