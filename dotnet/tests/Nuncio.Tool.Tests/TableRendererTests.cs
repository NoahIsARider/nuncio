using ReportModel = Nuncio.Report.Report;

namespace Nuncio.Tool.Tests;

public sealed class TableRendererTests
{
    [Fact]
    public void Table_MatchesGoGoldenByteForByte()
    {
        var actual = TableRenderer.Render(TestData.Sample());

        Assert.Equal(TestData.SampleText(), actual);
    }

    [Fact]
    public void Table_DryRunOnlyChangesTheHeading()
    {
        var json = TestData.SampleJson()
            .Replace("\"dry_run\": false", "\"dry_run\": true", StringComparison.Ordinal);
        var expected = TestData.SampleText()
            .Replace("alice/example\n", "alice/example (dry run)\n", StringComparison.Ordinal);

        var actual = TableRenderer.Render(ReportModel.Parse(json));

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Table_UnknownLostIsNeverZero()
    {
        var report = ReportModel.Parse(TestData.LostUnknownJson());

        var output = TableRenderer.Render(report);

        Assert.Contains("unknown (2 objects unavailable: deadbeef, cafebabe)", output);
        Assert.DoesNotContain("lost commits        0", output);
    }

    [Fact]
    public void Table_EmptyReportSaysNone()
    {
        var report = ReportModel.Parse(
            """{"version":1,"repo":"alice/empty","generated_at":"2025-09-27T19:06:40Z","dry_run":false,"platforms":[],"refs":[],"actions":[],"outcomes":[],"lost_commits":0,"lost_complete":true,"snapshots":[],"merge_attempts":null,"findings":0}""");

        var output = TableRenderer.Render(report);

        Assert.Contains("(none)", output);
        Assert.Contains("lost commits        0", output);
    }

    [Fact]
    public void Table_RendersEveryRemainingClassAndMergeRefs()
    {
        var json = """
            {
              "version":1,"repo":"alice/all","generated_at":"2025-09-27T19:06:40Z","dry_run":true,
              "platforms":[{"name":"github","coordinates":"alice/all"},{"name":"codeberg","coordinates":"alice/all"}],
              "refs":[
                {"ref":"refs/heads/ff","class":"fast-forward","peers":[{"platform":"github","present":true,"sha":"1111111"},{"platform":"codeberg","present":true,"sha":"2222222"}],"actions":[{"kind":"push","platform":"codeberg","ref":"refs/heads/ff","to_sha":"1111111"}]},
                {"ref":"refs/heads/new","class":"created","peers":[{"platform":"github","present":true,"sha":"3333333"},{"platform":"codeberg","present":false}],"actions":[{"kind":"push","platform":"codeberg","ref":"refs/heads/new","to_sha":"3333333"}]},
                {"ref":"refs/heads/gone","class":"deleted","peers":[{"platform":"github","present":true,"sha":"4444444"}],"actions":[{"kind":"snapshot","platform":"github","ref":"refs/heads/gone","from_sha":"4444444","snapshot_ref":"refs/nuncio/snapshot/gone/1"},{"kind":"delete-ref","platform":"github","ref":"refs/heads/gone","from_sha":"4444444"}],"notices":[{"kind":"deleted","text":"deleted on codeberg; last seen 5555555"}]},
                {"ref":"refs/heads/rw","class":"history-rewrite","peers":[{"platform":"github","present":true,"sha":"6666666"},{"platform":"codeberg","present":true,"sha":"7777777"}],"actions":[{"kind":"snapshot","platform":"github","ref":"refs/heads/rw","from_sha":"6666666","snapshot_ref":"refs/nuncio/snapshot/rw/1"},{"kind":"force-push","platform":"github","ref":"refs/heads/rw","from_sha":"6666666","to_sha":"7777777"}]},
                {"ref":"refs/tags/v1","class":"tag-moved","peers":[{"platform":"github","present":true,"sha":"8888888"}],"notices":[{"kind":"tag","text":"tag object moved; snapshot policy applies"}]},
                {"ref":"refs/heads/blocked","class":"capability-blocked","peers":[{"platform":"github","present":true,"sha":"9999999"}],"notices":[{"platform":"codeberg","kind":"capability","text":"platform cannot accept pushes"}],"blocked":"capability:push"},
                {"ref":"refs/heads/down","class":"unreachable","peers":[{"platform":"github","present":false,"unknown":true}],"notices":[{"platform":"github","kind":"unreachable","text":"timeout"}]},
                {"ref":"refs/heads/merge","class":"divergence","base":"b","peers":[{"platform":"github","present":true,"sha":"aaaaaaa"},{"platform":"codeberg","present":true,"sha":"bbbbbbb"}],"actions":[{"kind":"snapshot","platform":"github","ref":"refs/heads/merge","from_sha":"aaaaaaa","snapshot_ref":"refs/nuncio/snapshot/merge/1"},{"kind":"merge-attempt","platform":"github","ref":"refs/heads/merge","merge_ref":"refs/nuncio/merge/merge/1"}],"notices":[{"kind":"park","text":"authority is intent, not a licence"}]}
              ],
              "actions":[{"kind":"merge-attempt","platform":"github","ref":"refs/heads/merge","merge_ref":"refs/nuncio/merge/merge/1"}],
              "outcomes":[],"lost_commits":0,"lost_complete":true,"snapshots":[],"merge_attempts":["refs/nuncio/merge/merge/1"],"findings":7
            }
            """;

        var output = TableRenderer.Render(ReportModel.Parse(json));

        Assert.Contains("alice/all (dry run)", output);
        Assert.Contains("fb codeberg", output);
        Assert.Contains("created on codeberg", output);
        Assert.Contains("deleted on codeberg; last seen 5555555; propagated", output);
        Assert.Contains("force from authority", output);
        Assert.Contains("refs/tags/v1", output);
        Assert.Contains("github 8888888", output);
        Assert.Contains("codeberg: platform cannot accept pushes", output);
        Assert.Contains("github: timeout", output);
        Assert.Contains("merge refs; parked", output);
        Assert.Contains("refs/nuncio/merge/merge/1 (github)", output);
    }
}
