using System.Text;

namespace SpecViewer.Core.Updates;

/// <summary>更新が見つかった出典について、成果物のどこを直すかの一覧を書き出す。</summary>
public static class ChecklistExport
{
    /// <summary>状態の表示名。</summary>
    public static string Label(CheckStatus status) => status switch
    {
        CheckStatus.NotChecked => "未取得",
        CheckStatus.NoUrl => "URL なし",
        CheckStatus.Failed => "取得失敗",
        CheckStatus.UpToDate => "変化なし",
        CheckStatus.NoRecord => "記録なし",
        CheckStatus.DocumentUpdated => "更新あり",
        CheckStatus.BodyChanged => "本文変更",
        CheckStatus.Applied => "反映済み",
        _ => string.Empty,
    };

    /// <summary>更新のあった出典を Markdown のチェックリストにする。</summary>
    public static string BuildMarkdown(UpdateService service, IEnumerable<UpdateTarget> targets)
    {
        var sb = new StringBuilder();
        var now = DateTimeOffset.Now;
        sb.AppendLine("# 出典の更新チェックリスト");
        sb.AppendLine();
        sb.AppendLine($"- 作成日時: {now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- 取得元: MS Learn（各出典の URL）");
        sb.AppendLine($"- 保存先: {service.Store.RootDirectory}");
        sb.AppendLine();

        var flagged = targets
            .Select(t => (Target: t, State: service.Store.State(t.SourceId)))
            .Where(x => x.State is not null
                        && x.State.Status is CheckStatus.DocumentUpdated or CheckStatus.BodyChanged
                            or CheckStatus.NoRecord)
            .OrderBy(x => x.Target.DocCode, StringComparer.Ordinal)
            .ThenBy(x => x.Target.SourceId, StringComparer.Ordinal)
            .ToList();

        if (flagged.Count == 0)
        {
            sb.AppendLine("更新のあった出典・記録の無い出典はありません。");
            return sb.ToString();
        }

        sb.AppendLine($"更新のあった出典: **{flagged.Count} 件**");
        sb.AppendLine();

        foreach (var (target, state) in flagged)
        {
            var rows = service.AffectedRows(target.SourceId);
            var chapters = service.AffectedChapters(target.SourceId);

            var heading = state!.Title.Length > 0 ? state.Title : target.Title;
            sb.AppendLine($"## {target.SourceId}　{heading}");
            sb.AppendLine();
            sb.AppendLine($"- 状態: {Label(state.Status)}");
            sb.AppendLine($"- 記録の更新日: {Format(state.RecordedDate)} → MS Learn: {Format(state.LearnDate)}");
            sb.AppendLine($"- URL: {state.Url}");
            sb.AppendLine($"- 取得日時: {Format(state.CheckedAt, withTime: true)}");
            sb.AppendLine();

            if (chapters.Count > 0)
            {
                sb.AppendLine("### 本文（技術仕様書）で引用している章");
                sb.AppendLine();
                foreach (var (doc, ch) in chapters)
                {
                    sb.AppendLine($"- [ ] {doc.Title}　{ch.Display}");
                }
                sb.AppendLine();
            }

            if (rows.Count > 0)
            {
                sb.AppendLine($"### 根拠にしているパラメータ（{rows.Count} 行）");
                sb.AppendLine();
                sb.AppendLine("| ID | 区分 | 項目 | 確度 |");
                sb.AppendLine("| --- | --- | --- | --- |");
                foreach (var row in rows)
                {
                    var name = row.Values.Count > 1 ? row.Values[1] : string.Empty;
                    sb.AppendLine($"| {row.Id} | {row.GroupCode} | {Escape(name)} | {row.Confidence} |");
                }
                sb.AppendLine();
            }

            if (chapters.Count == 0 && rows.Count == 0)
            {
                sb.AppendLine("この出典を直接引用している箇所は見つかりませんでした。");
                sb.AppendLine();
            }
        }

        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine("反映したら、アプリの「最新情報の取得」画面で該当行を選び「反映済みとして記録」を押すと、");
        sb.AppendLine("次回以降その版までは「反映済み」として扱われます。");
        return sb.ToString();
    }

    /// <summary>一覧をそのまま CSV にする。</summary>
    public static string BuildCsv(UpdateService service, IEnumerable<UpdateTarget> targets)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", new[]
        {
            "出典ID", "文書", "原題", "状態", "記録の更新日", "MSLearnの更新日", "取得日時",
            "影響パラメータ数", "引用章数", "URL", "メモ",
        }.Select(CsvExport.Escape)));

        foreach (var t in targets)
        {
            var s = service.Store.State(t.SourceId);
            var status = s?.Status ?? t.Status;
            var fields = new[]
            {
                t.SourceId,
                t.DocTitle,
                s?.Title is { Length: > 0 } title ? title : t.Title,
                Label(status),
                Format(t.RecordedDate),
                Format(s?.LearnDate),
                Format(s?.CheckedAt, withTime: true),
                service.AffectedRows(t.SourceId).Count.ToString(),
                service.AffectedChapters(t.SourceId).Count.ToString(),
                t.Url ?? string.Empty,
                s?.Error ?? s?.AppliedNote ?? string.Empty,
            };
            sb.AppendLine(string.Join(",", fields.Select(CsvExport.Escape)));
        }
        return sb.ToString();
    }

    private static string Format(DateTimeOffset? value, bool withTime = false) =>
        value is null ? "—" : value.Value.ToLocalTime().ToString(withTime ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd");

    private static string Escape(string value) => value.Replace("|", "\\|");
}
