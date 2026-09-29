using System.Drawing;
using System.Windows.Forms;
using SpecViewer.App.Controls;
using SpecViewer.Core;

namespace SpecViewer.App.Views;

/// <summary>技術仕様書・出典一覧表の本文を章単位で表示する画面。</summary>
internal sealed class DocumentView : UserControl
{
    private readonly DocumentPanel _body = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _sections = new();
    private readonly Button _prev = new();
    private readonly Button _next = new();
    private readonly Label _position = new();

    private SpecDocument? _doc;
    private int _index = -1;
    private bool _loading;

    /// <summary>表示中の章が変わったときに発火する（文書コード, 章番号）。</summary>
    internal event Action<string, int>? ChapterChanged;

    /// <summary>状況メッセージ。</summary>
    internal event Action<string>? StatusChanged;

    public DocumentView()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Surface;

        var bar = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Theme.SurfaceAlt };
        bar.Paint += (s, e) =>
        {
            using var pen = new Pen(Theme.Line);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        _prev.Text = "◀ 前の章";
        _prev.SetBounds(10, 6, 86, 26);
        _prev.Font = Theme.Small;
        _prev.Click += (_, _) => GoToRelative(-1);

        _next.Text = "次の章 ▶";
        _next.SetBounds(100, 6, 86, 26);
        _next.Font = Theme.Small;
        _next.Click += (_, _) => GoToRelative(+1);

        var caption = new Label
        {
            Text = "章内の節へ移動",
            Left = 200,
            Top = 6,
            Width = 96,
            Height = 26,
            Font = Theme.SmallBold,
            ForeColor = Theme.InkSub,
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _sections.DropDownStyle = ComboBoxStyle.DropDownList;
        _sections.SetBounds(298, 7, 380, 24);
        _sections.Font = Theme.Body;
        _sections.SelectedIndexChanged += (_, _) => ScrollToSection();

        _position.SetBounds(694, 6, 320, 26);
        _position.Font = Theme.Small;
        _position.ForeColor = Theme.InkSub;
        _position.TextAlign = ContentAlignment.MiddleLeft;

        bar.Controls.AddRange([_prev, _next, caption, _sections, _position]);

        Controls.Add(_body);
        Controls.Add(bar);
    }

    /// <summary>章を表示する。</summary>
    internal void ShowChapter(SpecDocument doc, int index)
    {
        if (doc.Chapters.Count == 0) return;
        _doc = doc;
        _index = Math.Clamp(index, 0, doc.Chapters.Count - 1);
        var ch = doc.Chapters[_index];

        _body.SetBlocks(ch.Blocks, ch.Display, doc.Title);

        _loading = true;
        _sections.Items.Clear();
        _sections.Items.Add("（先頭）");
        foreach (var h in ch.Sections) _sections.Items.Add(h.Text);
        _sections.SelectedIndex = 0;
        _sections.Enabled = _sections.Items.Count > 1;
        _loading = false;

        _prev.Enabled = _index > 0;
        _next.Enabled = _index < doc.Chapters.Count - 1;
        _position.Text = $"{_index + 1} / {doc.Chapters.Count} 章　表 {ch.Tables.Count} 点";

        ChapterChanged?.Invoke(doc.Code, _index);
        StatusChanged?.Invoke($"{doc.Title}　{ch.Display}");
    }

    /// <summary>文書全体の先頭（第 1 章）を表示する。</summary>
    internal void ShowDocument(SpecDocument doc) => ShowChapter(doc, 0);

    private void GoToRelative(int delta)
    {
        if (_doc is null) return;
        var next = _index + delta;
        if (next < 0 || next >= _doc.Chapters.Count) return;
        ShowChapter(_doc, next);
    }

    private void ScrollToSection()
    {
        if (_loading || _doc is null || _index < 0) return;
        var pick = _sections.SelectedIndex;
        if (pick <= 0)
        {
            _body.ScrollToTop();
            return;
        }
        var sections = _doc.Chapters[_index].Sections;
        if (pick - 1 >= sections.Count) return;
        var target = sections[pick - 1];
        StatusChanged?.Invoke(_body.ScrollToHeading(target)
            ? $"{target.Text} へ移動しました。"
            : $"{target.Text} の位置が見つかりませんでした。");
    }
}
