using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WardogsClicker
{
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(24, 26, 30);
        public static readonly Color Border = Color.FromArgb(55, 58, 66);
        public static readonly Color Green = Color.FromArgb(80, 220, 110);
        public static readonly Color Red = Color.FromArgb(235, 85, 85);
        public static readonly Color Grey = Color.FromArgb(170, 175, 185);
        public static readonly Color Idle = Color.FromArgb(90, 95, 105);
        public static readonly Color Chip = Color.FromArgb(40, 43, 50);
        public static readonly Color Hover = Color.FromArgb(52, 56, 65);
        public static readonly Color Text = Color.White;
        public static readonly Color UpdateBg = Color.FromArgb(30, 58, 40);
        public static readonly Color UpdateBgHover = Color.FromArgb(38, 76, 51);
        public static readonly Color Pink = Color.FromArgb(235, 110, 160);
        public static readonly Color PinkBg = Color.FromArgb(62, 34, 50);
        public static readonly Color PinkBgHover = Color.FromArgb(80, 42, 64);
        public static readonly Color AccentButton = Color.FromArgb(46, 140, 78);
        public static readonly Color AccentButtonHover = Color.FromArgb(56, 162, 92);

        public const string FontName = "Segoe UI";
        public const string FontNameSemibold = "Segoe UI Semibold";
        public const string FontNameSymbol = "Segoe UI Symbol";

        /// <summary>Флаги для TextRenderer: одна строка, без отступов, без «&amp;»-мнемоник.</summary>
        public const TextFormatFlags TextFlags =
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        public static Size Measure(string text, Font font)
        {
            return TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), TextFlags);
        }

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d < 1f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, Color color, RectangleF r, float radius)
        {
            using (GraphicsPath path = RoundedRect(r, radius))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void DrawRounded(Graphics g, Color color, RectangleF r, float radius, float width)
        {
            using (GraphicsPath path = RoundedRect(r, radius))
            using (Pen pen = new Pen(color, width))
            {
                g.DrawPath(pen, path);
            }
        }

        public static void StyleButton(Button b, bool accent)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.BackColor = accent ? AccentButton : Chip;
            b.ForeColor = Text;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = accent ? AccentButton : Border;
            b.FlatAppearance.MouseOverBackColor = accent ? AccentButtonHover : Hover;
            b.FlatAppearance.MouseDownBackColor = accent ? AccentButton : Border;
            b.Cursor = Cursors.Hand;
        }

        /// <summary>Иконка из ресурсов самого exe (её туда кладёт ApplicationIcon).</summary>
        public static Icon LoadAppIcon()
        {
            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) return icon;
            }
            catch
            {
            }
            return (Icon)SystemIcons.Application.Clone();
        }
    }
}
