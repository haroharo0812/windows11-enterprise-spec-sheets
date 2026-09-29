using System.Drawing;
using SpecViewer.Core;

namespace SpecViewer.App;

/// <summary>HTML 版の成果物と同じ配色・字送りをアプリ側でも使う。</summary>
internal static class Theme
{
    public static readonly Color Ink = ColorTranslator.FromHtml("#16202C");
    public static readonly Color InkSub = ColorTranslator.FromHtml("#44556A");
    public static readonly Color Accent = ColorTranslator.FromHtml("#1F4E79");
    public static readonly Color Accent2 = ColorTranslator.FromHtml("#2B6CB0");
    public static readonly Color Line = ColorTranslator.FromHtml("#D7DEE7");
    public static readonly Color LineSoft = ColorTranslator.FromHtml("#EAEEF3");
    public static readonly Color Surface = Color.White;
    public static readonly Color SurfaceAlt = ColorTranslator.FromHtml("#F5F7FA");
    public static readonly Color GroupRow = ColorTranslator.FromHtml("#DCE6F1");
    public static readonly Color NoteBg = ColorTranslator.FromHtml("#EEF4FB");
    public static readonly Color WarnBg = ColorTranslator.FromHtml("#FFF8E6");
    public static readonly Color WarnBar = ColorTranslator.FromHtml("#E0B95C");
    public static readonly Color CodeInk = ColorTranslator.FromHtml("#1F3864");

    public static readonly Font Body = new("Yu Gothic UI", 9.75f);
    public static readonly Font BodyBold = new("Yu Gothic UI", 9.75f, FontStyle.Bold);
    public static readonly Font Mono = new("Consolas", 9.25f);
    public static readonly Font MonoBold = new("Consolas", 9.25f, FontStyle.Bold);
    public static readonly Font Small = new("Yu Gothic UI", 8.75f);
    public static readonly Font SmallBold = new("Yu Gothic UI", 8.75f, FontStyle.Bold);
    public static readonly Font Chapter = new("Yu Gothic UI", 15f, FontStyle.Bold);
    public static readonly Font Section = new("Yu Gothic UI", 12f, FontStyle.Bold);
    public static readonly Font SubSection = new("Yu Gothic UI", 10.5f, FontStyle.Bold);
    public static readonly Font Title = new("Yu Gothic UI", 20f, FontStyle.Bold);
    public static readonly Font Kpi = new("Yu Gothic UI", 18f, FontStyle.Bold);

    /// <summary>確度バッジの文字色。</summary>
    public static Color BadgeColor(string? label)
    {
        var t = (label ?? string.Empty).Trim().Trim('【', '】');
        if (t.Length == 0) return InkSub;
        return Confidence.Normalize(t) switch
        {
            Confidence.Official => ColorTranslator.FromHtml("#1F6B3B"),
            Confidence.Measured => ColorTranslator.FromHtml("#1C4F7C"),
            Confidence.Estimated => ColorTranslator.FromHtml("#5A3183"),
            Confidence.Unconfirmed => ColorTranslator.FromHtml("#7A5A12"),
            _ => t is "不可" or "非サポート" or "削除" ? ColorTranslator.FromHtml("#8F2B2B")
               : t is "可" ? ColorTranslator.FromHtml("#1F6B3B")
               : InkSub,
        };
    }

    /// <summary>確度セルの背景色（一覧の視認性を上げる）。</summary>
    public static Color ConfidenceBack(string? confidence) => Confidence.Normalize(confidence) switch
    {
        Confidence.Official => ColorTranslator.FromHtml("#E8F5EC"),
        Confidence.Measured => ColorTranslator.FromHtml("#E9F2FB"),
        Confidence.Estimated => ColorTranslator.FromHtml("#F3ECFB"),
        Confidence.Unconfirmed => ColorTranslator.FromHtml("#FFF8E6"),
        _ => Color.White,
    };
}
