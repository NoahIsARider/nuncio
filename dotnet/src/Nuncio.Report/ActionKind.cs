namespace Nuncio.Report;

/// <summary>
/// One planned or executed mutation, or a report-only step. These are the ten
/// values the frozen <c>nuncio report --json</c> contract can emit.
/// </summary>
public enum ActionKind
{
    /// <summary>Create a repository on a platform that cannot create one by pushing.</summary>
    CreateRepo,

    /// <summary>Write a permanent <c>refs/nuncio/snapshot/...</c> ref so a tip stays reachable.</summary>
    Snapshot,

    /// <summary>Fast-forward a ref on one platform.</summary>
    Push,

    /// <summary>Rewrite a ref on one platform. Destructive: it must follow a snapshot.</summary>
    ForcePush,

    /// <summary>Temporarily remove branch protection before a force-push.</summary>
    Unprotect,

    /// <summary>Restore branch protection after a force-push.</summary>
    Reprotect,

    /// <summary>Publish a merge attempt at a <c>refs/nuncio/merge/...</c> ref.</summary>
    MergeAttempt,

    /// <summary>Delete a ref. Destructive: it must follow a snapshot.</summary>
    DeleteRef,

    /// <summary>Set repository metadata.</summary>
    SetMeta,

    /// <summary>Record the report itself.</summary>
    Report,
}
