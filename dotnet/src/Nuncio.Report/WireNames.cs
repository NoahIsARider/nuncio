namespace Nuncio.Report;

/// <summary>Maps the enums back to the exact strings used by the JSON contract.</summary>
internal static class WireNames
{
    public static string ClassName(Class value) => value switch
    {
        Class.Equal => "equal",
        Class.FastForward => "fast-forward",
        Class.HistoryRewrite => "history-rewrite",
        Class.Divergence => "divergence",
        Class.Created => "created",
        Class.Deleted => "deleted",
        Class.TagMoved => "tag-moved",
        Class.Namespace => "namespace",
        Class.CapabilityBlocked => "capability-blocked",
        Class.Unreachable => "unreachable",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "unknown ref class"),
    };

    public static string Action(ActionKind value) => value switch
    {
        ActionKind.CreateRepo => "create-repo",
        ActionKind.Snapshot => "snapshot",
        ActionKind.Push => "push",
        ActionKind.ForcePush => "force-push",
        ActionKind.Unprotect => "unprotect",
        ActionKind.Reprotect => "reprotect",
        ActionKind.MergeAttempt => "merge-attempt",
        ActionKind.DeleteRef => "delete-ref",
        ActionKind.SetMeta => "set-meta",
        ActionKind.Report => "report",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "unknown action kind"),
    };
}
