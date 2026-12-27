using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nuncio.Report;

/// <summary>
/// The wire layer. The public model cannot express the flattened
/// <c>lost_commits</c> / <c>lost_complete</c> / <c>lost_missing</c> trio directly, so the
/// document is read through a private DTO and then mapped. Nothing else knows the JSON.
/// </summary>
internal static class ReportJson
{
    public const int SupportedVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    public static Report Deserialize(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new ReportSchemaException("report is not valid JSON: " + exception.Message, exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
            {
                throw new ReportSchemaException(
                    "report is a JSON array; nuncio emits an array when it reports several repositories. " +
                    "Pass one report object, or use --repo <owner/name>.");
            }

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new ReportSchemaException($"report must be a JSON object, not {root.ValueKind}.");
            }

            if (!root.TryGetProperty("version", out var versionElement) ||
                versionElement.ValueKind != JsonValueKind.Number ||
                !versionElement.TryGetInt32(out var version))
            {
                throw new ReportSchemaException("report has no integer version field.");
            }

            if (version != SupportedVersion)
            {
                throw new UnsupportedReportVersionException(version);
            }

            ReportDto? dto;
            try
            {
                dto = root.Deserialize<ReportDto>(SerializerOptions);
            }
            catch (JsonException exception)
            {
                throw new ReportSchemaException(
                    "report does not match nuncio schema version 1: " + exception.Message, exception);
            }

            if (dto is null)
            {
                throw new ReportSchemaException("report JSON is null.");
            }

            return Map(dto);
        }
    }

    private static Report Map(ReportDto dto)
    {
        var refs = MapRefs(dto.Refs);
        return new Report
        {
            Version = dto.Version ?? SupportedVersion,
            Repo = RequireNonEmpty(dto.Repo, "repo"),
            GeneratedAt = ParseTimestamp(RequireNonEmpty(dto.GeneratedAt, "generated_at")),
            DryRun = dto.DryRun ?? false,
            Platforms = MapPlatforms(dto.Platforms),
            Refs = refs,
            Actions = MapActions(dto.Actions, "actions"),
            Outcomes = MapOutcomes(dto.Outcomes),
            Snapshots = MapSnapshots(dto.Snapshots),
            Lost = MapLost(dto),
            MergeAttempts = MapMergeAttempts(dto.MergeAttempts),
            Findings = dto.Findings ?? CountFindings(refs),
        };
    }

    private static IReadOnlyList<RefResult> MapRefs(List<RefDto?>? list)
    {
        if (list is null)
        {
            return Array.Empty<RefResult>();
        }

        var results = new List<RefResult>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            var where = $"refs[{i}]";
            var dto = list[i] ?? throw new ReportSchemaException($"report is missing {where}.");
            results.Add(new RefResult
            {
                Ref = RequireNonEmpty(dto.Ref, where + ".ref"),
                Class = ParseClass(RequireNonEmpty(dto.Class, where + ".class"), where + ".class"),
                Base = EmptyToNull(dto.Base),
                Peers = MapPeers(dto.Peers, where + ".peers"),
                Actions = MapActions(dto.Actions, where + ".actions"),
                Notices = MapNotices(dto.Notices, where + ".notices"),
                Blocked = EmptyToNull(dto.Blocked),
                Authority = EmptyToNull(dto.Authority),
            });
        }

        return results;
    }

    private static IReadOnlyList<PlatformInfo> MapPlatforms(List<PlatformDto?>? list)
    {
        if (list is null)
        {
            return Array.Empty<PlatformInfo>();
        }

        var results = new List<PlatformInfo>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            var dto = list[i] ?? throw new ReportSchemaException($"report is missing platforms[{i}].");
            results.Add(new PlatformInfo
            {
                Name = RequireNonEmpty(dto.Name, $"platforms[{i}].name"),
                Coordinates = dto.Coordinates ?? "",
            });
        }

        return results;
    }

    private static IReadOnlyList<Peer> MapPeers(List<PeerDto?>? list, string where)
    {
        if (list is null)
        {
            return Array.Empty<Peer>();
        }

        var results = new List<Peer>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            var dto = list[i] ?? throw new ReportSchemaException($"report is missing {where}[{i}].");
            results.Add(new Peer
            {
                Platform = RequireNonEmpty(dto.Platform, $"{where}[{i}].platform"),
                Present = dto.Present ?? false,
                Sha = EmptyToNull(dto.Sha),
                Unknown = dto.Unknown ?? false,
            });
        }

        return results;
    }

    private static IReadOnlyList<ReportAction> MapActions(List<ActionDto?>? list, string where)
    {
        if (list is null)
        {
            return Array.Empty<ReportAction>();
        }

        var results = new List<ReportAction>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            var dto = list[i] ?? throw new ReportSchemaException($"report is missing {where}[{i}].");
            results.Add(new ReportAction
            {
                Kind = ParseActionKind(RequireNonEmpty(dto.Kind, $"{where}[{i}].kind"), $"{where}[{i}].kind"),
                Platform = EmptyToNull(dto.Platform),
                Ref = EmptyToNull(dto.Ref),
                FromSha = EmptyToNull(dto.FromSha),
                ToSha = EmptyToNull(dto.ToSha),
                LeaseSha = EmptyToNull(dto.LeaseSha),
                SnapshotRef = EmptyToNull(dto.SnapshotRef),
                MergeRef = EmptyToNull(dto.MergeRef),
                Ours = EmptyToNull(dto.Ours),
                Theirs = EmptyToNull(dto.Theirs),
                SourceSha = EmptyToNull(dto.SourceSha),
                Reason = EmptyToNull(dto.Reason),
            });
        }

        return results;
    }

    private static IReadOnlyList<Notice> MapNotices(List<NoticeDto?>? list, string where)
    {
        if (list is null)
        {
            return Array.Empty<Notice>();
        }

        var results = new List<Notice>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            var dto = list[i] ?? throw new ReportSchemaException($"report is missing {where}[{i}].");
            results.Add(new Notice
            {
                Platform = EmptyToNull(dto.Platform),
                Kind = RequireNonEmpty(dto.Kind, $"{where}[{i}].kind"),
                Text = RequireNonEmpty(dto.Text, $"{where}[{i}].text"),
            });
        }

        return results;
    }

    private static IReadOnlyList<Outcome> MapOutcomes(List<OutcomeDto?>? list)
    {
        if (list is null)
        {
            return Array.Empty<Outcome>();
        }

        var results = new List<Outcome>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            var dto = list[i] ?? throw new ReportSchemaException($"report is missing outcomes[{i}].");
            results.Add(new Outcome
            {
                Action = ParseActionKind(
                    RequireNonEmpty(dto.Action, $"outcomes[{i}].action"),
                    $"outcomes[{i}].action"),
                Platform = EmptyToNull(dto.Platform),
                Ref = EmptyToNull(dto.Ref),
                Status = dto.Status ?? "",
                Error = EmptyToNull(dto.Error),
            });
        }

        return results;
    }

    private static IReadOnlyList<Snapshot> MapSnapshots(List<SnapshotDto?>? list)
    {
        if (list is null)
        {
            return Array.Empty<Snapshot>();
        }

        var results = new List<Snapshot>(list.Count);
        for (var i = 0; i < list.Count; i++)
        {
            var dto = list[i] ?? throw new ReportSchemaException($"report is missing snapshots[{i}].");
            results.Add(new Snapshot
            {
                Platform = RequireNonEmpty(dto.Platform, $"snapshots[{i}].platform"),
                Ref = RequireNonEmpty(dto.Ref, $"snapshots[{i}].ref"),
                Sha = RequireNonEmpty(dto.Sha, $"snapshots[{i}].sha"),
                Tag = RequireNonEmpty(dto.Tag, $"snapshots[{i}].tag"),
                CreatedAt = dto.CreatedAt ?? 0,
            });
        }

        return results;
    }

    private static Lost MapLost(ReportDto dto)
    {
        var complete = dto.LostComplete ??
            throw new ReportSchemaException("report is missing required field \"lost_complete\".");
        if (complete && dto.LostCommits is null)
        {
            throw new ReportSchemaException(
                "lost_complete is true but lost_commits is null; a complete proof must carry a count.");
        }

        var missing = new List<string>();
        if (dto.LostMissing is not null)
        {
            foreach (var item in dto.LostMissing)
            {
                if (item is not null)
                {
                    missing.Add(item);
                }
            }
        }

        return new Lost
        {
            Count = dto.LostCommits,
            Complete = complete,
            Missing = missing,
        };
    }

    private static IReadOnlyList<string> MapMergeAttempts(List<string?>? list)
    {
        if (list is null)
        {
            return Array.Empty<string>();
        }

        var results = new List<string>(list.Count);
        foreach (var item in list)
        {
            if (item is not null)
            {
                results.Add(item);
            }
        }

        return results;
    }

    private static int CountFindings(IReadOnlyList<RefResult> refs)
    {
        var count = 0;
        foreach (var result in refs)
        {
            if (result.Class != Class.Equal)
            {
                count++;
                continue;
            }

            foreach (var notice in result.Notices)
            {
                if (notice.Kind is "namespace" or "capability" or "unreachable" or "deleted" or "park" or "merge")
                {
                    count++;
                    break;
                }
            }
        }

        return count;
    }

    private static Class ParseClass(string value, string where) => value switch
    {
        "equal" => Class.Equal,
        "fast-forward" => Class.FastForward,
        "history-rewrite" => Class.HistoryRewrite,
        "divergence" => Class.Divergence,
        "created" => Class.Created,
        "deleted" => Class.Deleted,
        "tag-moved" => Class.TagMoved,
        "namespace" => Class.Namespace,
        "capability-blocked" => Class.CapabilityBlocked,
        "unreachable" => Class.Unreachable,
        _ => throw new ReportSchemaException(
            $"unknown ref class \"{value}\" at {where}; schema version 1 defines ten classes."),
    };

    private static ActionKind ParseActionKind(string value, string where) => value switch
    {
        "create-repo" => ActionKind.CreateRepo,
        "snapshot" => ActionKind.Snapshot,
        "push" => ActionKind.Push,
        "force-push" => ActionKind.ForcePush,
        "unprotect" => ActionKind.Unprotect,
        "reprotect" => ActionKind.Reprotect,
        "merge-attempt" => ActionKind.MergeAttempt,
        "delete-ref" => ActionKind.DeleteRef,
        "set-meta" => ActionKind.SetMeta,
        "report" => ActionKind.Report,
        _ => throw new ReportSchemaException(
            $"unknown action kind \"{value}\" at {where}; schema version 1 defines ten kinds."),
    };

    private static DateTimeOffset ParseTimestamp(string value)
    {
        if (!DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed))
        {
            throw new ReportSchemaException($"generated_at \"{value}\" is not an RFC 3339 timestamp.");
        }

        return parsed;
    }

    private static string RequireNonEmpty(string? value, string field)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw new ReportSchemaException($"report is missing required field \"{field}\".");
        }

        return value;
    }

    private static string? EmptyToNull(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private sealed class ReportDto
    {
        [JsonPropertyName("version")]
        public int? Version { get; set; }

        [JsonPropertyName("repo")]
        public string? Repo { get; set; }

        [JsonPropertyName("generated_at")]
        public string? GeneratedAt { get; set; }

        [JsonPropertyName("dry_run")]
        public bool? DryRun { get; set; }

        [JsonPropertyName("platforms")]
        public List<PlatformDto?>? Platforms { get; set; }

        [JsonPropertyName("refs")]
        public List<RefDto?>? Refs { get; set; }

        [JsonPropertyName("actions")]
        public List<ActionDto?>? Actions { get; set; }

        [JsonPropertyName("outcomes")]
        public List<OutcomeDto?>? Outcomes { get; set; }

        [JsonPropertyName("lost_commits")]
        public int? LostCommits { get; set; }

        [JsonPropertyName("lost_complete")]
        public bool? LostComplete { get; set; }

        [JsonPropertyName("lost_missing")]
        public List<string?>? LostMissing { get; set; }

        [JsonPropertyName("snapshots")]
        public List<SnapshotDto?>? Snapshots { get; set; }

        [JsonPropertyName("merge_attempts")]
        public List<string?>? MergeAttempts { get; set; }

        [JsonPropertyName("findings")]
        public int? Findings { get; set; }
    }

    private sealed class PlatformDto
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("coordinates")]
        public string? Coordinates { get; set; }
    }

    private sealed class PeerDto
    {
        [JsonPropertyName("platform")]
        public string? Platform { get; set; }

        [JsonPropertyName("present")]
        public bool? Present { get; set; }

        [JsonPropertyName("sha")]
        public string? Sha { get; set; }

        [JsonPropertyName("unknown")]
        public bool? Unknown { get; set; }
    }

    private sealed class RefDto
    {
        [JsonPropertyName("ref")]
        public string? Ref { get; set; }

        [JsonPropertyName("class")]
        public string? Class { get; set; }

        [JsonPropertyName("base")]
        public string? Base { get; set; }

        [JsonPropertyName("peers")]
        public List<PeerDto?>? Peers { get; set; }

        [JsonPropertyName("actions")]
        public List<ActionDto?>? Actions { get; set; }

        [JsonPropertyName("notices")]
        public List<NoticeDto?>? Notices { get; set; }

        [JsonPropertyName("blocked")]
        public string? Blocked { get; set; }

        [JsonPropertyName("authority")]
        public string? Authority { get; set; }
    }

    private sealed class ActionDto
    {
        [JsonPropertyName("kind")]
        public string? Kind { get; set; }

        [JsonPropertyName("platform")]
        public string? Platform { get; set; }

        [JsonPropertyName("ref")]
        public string? Ref { get; set; }

        [JsonPropertyName("from_sha")]
        public string? FromSha { get; set; }

        [JsonPropertyName("to_sha")]
        public string? ToSha { get; set; }

        [JsonPropertyName("lease_sha")]
        public string? LeaseSha { get; set; }

        [JsonPropertyName("snapshot_ref")]
        public string? SnapshotRef { get; set; }

        [JsonPropertyName("merge_ref")]
        public string? MergeRef { get; set; }

        [JsonPropertyName("ours")]
        public string? Ours { get; set; }

        [JsonPropertyName("theirs")]
        public string? Theirs { get; set; }

        [JsonPropertyName("source_sha")]
        public string? SourceSha { get; set; }

        [JsonPropertyName("reason")]
        public string? Reason { get; set; }
    }

    private sealed class NoticeDto
    {
        [JsonPropertyName("platform")]
        public string? Platform { get; set; }

        [JsonPropertyName("kind")]
        public string? Kind { get; set; }

        [JsonPropertyName("text")]
        public string? Text { get; set; }
    }

    private sealed class OutcomeDto
    {
        [JsonPropertyName("action")]
        public string? Action { get; set; }

        [JsonPropertyName("platform")]
        public string? Platform { get; set; }

        [JsonPropertyName("ref")]
        public string? Ref { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }

    private sealed class SnapshotDto
    {
        [JsonPropertyName("platform")]
        public string? Platform { get; set; }

        [JsonPropertyName("ref")]
        public string? Ref { get; set; }

        [JsonPropertyName("sha")]
        public string? Sha { get; set; }

        [JsonPropertyName("tag")]
        public string? Tag { get; set; }

        [JsonPropertyName("created_at")]
        public long? CreatedAt { get; set; }
    }
}
