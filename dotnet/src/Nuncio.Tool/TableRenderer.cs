using System.Globalization;
using System.Text;
using Nuncio.Report;
using ReportModel = Nuncio.Report.Report;

namespace Nuncio.Tool;

/// <summary>
/// Renders the same REF / CLASS / NOTICE table the Go binary prints. The golden fixture
/// <c>internal/report/testdata/dotnet-sample-report.txt</c> pins this output byte for byte.
/// </summary>
internal static class TableRenderer
{
    private const int ClassWidth = 16;

    public static string Render(ReportModel report)
    {
        var builder = new StringBuilder(1024);
        builder.Append(report.DryRun ? report.Repo + " (dry run)\n" : report.Repo + "\n");

        var platforms = report.Platforms
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => p.Name + ":" + p.Coordinates);
        builder.Append("  ").Append(string.Join("   ", platforms)).Append("\n\n");

        var width = "REF".Length;
        foreach (var result in report.Refs)
        {
            width = Math.Max(width, result.Ref.Length);
        }

        width = Math.Clamp(width, 24, 60);

        builder
            .Append("  ")
            .Append("REF".PadRight(width))
            .Append("  ")
            .Append("CLASS".PadRight(ClassWidth))
            .Append("  NOTICE\n");

        if (report.Refs.Count == 0)
        {
            builder
                .Append("  ")
                .Append("(none)".PadRight(width))
                .Append("  ")
                .Append("equal".PadRight(ClassWidth))
                .Append("  -\n");
        }

        foreach (var result in report.Refs)
        {
            var refName = result.Ref;
            if (refName.Length > width)
            {
                refName = "…" + refName[(refName.Length - (width - 1))..];
            }

            builder
                .Append("  ")
                .Append(refName.PadRight(width))
                .Append("  ")
                .Append(WireNames.ClassName(result.Class).PadRight(ClassWidth))
                .Append("  ")
                .Append(NoticeFor(result))
                .Append('\n');
        }

        builder.Append('\n');
        builder.Append("  lost commits        ").Append(LostText(report.Lost)).Append('\n');
        builder.Append("  snapshots written   ").Append(SnapshotText(report.Snapshots)).Append('\n');
        builder.Append("  merge attempts      ").Append(MergeText(report.Actions)).Append('\n');
        builder.Append("  to resolve          ").Append(ResolveText(report.Refs)).Append('\n');
        return builder.ToString();
    }

    internal static string NoticeFor(RefResult result)
    {
        var parts = new List<string>();

        switch (result.Class)
        {
            case Class.Equal:
                return "-";

            case Class.FastForward:
                {
                    var from = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var peer in result.Peers)
                    {
                        if (peer.Present)
                        {
                            from[peer.Platform] = Short(peer.Sha);
                        }
                    }

                    foreach (var peer in result.Peers)
                    {
                        if (peer.Present)
                        {
                            parts.Add(peer.Platform + " " + from[peer.Platform]);
                        }
                    }

                    var lagging = result.Actions
                        .Where(a => a.Kind == ActionKind.Push)
                        .Select(a => a.Platform ?? "")
                        .Where(p => p.Length > 0)
                        .Distinct(StringComparer.Ordinal)
                        .ToArray();

                    if (lagging.Length > 0)
                    {
                        parts.Add("fb " + string.Join(",", lagging));
                    }

                    break;
                }

            case Class.Divergence:
            case Class.HistoryRewrite:
            case Class.TagMoved:
                {
                    var shas = result.Peers
                        .Where(p => p.Present)
                        .Select(p => p.Platform + " " + Short(p.Sha));
                    parts.Add(string.Join(", ", shas));

                    if (HasKind(result.Actions, ActionKind.ForcePush))
                    {
                        parts.Add("force from authority");
                    }

                    if (HasKind(result.Actions, ActionKind.MergeAttempt))
                    {
                        parts.Add("merge refs");
                    }

                    if (HasNotice(result, "park"))
                    {
                        parts.Add("parked");
                    }

                    break;
                }

            case Class.Created:
                parts.Add("created on " + ActionPlatforms(result.Actions, ActionKind.Push));
                break;

            case Class.Deleted:
                {
                    var names = result.Notices
                        .Where(n => n.Kind == "deleted")
                        .Select(n => n.Text)
                        .ToList();
                    if (names.Count == 0)
                    {
                        names.Add("deleted");
                    }

                    parts.Add(string.Join(", ", names));
                    if (HasKind(result.Actions, ActionKind.DeleteRef))
                    {
                        parts.Add("propagated");
                    }

                    break;
                }

            case Class.Namespace:
                parts.Add(FirstNotice(result, "namespace"));
                break;

            case Class.CapabilityBlocked:
                parts.Add(FirstNotice(result, "capability"));
                break;

            case Class.Unreachable:
                parts.Add(FirstNotice(result, "unreachable"));
                break;
        }

        if (parts.Count == 0)
        {
            parts.Add(FirstNotice(result, ""));
        }

        var notice = string.Join("; ", parts.Where(p => p.Length > 0)).Trim();
        return notice.Length == 0 ? "-" : notice;
    }

    internal static string LostText(Lost lost)
    {
        if (!lost.Complete)
        {
            if (lost.Missing.Count == 0)
            {
                return "unknown (objects unavailable; refusing to claim 0)";
            }

            var shown = lost.Missing.Take(3);
            return $"unknown ({lost.Missing.Count} objects unavailable: {string.Join(", ", shown)})";
        }

        return lost.Count?.ToString(CultureInfo.InvariantCulture) ?? "unknown";
    }

    internal static string SnapshotText(IReadOnlyList<Snapshot> snapshots)
    {
        if (snapshots.Count == 0)
        {
            return "-";
        }

        var byTag = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var snapshot in snapshots)
        {
            if (!byTag.TryGetValue(snapshot.Tag, out var platforms))
            {
                platforms = new List<string>();
                byTag[snapshot.Tag] = platforms;
            }

            platforms.Add(snapshot.Platform);
        }

        var tags = byTag.Keys.ToList();
        tags.Sort(StringComparer.Ordinal);
        var rendered = new List<string>(tags.Count);
        foreach (var tag in tags)
        {
            var platforms = byTag[tag];
            platforms.Sort(StringComparer.Ordinal);
            rendered.Add(tag + " (" + string.Join(", ", platforms) + ")");
        }

        return string.Join(" ", rendered);
    }

    internal static string MergeText(IReadOnlyList<ReportAction> actions)
    {
        var refs = new List<string>();
        foreach (var action in actions)
        {
            if (action.Kind == ActionKind.MergeAttempt && !string.IsNullOrEmpty(action.MergeRef))
            {
                refs.Add(action.MergeRef + " (" + (action.Platform ?? "") + ")");
            }
        }

        if (refs.Count == 0)
        {
            return "-";
        }

        refs.Sort(StringComparer.Ordinal);
        return string.Join(" ", refs);
    }

    internal static string ResolveText(IReadOnlyList<RefResult> refs)
    {
        var names = refs
            .Where(r => r.Class != Class.Equal || !string.IsNullOrEmpty(r.Blocked))
            .Select(r => r.Ref)
            .ToList();

        if (names.Count == 0)
        {
            return "-";
        }

        names.Sort(StringComparer.Ordinal);
        return string.Join(", ", names);
    }

    private static string FirstNotice(RefResult result, string kind)
    {
        foreach (var notice in result.Notices)
        {
            if (kind.Length == 0 || notice.Kind == kind)
            {
                return string.IsNullOrEmpty(notice.Platform)
                    ? notice.Text
                    : notice.Platform + ": " + notice.Text;
            }
        }

        return "";
    }

    private static bool HasKind(IReadOnlyList<ReportAction> actions, ActionKind kind) =>
        actions.Any(action => action.Kind == kind);

    private static bool HasNotice(RefResult result, string kind) =>
        result.Notices.Any(notice => notice.Kind == kind);

    private static string ActionPlatforms(IReadOnlyList<ReportAction> actions, ActionKind kind)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var platforms = new List<string>();
        foreach (var action in actions)
        {
            if (action.Kind == kind && !string.IsNullOrEmpty(action.Platform) && seen.Add(action.Platform))
            {
                platforms.Add(action.Platform);
            }
        }

        if (platforms.Count == 0)
        {
            return "?";
        }

        platforms.Sort(StringComparer.Ordinal);
        return string.Join(",", platforms);
    }

    private static string Short(string? sha)
    {
        if (string.IsNullOrEmpty(sha))
        {
            return "";
        }

        return sha.Length > 7 ? sha[..7] : sha;
    }
}
