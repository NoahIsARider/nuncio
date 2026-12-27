namespace Nuncio.Report;

/// <summary>
/// The typed counterpart of one <c>nuncio report --json</c> document.
/// </summary>
public sealed class Report
{
    /// <summary>Schema version of the document. Version 1 is the frozen contract this package understands.</summary>
    public int Version { get; init; }

    /// <summary>Repository slug, for example <c>alice/example</c>.</summary>
    public string Repo { get; init; } = "";

    /// <summary>When nuncio generated the report.</summary>
    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>Whether the run was a dry run and therefore mutated nothing.</summary>
    public bool DryRun { get; init; }

    /// <summary>Platforms the repository is mirrored to.</summary>
    public IReadOnlyList<PlatformInfo> Platforms { get; init; } = Array.Empty<PlatformInfo>();

    /// <summary>One row per ref nuncio considered.</summary>
    public IReadOnlyList<RefResult> Refs { get; init; } = Array.Empty<RefResult>();

    /// <summary>Every planned action, flattened across refs.</summary>
    public IReadOnlyList<ReportAction> Actions { get; init; } = Array.Empty<ReportAction>();

    /// <summary>What happened to each planned action, when the run executed them.</summary>
    public IReadOnlyList<Outcome> Outcomes { get; init; } = Array.Empty<Outcome>();

    /// <summary>Permanent refs that keep tips reachable.</summary>
    public IReadOnlyList<Snapshot> Snapshots { get; init; } = Array.Empty<Snapshot>();

    /// <summary>The lost-commit proof.</summary>
    public Lost Lost { get; init; } = new();

    /// <summary>Namespaced refs holding merge attempts.</summary>
    public IReadOnlyList<string> MergeAttempts { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Number of findings. Taken from the document when present, otherwise computed from
    /// <see cref="Refs"/> with nuncio's rule.
    /// </summary>
    public int Findings { get; init; }

    /// <summary>Whether anything in the report deserves a human look.</summary>
    public bool HasFindings => Findings > 0;

    /// <summary>Whether the report cannot prove that zero commits were lost.</summary>
    public bool HasLost => Lost.IsUnsafe;

    /// <summary>Whether at least one ref is a divergence.</summary>
    public bool HasDivergence => Refs.Any(r => r.Class == Class.Divergence);

    /// <summary>
    /// Parse one report document. Throws <see cref="UnsupportedReportVersionException"/>
    /// when the document declares a schema version this package does not understand.
    /// </summary>
    /// <param name="json">The UTF-8 JSON text of one report object.</param>
    /// <returns>The typed report.</returns>
    public static Report Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return ReportJson.Deserialize(json);
    }

    /// <summary>Read and parse one report file.</summary>
    /// <param name="path">Path to a JSON document produced by <c>nuncio report --json</c>.</param>
    /// <returns>The typed report.</returns>
    public static Report Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadAllText(path));
    }

    /// <summary>
    /// Check the three invariants that make <c>lost commits 0</c> meaningful. Returns every
    /// violation instead of stopping at the first one.
    /// </summary>
    /// <returns>An empty list when the report is safe.</returns>
    public IReadOnlyList<SafetyViolation> ValidateSafety()
    {
        var violations = new List<SafetyViolation>();

        if (!Lost.Complete && Lost.Missing.Count == 0)
        {
            violations.Add(new SafetyViolation(
                SafetyViolation.LostIncompleteWithoutMissing,
                null,
                null,
                "lost.complete is false but lost.missing is empty; an unknown lost-commit count must name the objects it could not inspect."));
        }

        if (Actions.Count > 0)
        {
            CheckDestructiveActions(violations, Actions, fallbackRef: null);
        }

        foreach (var result in Refs)
        {
            CheckDestructiveActions(violations, result.Actions, result.Ref);
        }

        foreach (var result in Refs)
        {
            if (result.Class != Class.Divergence)
            {
                continue;
            }

            var covered =
                result.Actions.Any(a =>
                    a.Kind == ActionKind.Snapshot &&
                    !string.IsNullOrEmpty(a.SnapshotRef) &&
                    SameRef(a.Ref, result.Ref)) ||
                Snapshots.Any(s => SameRef(s.Ref, result.Ref));

            if (!covered)
            {
                violations.Add(new SafetyViolation(
                    SafetyViolation.DivergenceWithoutSnapshot,
                    result.Ref,
                    null,
                    $"{result.Ref} is a divergence but neither its actions nor the snapshot list contains a snapshot ref for it."));
            }
        }

        return violations
            .DistinctBy(v => (v.Code, v.Ref, v.Platform, v.Message))
            .ToList();
    }

    /// <summary>
    /// Throw <see cref="ReportSafetyException"/> when <see cref="ValidateSafety"/> finds any
    /// violation. A report that cannot prove its own safety is not a clean report.
    /// </summary>
    public void AssertSafe()
    {
        var violations = ValidateSafety();
        if (violations.Count > 0)
        {
            throw new ReportSafetyException(violations);
        }
    }

    private static void CheckDestructiveActions(
        List<SafetyViolation> violations,
        IReadOnlyList<ReportAction> actions,
        string? fallbackRef)
    {
        for (var i = 0; i < actions.Count; i++)
        {
            var action = actions[i];
            if (!action.IsDestructive)
            {
                continue;
            }

            var targetRef = action.Ref ?? fallbackRef;
            if (string.IsNullOrEmpty(action.Platform) || string.IsNullOrEmpty(targetRef))
            {
                violations.Add(new SafetyViolation(
                    SafetyViolation.DestructiveWithoutSnapshot,
                    targetRef,
                    action.Platform,
                    $"{WireNames.Action(action.Kind)} has no platform or ref, so a preceding snapshot cannot be established."));
                continue;
            }

            var covered = false;
            for (var j = 0; j < i; j++)
            {
                var candidate = actions[j];
                if (candidate.Kind != ActionKind.Snapshot || string.IsNullOrEmpty(candidate.SnapshotRef))
                {
                    continue;
                }

                if (!string.Equals(candidate.Platform, action.Platform, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!string.Equals(candidate.Ref ?? fallbackRef, targetRef, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(candidate.FromSha) &&
                    !string.IsNullOrEmpty(action.FromSha) &&
                    !string.Equals(candidate.FromSha, action.FromSha, StringComparison.Ordinal))
                {
                    continue;
                }

                covered = true;
                break;
            }

            if (!covered)
            {
                violations.Add(new SafetyViolation(
                    SafetyViolation.DestructiveWithoutSnapshot,
                    targetRef,
                    action.Platform,
                    $"{WireNames.Action(action.Kind)} on {action.Platform} for {targetRef} has no preceding snapshot action for the same platform, ref and source commit."));
            }
        }
    }

    private static bool SameRef(string? left, string? right) =>
        left is not null &&
        right is not null &&
        string.Equals(left, right, StringComparison.Ordinal);
}
