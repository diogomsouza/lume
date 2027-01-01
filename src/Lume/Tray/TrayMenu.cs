using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using static Lume.Localization.Localizer;

namespace Lume.Tray;

internal sealed class TrayMenu : ContextMenuStrip
{
    private readonly MenuRenderer darkRenderer;

    internal ToolStripMenuItem OpenItem { get; } = new() { AutoSize = false };

    internal ToolStripMenuItem TemperatureItem { get; } = new() { AutoSize = false, CheckOnClick = true };

    internal ToolStripMenuItem ExitItem { get; } = new() { AutoSize = false };

    internal TrayMenu(Bitmap logo)
    {
        this.darkRenderer = new MenuRenderer(logo, this.OpenItem);
        this.ShowImageMargin = false;
        this.Items.Add(this.OpenItem);
        this.Items.Add(this.TemperatureItem);
        this.Items.Add(new ToolStripSeparator());
        this.Items.Add(this.ExitItem);
        this.UpdateLanguage();
    }

    internal void UpdateLanguage()
    {
        this.OpenItem.Text = T("OpenLume");
        this.TemperatureItem.Text = T("TrayTemperature");
        this.ExitItem.Text = T("Exit");
        this.ApplyStyle();
    }

    protected override void OnOpening(CancelEventArgs e)
    {
        this.ApplyStyle();
        base.OnOpening(e);
    }

    private void ApplyStyle()
    {
        // WinForms sizes the menu and each item's clickable area separately.
        var text = TextRenderer.MeasureText(this.TemperatureItem.Text, this.Font);
        int width = Math.Max(this.LogicalToDeviceUnits(208), text.Width + this.LogicalToDeviceUnits(62));
        int height = Math.Max(this.LogicalToDeviceUnits(44), text.Height + this.LogicalToDeviceUnits(16));
        this.MinimumSize = new Size(width, 0);
        this.OpenItem.Size = this.TemperatureItem.Size = this.ExitItem.Size = new Size(width, height);
        this.ShowCheckMargin = SystemInformation.HighContrast;

        if (this.ShowCheckMargin)
        {
            this.RenderMode = ToolStripRenderMode.System;
            this.BackColor = SystemColors.Menu;
            this.ForeColor = SystemColors.MenuText;
            this.Region = null;

            return;
        }

        this.Renderer = this.darkRenderer;
        this.BackColor = Color.FromArgb(27, 31, 41);
        this.ForeColor = Color.FromArgb(243, 245, 251);
        this.RoundCorners();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);

        if (this.Renderer is MenuRenderer)
        {
            this.RoundCorners();
        }
    }

    private void RoundCorners()
    {
        using var path = new GraphicsPath();

        path.AddRoundedRectangle(this.ClientRectangle, this.LogicalToDeviceUnits(new Size(10, 10)));

        this.Region = new Region(path);
    }

    private sealed class MenuRenderer(Bitmap logo, ToolStripMenuItem openItem) : ToolStripRenderer
    {
        private static readonly Color mint = Color.FromArgb(104, 240, 199);
        private static readonly Color outline = Color.FromArgb(63, 70, 86);

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var bounds = e.ToolStrip.ClientRectangle;
            bounds.Width--;
            bounds.Height--;
            using var pen = new Pen(outline);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.DrawRoundedRectangle(pen, bounds, e.ToolStrip.LogicalToDeviceUnits(new Size(10, 10)));
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int inset = e.ToolStrip!.LogicalToDeviceUnits(12);
            int y = e.Item.Height / 2;
            using var pen = new Pen(outline);

            e.Graphics.DrawLine(pen, inset, y, e.Item.Width - inset, y);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected)
            {
                return;
            }

            using var fill = new SolidBrush(Color.FromArgb(23, 55, 50));
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(Point.Empty, e.Item.Size);

            bounds.Inflate(-e.ToolStrip!.LogicalToDeviceUnits(5), -e.ToolStrip.LogicalToDeviceUnits(2));
            e.Graphics.FillRoundedRectangle(fill, bounds, e.ToolStrip.LogicalToDeviceUnits(new Size(7, 7)));
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var menu = e.ToolStrip!;
            int size = menu.LogicalToDeviceUnits(20);
            int x = menu.LogicalToDeviceUnits(16);
            int y = (e.Item.Height - size) / 2;
            var graphics = e.Graphics;
            e.TextColor = e.Item.Selected ? mint : menu.ForeColor;

            if (e.Item == openItem)
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(logo, new Rectangle(x, y, size, size));
            }
            else if (e.Item is ToolStripMenuItem { CheckOnClick: true } option)
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var color = option.Checked ? mint : Color.FromArgb(132, 136, 146);
                using var check = new Pen(color, size * (option.Checked ? 0.1f : 0.075f))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };

                graphics.DrawLines(check, new PointF[]
                {
                    new(x + size * 0.14f, y + size * 0.5f),
                    new(x + size * 0.39f, y + size * 0.75f),
                    new(x + size * 0.86f, y + size * 0.25f)
                });
            }
            else
            {
                using var pen = new Pen(e.TextColor, size * 0.08f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.DrawArc(pen, x + size * 0.14f, y + size * 0.18f, size * 0.72f, size * 0.72f, -55, 290);
                graphics.DrawLine(pen, x + size * 0.5f, y + size * 0.08f, x + size * 0.5f, y + size * 0.48f);
            }

            int left = x + size + menu.LogicalToDeviceUnits(10);
            e.TextRectangle = new Rectangle(left, 0, e.Item.Width - left - x, e.Item.Height);
            base.OnRenderItemText(e);
        }
    }
}
