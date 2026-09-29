using System.Drawing;
using System.Windows.Forms;
using SpecViewer.Core;

namespace SpecViewer.App.Controls;

/// <summary>本文中の表を DataGridView に組み立てる。</summary>
internal static class TableGridFactory
{
    /// <summary>表ブロックから読み取り専用のグリッドを作る。</summary>
    public static DataGridView Create(TableBlock t)
    {
        var grid = NewGrid();
        var headers = ExpandHeader(t);
        var count = Math.Max(headers.Count, t.Body.Count > 0 ? t.Body.Max(r => r.Cells.Sum(c => c.Span)) : 0);
        if (count == 0) count = 1;

        for (var i = 0; i < count; i++)
        {
            var col = new DataGridViewTextBoxColumn
            {
                HeaderText = i < headers.Count ? headers[i] : string.Empty,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                FillWeight = Weight(t, i, count),
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            };
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.Columns.Add(col);
        }

        foreach (var row in t.Body)
        {
            var values = new string[count];
            var col = 0;
            foreach (var cell in row.Cells)
            {
                if (col >= count) break;
                values[col] = cell.Text;
                col += Math.Max(1, cell.Span);
            }
            var index = grid.Rows.Add(values);
            var r = grid.Rows[index];

            if (row.IsGroup)
            {
                r.DefaultCellStyle.BackColor = Theme.GroupRow;
                r.DefaultCellStyle.ForeColor = Theme.Accent;
                r.DefaultCellStyle.Font = Theme.BodyBold;
                continue;
            }

            for (var i = 0; i < row.Cells.Count && i < count; i++)
            {
                var cell = row.Cells[i];
                var c = r.Cells[i];
                if (cell.Mono) c.Style.Font = Theme.Mono;
                if (cell.Numeric) c.Style.Alignment = DataGridViewContentAlignment.MiddleRight;

                // セルがバッジだけなら色を付けて確度が一目で分かるようにする
                var only = cell.Runs.Where(x => !x.IsBreak && x.Text.Length > 0).ToArray();
                if (only.Length == 1 && only[0].Badge is not null)
                {
                    c.Style.ForeColor = Theme.BadgeColor(only[0].Text);
                    c.Style.Font = Theme.SmallBold;
                    c.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
                }
            }
        }

        return grid;
    }

    /// <summary>行の高さを足し合わせて必要な高さを出す。</summary>
    public static int MeasureHeight(DataGridView grid)
    {
        if (grid.Columns.Count == 0) return 40;
        // 親が SuspendLayout 中だと列幅の再計算が遅れるので、先に確定させてから行を測る
        grid.PerformLayout();
        grid.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCells);
        var h = grid.ColumnHeadersHeight + 2;
        foreach (DataGridViewRow r in grid.Rows) h += r.Height;
        return Math.Max(48, h);
    }

    /// <summary>一覧画面でも使う共通の見た目。</summary>
    public static DataGridView NewGrid()
    {
        var grid = new DataGridView
        {
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            BackgroundColor = Theme.Surface,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Theme.LineSoft,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
            ScrollBars = ScrollBars.None,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            Font = Theme.Small,
            StandardTab = true,
            MultiSelect = true,
        };
        grid.DefaultCellStyle.Font = Theme.Small;
        grid.DefaultCellStyle.ForeColor = Theme.Ink;
        grid.DefaultCellStyle.BackColor = Theme.Surface;
        grid.DefaultCellStyle.SelectionBackColor = ColorTranslator.FromHtml("#CFE0F3");
        grid.DefaultCellStyle.SelectionForeColor = Theme.Ink;
        grid.DefaultCellStyle.Padding = new Padding(4, 3, 4, 3);
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Accent;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        grid.ColumnHeadersDefaultCellStyle.Font = Theme.SmallBold;
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Accent;
        grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(3, 3, 3, 3);
        return grid;
    }

    private static List<string> ExpandHeader(TableBlock t)
    {
        var list = new List<string>();
        if (t.Header.Count == 0) return list;
        foreach (var c in t.Header[^1])
        {
            for (var i = 0; i < Math.Max(1, c.Span); i++) list.Add(c.Text);
        }
        return list;
    }

    private static float Weight(TableBlock t, int index, int count)
    {
        // HTML 側の px 指定を比率に写す。指定が無い列は残りを等分する。
        var widths = t.ColumnWidths;
        if (widths.Count != count) return 100f / count;

        var known = widths.Where(w => w is > 0).Sum(w => w!.Value);
        var unknown = widths.Count(w => w is null or <= 0);
        var total = known + Math.Max(unknown, 0) * Math.Max(known / Math.Max(widths.Count - unknown, 1), 120);
        var w0 = widths[index];
        var value = w0 is > 0 ? w0.Value : Math.Max(known / Math.Max(widths.Count - unknown, 1), 120);
        return Math.Max(4f, value * 100f / Math.Max(total, 1));
    }
}
