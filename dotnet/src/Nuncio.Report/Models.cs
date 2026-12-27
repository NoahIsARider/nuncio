namespace Nuncio.Report;

/// <summary>One platform's name for the repository being reported.</summary>
public sealed class PlatformInfo
{
    /// <summary>Platform name, for example <c>github</c> or <c>codeberg</c>.</summary>
    public string Name { get; init; } = "";

    /// <summary>Platform-specific coordinates, for example <c>alice/example</c>.</summary>
    public string Coordinates { get; init; } = "";
}

/// <summary>One platform's last observation of a ref.</summary>
public sealed class Peer
{
    /// <summary>Platform name.</summary>
    public string Platform { get; init; } = "";

    /// <summary>Whether the ref exists on this platform.</summary>
    public bool Present { get; init; }

    /// <summary>Commit the ref points at, when present.</summary>
    public string? Sha { get; init; }

    /// <summary>Whether the platform failed to answer. Unknown is never treated as absent.</summary>
    public bool Unknown { get; init; }
}

/// <summary>Something nuncio did not do, and why.</summary>
public sealed class Notice
{
    /// <summary>Platform the notice is about, when it is about one.</summary>
    public string? Platform { get; init; }

    /// <summary>Machine-readable notice kind, for example <c>park</c> or <c>namespace</c>.</summary>
    public string Kind { get; init; } = "";

    /// <summary>Human-readable explanation.</summary>
    public string Text { get; init; } = "";
}

/// <summary>One step in the plan, or one step an execution attempted.</summary>
public sealed class ReportAction
{
    /// <summary>What the step does.</summary>
    public ActionKind Kind { get; init; }

    /// <summary>Platform the step applies to, when it targets one.</summary>
    public string? Platform { get; init; }

    /// <summary>Ref the step applies to, when it targets one.</summary>
    public string? Ref { get; init; }

    /// <summary>Commit the ref pointed at before the step.</summary>
    public string? FromSha { get; init; }

    /// <summary>Commit the ref should point at after the step.</summary>
    public string? ToSha { get; init; }

    /// <summary>Force-push lease commit, when the platform requires one.</summary>
    public string? LeaseSha { get; init; }

    /// <summary>Permanent snapshot ref this step writes, for <see cref="ActionKind.Snapshot"/>.</summary>
    public string? SnapshotRef { get; init; }

    /// <summary>Namespaced ref holding a merge attempt, for <see cref="ActionKind.MergeAttempt"/>.</summary>
    public string? MergeRef { get; init; }

    /// <summary>One side of a merge attempt.</summary>
    public string? Ours { get; init; }

    /// <summary>The other side of a merge attempt.</summary>
    public string? Theirs { get; init; }

    /// <summary>Source commit for an operation that copies a tip.</summary>
    public string? SourceSha { get; init; }

    /// <summary>Why the planner emitted the step.</summary>
    public string? Reason { get; init; }

    /// <summary>
    /// Whether the step can make a commit unreachable and therefore must be preceded by
    /// a snapshot of the same platform, ref and source commit.
    /// </summary>
    public bool IsDestructive => Kind is ActionKind.ForcePush or ActionKind.DeleteRef;
}

/// <summary>What happened to one planned action during execution.</summary>
public sealed class Outcome
{
    /// <summary>Kind of the action that was attempted.</summary>
    public ActionKind Action { get; init; }

    /// <summary>Platform the action targeted.</summary>
    public string? Platform { get; init; }

    /// <summary>Ref the action targeted.</summary>
    public string? Ref { get; init; }

    /// <summary>Execution status reported by nuncio.</summary>
    public string Status { get; init; } = "";

    /// <summary>Error text, when the action failed or was declined.</summary>
    public string? Error { get; init; }
}

/// <summary>A permanent ref that keeps a commit reachable.</summary>
public sealed class Snapshot
{
    /// <summary>Platform that holds the snapshot ref.</summary>
    public string Platform { get; init; } = "";

    /// <summary>Ref whose tip was preserved.</summary>
    public string Ref { get; init; } = "";

    /// <summary>Commit the snapshot points at.</summary>
    public string Sha { get; init; } = "";

    /// <summary>Permanent snapshot ref name.</summary>
    public string Tag { get; init; } = "";

    /// <summary>Snapshot creation time, as Unix seconds.</summary>
    public long CreatedAt { get; init; }

    /// <summary>Snapshot creation time as a <see cref="DateTimeOffset"/> in UTC.</summary>
    public DateTimeOffset CreatedAtUtc => DateTimeOffset.FromUnixTimeSeconds(CreatedAt);
}

/// <summary>
/// The lost-commit proof. <see cref="Complete"/> is false when nuncio could not inspect
/// every object, in which case <see cref="Count"/> must not be read as zero.
/// </summary>
public sealed class Lost
{
    /// <summary>Number of unreachable commits, or <see langword="null"/> when unknown.</summary>
    public int? Count { get; init; }

    /// <summary>Whether nuncio could inspect every object needed for the count.</summary>
    public bool Complete { get; init; }

    /// <summary>Objects nuncio could not inspect. Required when <see cref="Complete"/> is false.</summary>
    public IReadOnlyList<string> Missing { get; init; } = Array.Empty<string>();

    /// <summary>True only when the count is known and exactly zero.</summary>
    public bool IsZero => Complete && Count == 0;

    /// <summary>
    /// True when the report cannot prove that nothing was lost: an incomplete count is
    /// unsafe even when <see cref="Count"/> happens to hold a number.
    /// </summary>
    public bool IsUnsafe => !Complete || Count != 0;
}

/// <summary>One row of the report: a ref, how it differs, and what nuncio did about it.</summary>
public sealed class RefResult
{
    /// <summary>Full ref name, for example <c>refs/heads/main</c>.</summary>
    public string Ref { get; init; } = "";

    /// <summary>Classification of the ref across platforms.</summary>
    public Class Class { get; init; }

    /// <summary>Merge base of the divergence, when one is known.</summary>
    public string? Base { get; init; }

    /// <summary>Each platform's observation of the ref.</summary>
    public IReadOnlyList<Peer> Peers { get; init; } = Array.Empty<Peer>();

    /// <summary>Steps planned for this ref.</summary>
    public IReadOnlyList<ReportAction> Actions { get; init; } = Array.Empty<ReportAction>();

    /// <summary>Things nuncio did not do for this ref, and why.</summary>
    public IReadOnlyList<Notice> Notices { get; init; } = Array.Empty<Notice>();

    /// <summary>Capability or namespace reason the ref could not be handled, when one applies.</summary>
    public string? Blocked { get; init; }

    /// <summary>Authority named for this ref by policy, if any. Intent, not a licence to overwrite.</summary>
    public string? Authority { get; init; }
}
