using System.Globalization;
using System.Text;
using Nuncio.Report;
using ReportModel = Nuncio.Report.Report;

namespace Nuncio.Tool;

/// <summary>Renders a report as Markdown suitable for <c>$GITHUB_STEP_SUMMARY</c>.</summary>
internal static class MarkdownRenderer
{
    public static string Render(ReportModel report)
    {
        var builder = new StringBuilder(1024);
        builder.Append("## ").Append(EscapeCell(report.Repo)).Append(report.DryRun ? " (dry run)" : "").Append("\n\n");
        builder
            .Append("_Generated ")
            .Append(report.GeneratedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))
            .Append(" · schema v")
            .Append(report.Version.ToString(CultureInfo.InvariantCulture))
            .Append("_\n\n");

        if (report.Platforms.Count > 0)
        {
            var platforms = report.Platforms
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => "`" + EscapeCode(p.Name + ":" + p.Coordinates) + "`");
            builder.Append("**Platforms:** ").Append(string.Join(", ", platforms)).Append("\n\n");
        }

        builder.Append("| REF | CLASS | NOTICE |\n");
        builder.Append("| --- | --- | --- |\n");
        if (report.Refs.Count == 0)
        {
            builder.Append("| _(none)_ | equal | - |\n");
        }

        foreach (var result in report.Refs)
        {
            builder
                .Append("| `")
                .Append(EscapeCode(result.Ref))
                .Append("` | ")
                .Append(WireNames.ClassName(result.Class))
                .Append(" | ")
                .Append(EscapeCell(TableRenderer.NoticeFor(result)))
                .Append(" |\n");
        }

        builder.Append('\n');
        builder.Append("- **Lost commits:** ").Append(TableRenderer.LostText(report.Lost)).Append('\n');
        builder.Append("- **Findings:** ").Append(report.Findings.ToString(CultureInfo.InvariantCulture)).Append('\n');
        builder
            .Append("- **Snapshots written:** ")
            .Append(EscapeCell(TableRenderer.SnapshotText(report.Snapshots)))
            .Append('\n');
        builder
            .Append("- **Merge attempts:** ")
            .Append(EscapeCell(TableRenderer.MergeText(report.Actions)))
            .Append('\n');
        builder
            .Append("- **To resolve:** ")
            .Append(EscapeCell(TableRenderer.ResolveText(report.Refs)))
            .Append('\n');

        return builder.ToString();
    }

    private static string EscapeCell(string value) =>
        value
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal);

    private static string EscapeCode(string value) =>
        EscapeCell(value).Replace("`", "'", StringComparison.Ordinal);
}
