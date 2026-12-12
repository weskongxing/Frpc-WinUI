using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace FrpcWinUI;

internal sealed class TrayMenu : ContextMenuStrip
{
    int ScalePx(int value) => LogicalToDeviceUnits(value);
    public void ApplyStyle(bool dark)
    {
        SuspendLayout();
        MinimumSize = new(ScalePx(152), 0);
        foreach (ToolStripItem item in Items)
        {
            item.AutoSize = false;
            item.Size = new(ScalePx(152), ScalePx(item is ToolStripSeparator ? 5 : 24));
        }
        Renderer = new TrayRenderer(dark);
        ResumeLayout(true);
        RoundCorners();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        RoundCorners();
    }

    void RoundCorners()
    {
        if (Width < 24 || Height < 24) return;
        using var path = new GraphicsPath();
        var radius = ScalePx(8);
        path.AddRoundedRectangle(ClientRectangle, new Size(radius * 2, radius * 2));
        Region = new Region(path);
    }
}

internal sealed class TrayRenderer(bool dark) : ToolStripProfessionalRenderer
{
    static int Px(ToolStripItem item, int n) => item.Owner?.LogicalToDeviceUnits(n) ?? n;
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        => e.Graphics.Clear(e.ToolStrip.BackColor);

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(dark ? Color.FromArgb(67, 67, 67) : Color.FromArgb(209, 209, 209));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int radius = e.ToolStrip.LogicalToDeviceUnits(8);
        e.Graphics.DrawRoundedRectangle(pen, new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), new Size(radius * 2, radius * 2));
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(dark ? Color.FromArgb(51, 51, 51) : Color.FromArgb(222, 222, 222));
        int y = e.Item.Height / 2;
        int inset = Px(e.Item, 3);
        e.Graphics.DrawLine(pen, inset, y, e.Item.Width - inset, y);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        int pad = Px(e.Item, 2), radius = Px(e.Item, 4);
        var rect = new Rectangle(Px(e.Item, 5), pad, e.Item.Width - Px(e.Item, 10), e.Item.Height - 2 * pad);
        using var fill = new SolidBrush(dark ? Color.FromArgb(43, 43, 43) : Color.FromArgb(235, 235, 235));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillRoundedRectangle(fill, rect, new Size(radius * 2, radius * 2));
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        int left = Px(e.Item, 30);
        TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, new Rectangle(left, 0, e.Item.Width - left - Px(e.Item, 6), e.Item.Height),
            e.Item.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}
