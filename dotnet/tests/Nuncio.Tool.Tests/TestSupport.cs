using ReportModel = Nuncio.Report.Report;

namespace Nuncio.Tool.Tests;

internal static class TestData
{
    public const string Clean =
        """
        {"version":1,"repo":"alice/example","generated_at":"2025-09-27T19:06:40Z","dry_run":false,"platforms":[{"name":"github","coordinates":"alice/example"}],"refs":[{"ref":"refs/heads/main","class":"equal","peers":[{"platform":"github","present":true,"sha":"aaaaaaa1"}]}],"actions":[],"outcomes":[],"lost_commits":0,"lost_complete":true,"snapshots":[],"merge_attempts":null,"findings":0}
        """;

    public static string FilePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public static ReportModel Sample() => ReportModel.Load(FilePath("sample-report.json"));

    public static string SampleJson() => File.ReadAllText(FilePath("sample-report.json"));

    public static string SampleText() => File.ReadAllText(FilePath("sample-report.txt"));

    public static string LostUnknownJson()
    {
        return SampleJson()
            .Replace("\"lost_commits\": 0", "\"lost_commits\": null", StringComparison.Ordinal)
            .Replace("\"lost_complete\": true", "\"lost_complete\": false", StringComparison.Ordinal)
            .Replace(
                "\"snapshots\": [",
                "\"lost_missing\": [\"deadbeef\", \"cafebabe\"],\n  \"snapshots\": [",
                StringComparison.Ordinal);
    }
}
