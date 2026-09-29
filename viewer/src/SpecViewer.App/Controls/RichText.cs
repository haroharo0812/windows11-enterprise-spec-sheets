using System.Drawing;
using System.Windows.Forms;
using SpecViewer.Core;

namespace SpecViewer.App.Controls;

/// <summary>内容の高さを自分で覚える RichTextBox。折り返し後の高さを親が使う。</summary>
internal sealed class AutoHeightRichTextBox : RichTextBox
{
    private int _contentHeight = 20;

    public AutoHeightRichTextBox()
    {
        BorderStyle = BorderStyle.None;
        ReadOnly = true;
        WordWrap = true;
        ScrollBars = RichTextBoxScrollBars.None;
        TabStop = false;
        Font = Theme.Body;
        BackColor = Theme.Surface;
        ForeColor = Theme.Ink;
        ContentsResized += (_, e) => _contentHeight = e.NewRectangle.Height;
        // 読み取り専用でも選択・コピーはできるようにする
        ShortcutsEnabled = true;
        DetectUrls = false;
    }

    /// <summary>折り返し後の内容の高さ（余白込み）。</summary>
    internal int ContentHeight => _contentHeight + 6;

    /// <summary>読み取り専用でもキャレットが点滅しないようにする。</summary>
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        NativeMethods.HideCaret(Handle);
    }
}

/// <summary>Run 列を RichTextBox に流し込む。</summary>
internal static class RichText
{
    /// <summary>段落 1 つを書き込む。</summary>
    public static void SetRuns(RichTextBox box, IEnumerable<Run> runs, Color? baseColor = null, Font? baseFont = null)
    {
        box.Clear();
        AppendRuns(box, runs, baseColor, baseFont);
    }

    /// <summary>現在位置に Run 列を追記する。</summary>
    public static void AppendRuns(RichTextBox box, IEnumerable<Run> runs, Color? baseColor = null, Font? baseFont = null)
    {
        var normal = baseFont ?? Theme.Body;
        var bold = new Font(normal, FontStyle.Bold);
        var ink = baseColor ?? Theme.Ink;

        foreach (var r in runs)
        {
            if (r.IsBreak)
            {
                Append(box, "\n", normal, ink);
                continue;
            }
            if (r.Text.Length == 0) continue;

            if (r.Badge is not null)
            {
                Append(box, r.Text, Theme.SmallBold, Theme.BadgeColor(r.Text));
                continue;
            }

            var font = r.Code
                ? (r.Bold ? Theme.MonoBold : Theme.Mono)
                : (r.Bold ? bold : normal);
            var color = r.Code ? Theme.CodeInk : ink;
            if (r.Href is not null) color = Theme.Accent2;
            Append(box, r.Text, font, color);
        }
    }

    /// <summary>行頭記号つきで 1 行追記する。</summary>
    public static void AppendBullet(RichTextBox box, string mark, IEnumerable<Run> runs, bool first)
    {
        if (!first) Append(box, "\n", Theme.Body, Theme.Ink);
        Append(box, mark + " ", Theme.Body, Theme.InkSub);
        AppendRuns(box, runs);
    }

    /// <summary>書式を指定して文字列を追記する。</summary>
    public static void Append(RichTextBox box, string text, Font font, Color color)
    {
        box.SelectionStart = box.TextLength;
        box.SelectionLength = 0;
        box.SelectionFont = font;
        box.SelectionColor = color;
        box.AppendText(text);
    }
}

internal static class NativeMethods
{
    // LibraryImport は AllowUnsafeBlocks を要求するため、ここでは DllImport を使う
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    internal static extern bool HideCaret(IntPtr hWnd);
}
