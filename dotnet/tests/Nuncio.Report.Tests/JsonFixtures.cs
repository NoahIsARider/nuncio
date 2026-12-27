using System.Text;

namespace Nuncio.Report.Tests;

/// <summary>Small hand-built documents; they deliberately bypass the production serializer.</summary>
internal static class JsonFixtures
{
    public static string Minimal(
        string refs = "",
        string? actions = null,
        string? outcomes = null,
        string? snapshots = null,
        string? lostCommits = "0",
        string lostComplete = "true",
        string? lostMissing = null,
        string? findings = null,
        string extra = "")
    {
        var builder = new StringBuilder();
        builder.Append(
            "{\"version\":1,\"repo\":\"alice/example\",\"generated_at\":\"2025-09-27T19:06:40Z\",\"dry_run\":false,\"platforms\":[]");
        builder.Append(",\"refs\":[").Append(refs).Append(']');
        builder.Append(",\"actions\":[").Append(actions ?? "").Append(']');
        builder.Append(",\"outcomes\":[").Append(outcomes ?? "").Append(']');
        builder.Append(",\"lost_commits\":").Append(lostCommits ?? "null");
        builder.Append(",\"lost_complete\":").Append(lostComplete);
        if (lostMissing is not null)
        {
            builder.Append(",\"lost_missing\":[").Append(lostMissing).Append(']');
        }

        builder.Append(",\"snapshots\":[").Append(snapshots ?? "").Append(']');
        builder.Append(",\"merge_attempts\":null");
        if (findings is not null)
        {
            builder.Append(",\"findings\":").Append(findings);
        }

        builder.Append(extra);
        builder.Append('}');
        return builder.ToString();
    }
}
