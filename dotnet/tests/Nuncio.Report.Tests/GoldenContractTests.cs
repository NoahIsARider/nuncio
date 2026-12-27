using ReportModel = Nuncio.Report.Report;

namespace Nuncio.Report.Tests;

public sealed class GoldenContractTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static ReportModel LoadSample() => ReportModel.Load(Fixture("sample-report.json"));

    [Fact]
    public void SampleReport_ParsesHeaderPlatformsAndRefs()
    {
        var report = LoadSample();

        Assert.Equal(1, report.Version);
        Assert.Equal("alice/example", report.Repo);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1759000000), report.GeneratedAt);
        Assert.False(report.DryRun);

        Assert.Equal(new[] { "github", "codeberg", "tangled" }, report.Platforms.Select(p => p.Name));
        Assert.Equal("alice.tngl.sh/example", report.Platforms[2].Coordinates);

        Assert.Equal(3, report.Refs.Count);
        Assert.Equal("refs/heads/main", report.Refs[0].Ref);
        Assert.Equal(Class.Equal, report.Refs[0].Class);
        Assert.Equal(3, report.Refs[0].Peers.Count);
        Assert.All(report.Refs[0].Peers, peer =>
        {
            Assert.True(peer.Present);
            Assert.Equal("aaaaaaa1", peer.Sha);
        });
        Assert.Empty(report.Refs[0].Actions);
        Assert.Empty(report.Refs[0].Notices);
        Assert.Null(report.Refs[0].Base);
        Assert.Null(report.Refs[0].Blocked);

        var divergence = report.Refs[1];
        Assert.Equal("refs/heads/feat/http2", divergence.Ref);
        Assert.Equal(Class.Divergence, divergence.Class);
        Assert.Equal("bbbbbbb0", divergence.Base);
        Assert.Equal(new[] { "github", "codeberg", "tangled" }, divergence.Peers.Select(p => p.Platform));
        Assert.Equal(new[] { "9d3e0b1", "4f1a2c0", "4f1a2c0" }, divergence.Peers.Select(p => p.Sha));
        Assert.Equal(2, divergence.Actions.Count);
        Assert.All(divergence.Actions, action => Assert.Equal(ActionKind.Snapshot, action.Kind));
        Assert.Equal("refs/nuncio/snapshot/feat/http2/1759000000", divergence.Actions[0].SnapshotRef);
        var park = Assert.Single(divergence.Notices);
        Assert.Equal("park", park.Kind);
        Assert.Equal("authority is intent, not a licence", park.Text);

        var namespaced = report.Refs[2];
        Assert.Equal("refs/pull/12/head", namespaced.Ref);
        Assert.Equal(Class.Namespace, namespaced.Class);
        Assert.Equal("namespace:refs/pull/*", namespaced.Blocked);
        var notice = Assert.Single(namespaced.Notices);
        Assert.Equal("codeberg", notice.Platform);
        Assert.Equal("namespace", notice.Kind);
        Assert.Equal("reserved namespace refs/pull/*", notice.Text);
    }

    [Fact]
    public void SampleReport_ParsesLostSnapshotsAndFindings()
    {
        var report = LoadSample();

        Assert.Empty(report.Actions);
        Assert.Empty(report.Outcomes);
        Assert.Empty(report.MergeAttempts);

        Assert.Equal(2, report.Snapshots.Count);
        Assert.Equal("github", report.Snapshots[0].Platform);
        Assert.Equal("refs/heads/feat/http2", report.Snapshots[0].Ref);
        Assert.Equal("9d3e0b1", report.Snapshots[0].Sha);
        Assert.Equal("refs/nuncio/snapshot/feat/http2/1759000000", report.Snapshots[0].Tag);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1759000000), report.Snapshots[0].CreatedAtUtc);

        Assert.True(report.Lost.Complete);
        Assert.Equal(0, report.Lost.Count);
        Assert.Empty(report.Lost.Missing);
        Assert.True(report.Lost.IsZero);
        Assert.False(report.Lost.IsUnsafe);

        Assert.Equal(2, report.Findings);
        Assert.True(report.HasFindings);
        Assert.False(report.HasLost);
        Assert.True(report.HasDivergence);

        Assert.Empty(report.ValidateSafety());
        report.AssertSafe();
    }

    [Fact]
    public void AllTenClasses_Parse()
    {
        var names = new[]
        {
            "equal", "fast-forward", "history-rewrite", "divergence", "created",
            "deleted", "tag-moved", "namespace", "capability-blocked", "unreachable",
        };
        var refs = string.Join(",", names.Select(name =>
            $"{{\"ref\":\"refs/heads/{name}\",\"class\":\"{name}\",\"peers\":[]}}"));

        var report = ReportModel.Parse(JsonFixtures.Minimal(refs));

        Assert.Equal(
            new[]
            {
                Class.Equal,
                Class.FastForward,
                Class.HistoryRewrite,
                Class.Divergence,
                Class.Created,
                Class.Deleted,
                Class.TagMoved,
                Class.Namespace,
                Class.CapabilityBlocked,
                Class.Unreachable,
            },
            report.Refs.Select(r => r.Class));
    }

    [Fact]
    public void AllTenActionKinds_Parse()
    {
        var kinds = new[]
        {
            "create-repo", "snapshot", "push", "force-push", "unprotect",
            "reprotect", "merge-attempt", "delete-ref", "set-meta", "report",
        };
        var actions = string.Join(",", kinds.Select(kind =>
            $"{{\"kind\":\"{kind}\",\"platform\":\"github\",\"ref\":\"refs/heads/main\"}}"));

        var report = ReportModel.Parse(JsonFixtures.Minimal("", actions: actions));

        Assert.Equal(
            new[]
            {
                ActionKind.CreateRepo,
                ActionKind.Snapshot,
                ActionKind.Push,
                ActionKind.ForcePush,
                ActionKind.Unprotect,
                ActionKind.Reprotect,
                ActionKind.MergeAttempt,
                ActionKind.DeleteRef,
                ActionKind.SetMeta,
                ActionKind.Report,
            },
            report.Actions.Select(a => a.Kind));
    }

    [Fact]
    public void OutcomeAndLeaseFields_Parse()
    {
        var json = JsonFixtures.Minimal(
            "",
            actions: """
                {"kind":"force-push","platform":"github","ref":"refs/heads/main","from_sha":"a","to_sha":"b","lease_sha":"a","reason":"authority"}
                """,
            outcomes: """
                {"action":"force-push","platform":"github","ref":"refs/heads/main","status":"refused","error":"protected"}
                """);

        var report = ReportModel.Parse(json);

        var action = Assert.Single(report.Actions);
        Assert.Equal("a", action.LeaseSha);
        Assert.Equal("authority", action.Reason);
        var outcome = Assert.Single(report.Outcomes);
        Assert.Equal(ActionKind.ForcePush, outcome.Action);
        Assert.Equal("refused", outcome.Status);
        Assert.Equal("protected", outcome.Error);
    }

    [Fact]
    public void IncompleteLost_ParsesNullCountAndMissingObjects()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            "",
            lostCommits: "null",
            lostComplete: "false",
            lostMissing: "\"deadbeef\",\"cafebabe\""));

        Assert.Null(report.Lost.Count);
        Assert.False(report.Lost.Complete);
        Assert.Equal(new[] { "deadbeef", "cafebabe" }, report.Lost.Missing);
        Assert.False(report.Lost.IsZero);
        Assert.True(report.Lost.IsUnsafe);
        Assert.True(report.HasLost);
        Assert.Empty(report.ValidateSafety());
    }

    [Fact]
    public void Findings_IsComputedWhenAbsent()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            """
            {"ref":"refs/heads/main","class":"divergence","peers":[]},
            {"ref":"refs/heads/clean","class":"equal","peers":[]}
            """));

        Assert.Equal(1, report.Findings);
        Assert.True(report.HasFindings);
    }

    [Fact]
    public void Findings_IsTakenFromDocumentWhenPresent()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal("", findings: "7"));

        Assert.Equal(7, report.Findings);
    }

    [Fact]
    public void UnsupportedVersion_ThrowsTypedException()
    {
        var json = JsonFixtures.Minimal("").Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal);

        var exception = Assert.Throws<UnsupportedReportVersionException>(() => ReportModel.Parse(json));

        Assert.Equal(2, exception.Version);
        Assert.Contains("version 2", exception.Message);
    }

    [Theory]
    [InlineData("{}", "version")]
    [InlineData("[]", "array")]
    [InlineData("{", "valid JSON")]
    [InlineData("{\"version\":1}", "repo")]
    public void InvalidDocuments_ThrowSchemaException(string json, string expectedText)
    {
        var exception = Assert.Throws<ReportSchemaException>(() => ReportModel.Parse(json));

        Assert.Contains(expectedText, exception.Message);
    }

    [Fact]
    public void UnknownClass_ThrowsSchemaException()
    {
        var exception = Assert.Throws<ReportSchemaException>(() =>
            ReportModel.Parse(JsonFixtures.Minimal("""{"ref":"refs/heads/x","class":"future-class","peers":[]}""")));

        Assert.Contains("future-class", exception.Message);
    }

    [Fact]
    public void UnknownActionKind_ThrowsSchemaException()
    {
        var exception = Assert.Throws<ReportSchemaException>(() =>
            ReportModel.Parse(JsonFixtures.Minimal("", actions: """{"kind":"future-action","platform":"github"}""")));

        Assert.Contains("future-action", exception.Message);
    }

    [Fact]
    public void CompleteLostWithoutCount_ThrowsSchemaException()
    {
        var exception = Assert.Throws<ReportSchemaException>(() =>
            ReportModel.Parse(JsonFixtures.Minimal("", lostCommits: "null", lostComplete: "true")));

        Assert.Contains("lost_commits", exception.Message);
    }

    [Fact]
    public void UnknownMembers_AreIgnored()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal("", extra: ",\"future_field\":{\"x\":1}"));

        Assert.Equal("alice/example", report.Repo);
    }

    [Fact]
    public void GeneratedAtWithOffset_IsPreserved()
    {
        var json = JsonFixtures.Minimal("").Replace(
            "\"2025-09-27T19:06:40Z\"",
            "\"2025-09-28T03:06:40+08:00\"",
            StringComparison.Ordinal);

        var report = ReportModel.Parse(json);

        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1759000000), report.GeneratedAt);
        Assert.Equal(TimeSpan.FromHours(8), report.GeneratedAt.Offset);
    }
}
