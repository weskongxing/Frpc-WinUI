using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace FrpcWinUI;

internal sealed class TrayRenderer(bool dark) : ToolStripProfessionalRenderer
{
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(dark ? Color.FromArgb(72, 72, 72) : Color.Gainsboro);
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var rect = new Rectangle(1, 1, e.Item.Width - 2, e.Item.Height - 2);
        if (e.Item.Selected)
        {
            using var fill = new SolidBrush(dark ? Color.FromArgb(64, 64, 64) : Color.FromArgb(230, 230, 230));
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillRoundedRectangle(fill, rect, new Size(6, 6));
        }
        using var icon = new Font(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 12);
        TextRenderer.DrawText(e.Graphics, e.Item.AccessibleDescription, icon, new Rectangle(6, 0, 30, e.Item.Height), e.Item.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, new Rectangle(42, 0, e.Item.Width - 48, e.Item.Height), e.Item.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}
