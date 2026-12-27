namespace Nuncio.Report;

/// <summary>
/// How one ref differs across the platforms that advertise it. These are the ten
/// values the frozen <c>nuncio report --json</c> contract can emit.
/// </summary>
public enum Class
{
    /// <summary>Every platform advertises the same commit.</summary>
    Equal,

    /// <summary>One tip is an ancestor of another, so the behind platforms can advance.</summary>
    FastForward,

    /// <summary>A ref was rewritten rather than advanced.</summary>
    HistoryRewrite,

    /// <summary>Two or more unrelated tips; nuncio parks the divergence instead of choosing.</summary>
    Divergence,

    /// <summary>The ref exists on at least one platform and is missing on another.</summary>
    Created,

    /// <summary>The ref disappeared from at least one platform.</summary>
    Deleted,

    /// <summary>A tag now points at a different commit.</summary>
    TagMoved,

    /// <summary>The ref lives in a namespace a platform reserves, such as GitHub's <c>refs/pull/*</c>.</summary>
    Namespace,

    /// <summary>Policy asked for an operation the platform cannot perform.</summary>
    CapabilityBlocked,

    /// <summary>No configured platform could be reached, so nothing is claimed.</summary>
    Unreachable,
}
