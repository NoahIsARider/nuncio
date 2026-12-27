using ReportModel = Nuncio.Report.Report;

namespace Nuncio.Report.Tests;

public sealed class SafetyInvariantTests
{
    private const string ForcePush =
        """{"kind":"force-push","platform":"github","ref":"refs/heads/main","from_sha":"a","to_sha":"b"}""";

    private const string SnapshotBefore =
        """{"kind":"snapshot","platform":"github","ref":"refs/heads/main","from_sha":"a","snapshot_ref":"refs/nuncio/snapshot/main/1"}""";

    [Fact]
    public void IncompleteLostWithoutMissing_IsAViolation()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            "",
            lostCommits: "null",
            lostComplete: "false"));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.LostIncompleteWithoutMissing, violation.Code);

        var exception = Assert.Throws<ReportSafetyException>(() => report.AssertSafe());
        var raised = Assert.Single(exception.Violations);
        Assert.Equal(SafetyViolation.LostIncompleteWithoutMissing, raised.Code);
        Assert.Contains("lost.complete", exception.Message);
    }

    [Fact]
    public void IncompleteLostWithMissing_IsSafe()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            "",
            lostCommits: "null",
            lostComplete: "false",
            lostMissing: "\"deadbeef\""));

        Assert.Empty(report.ValidateSafety());
    }

    [Fact]
    public void ForcePushWithoutSnapshot_IsAViolation()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            $$"""{"ref":"refs/heads/main","class":"history-rewrite","peers":[],"actions":[{{ForcePush}}]}"""));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.DestructiveWithoutSnapshot, violation.Code);
        Assert.Equal("refs/heads/main", violation.Ref);
        Assert.Equal("github", violation.Platform);
        Assert.Contains("force-push", violation.Message);
    }

    [Fact]
    public void DeleteRefWithoutSnapshot_IsAViolation()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            """
            {"ref":"refs/heads/gone","class":"deleted","peers":[],"actions":[{"kind":"delete-ref","platform":"github","ref":"refs/heads/gone","from_sha":"a"}]}
            """));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.DestructiveWithoutSnapshot, violation.Code);
        Assert.Contains("delete-ref", violation.Message);
    }

    [Fact]
    public void ForcePushAfterMatchingSnapshot_IsSafe()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            $$"""{"ref":"refs/heads/main","class":"history-rewrite","peers":[],"actions":[{{SnapshotBefore}},{{ForcePush}}]}"""));

        Assert.Empty(report.ValidateSafety());
    }

    [Fact]
    public void SnapshotForAnotherSourceCommit_DoesNotCover()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            """
            {"ref":"refs/heads/main","class":"history-rewrite","peers":[],"actions":[
              {"kind":"snapshot","platform":"github","ref":"refs/heads/main","from_sha":"c","snapshot_ref":"refs/nuncio/snapshot/main/1"},
              {"kind":"force-push","platform":"github","ref":"refs/heads/main","from_sha":"a","to_sha":"b"}
            ]}
            """));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.DestructiveWithoutSnapshot, violation.Code);
    }

    [Fact]
    public void SnapshotAfterForcePush_DoesNotCover()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            $$"""{"ref":"refs/heads/main","class":"history-rewrite","peers":[],"actions":[{{ForcePush}},{{SnapshotBefore}}]}"""));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.DestructiveWithoutSnapshot, violation.Code);
    }

    [Fact]
    public void SnapshotOnAnotherPlatform_DoesNotCover()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            """
            {"ref":"refs/heads/main","class":"history-rewrite","peers":[],"actions":[
              {"kind":"snapshot","platform":"codeberg","ref":"refs/heads/main","from_sha":"a","snapshot_ref":"refs/nuncio/snapshot/main/1"},
              {"kind":"force-push","platform":"github","ref":"refs/heads/main","from_sha":"a","to_sha":"b"}
            ]}
            """));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.DestructiveWithoutSnapshot, violation.Code);
    }

    [Fact]
    public void FlatActionOrder_IsAlsoChecked()
    {
        var covered = ReportModel.Parse(JsonFixtures.Minimal(
            "",
            actions: $$"""{{SnapshotBefore}},{{ForcePush}}"""));
        Assert.Empty(covered.ValidateSafety());

        var uncovered = ReportModel.Parse(JsonFixtures.Minimal(
            "",
            actions: $$"""{{ForcePush}},{{SnapshotBefore}}"""));
        var violation = Assert.Single(uncovered.ValidateSafety());
        Assert.Equal(SafetyViolation.DestructiveWithoutSnapshot, violation.Code);
    }

    [Fact]
    public void RefActions_AreCheckedEvenWhenFlatActionsExist()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            $$"""{"ref":"refs/heads/main","class":"history-rewrite","peers":[],"actions":[{{ForcePush}}]}""",
            actions: """{"kind":"merge-attempt","platform":"github","ref":"refs/heads/main","merge_ref":"refs/nuncio/merge/main/1"}"""));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.DestructiveWithoutSnapshot, violation.Code);
    }

    [Fact]
    public void DuplicateDestructiveActions_AreReportedOnce()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            $$"""{"ref":"refs/heads/main","class":"history-rewrite","peers":[],"actions":[{{ForcePush}}]}""",
            actions: ForcePush));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.DestructiveWithoutSnapshot, violation.Code);
    }

    [Fact]
    public void DivergenceWithoutSnapshot_IsAViolation()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            """{"ref":"refs/heads/feat","class":"divergence","base":"b","peers":[],"actions":[]}"""));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.DivergenceWithoutSnapshot, violation.Code);
        Assert.Equal("refs/heads/feat", violation.Ref);
    }

    [Fact]
    public void DivergenceWithSnapshotAction_IsSafe()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            """
            {"ref":"refs/heads/feat","class":"divergence","base":"b","peers":[],"actions":[
              {"kind":"snapshot","platform":"github","ref":"refs/heads/feat","from_sha":"a","snapshot_ref":"refs/nuncio/snapshot/feat/1"}
            ]}
            """));

        Assert.Empty(report.ValidateSafety());
    }

    [Fact]
    public void DivergenceWithSnapshotRecord_IsSafe()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            """{"ref":"refs/heads/feat","class":"divergence","base":"b","peers":[],"actions":[]}""",
            snapshots: """
                {"platform":"github","ref":"refs/heads/feat","sha":"a","tag":"refs/nuncio/snapshot/feat/1","created_at":1}
                """));

        Assert.Empty(report.ValidateSafety());
    }

    [Fact]
    public void SnapshotForAnotherRef_DoesNotCoverDivergence()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            """
            {"ref":"refs/heads/feat","class":"divergence","base":"b","peers":[],"actions":[
              {"kind":"snapshot","platform":"github","ref":"refs/heads/other","from_sha":"a","snapshot_ref":"refs/nuncio/snapshot/other/1"}
            ]}
            """));

        var violation = Assert.Single(report.ValidateSafety());
        Assert.Equal(SafetyViolation.DivergenceWithoutSnapshot, violation.Code);
    }

    [Fact]
    public void AllViolations_AreCollected()
    {
        var report = ReportModel.Parse(JsonFixtures.Minimal(
            """
            {"ref":"refs/heads/feat","class":"divergence","base":"b","peers":[],"actions":[]},
            {"ref":"refs/heads/main","class":"history-rewrite","peers":[],"actions":[
              {"kind":"force-push","platform":"github","ref":"refs/heads/main","from_sha":"a","to_sha":"b"}
            ]}
            """,
            lostCommits: "null",
            lostComplete: "false"));

        var codes = report.ValidateSafety().Select(v => v.Code).ToArray();

        Assert.Equal(
            new[]
            {
                SafetyViolation.LostIncompleteWithoutMissing,
                SafetyViolation.DestructiveWithoutSnapshot,
                SafetyViolation.DivergenceWithoutSnapshot,
            },
            codes);
    }

    [Fact]
    public void Violation_ToStringIncludesLocation()
    {
        var violation = new SafetyViolation(
            SafetyViolation.DestructiveWithoutSnapshot,
            "refs/heads/main",
            "github",
            "missing snapshot");

        Assert.Equal(
            "destructive-without-snapshot github refs/heads/main: missing snapshot",
            violation.ToString());
    }
}
