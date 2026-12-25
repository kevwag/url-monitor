using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace UrlMonitor
{
    /// <summary>
    /// Draws the tray icons at runtime so the application needs no image assets.
    /// Green = online, amber = offline, red = no internet, grey = checking.
    /// </summary>
    internal static class IconFactory
    {
        private const int Size = 32;

        public static Icon Create(IndicatorState state, bool dimmed)
        {
            int alpha = dimmed ? 64 : 255;

            Color fill;
            Color highlight;
            Color edge;
            switch (state)
            {
                case IndicatorState.Online:
                    // Deeper, richer green than the pale v1.0.0 icon.
                    fill = Color.FromArgb(22, 163, 74);       // #16A34A
                    highlight = Color.FromArgb(34, 197, 94);  // #22C55E
                    edge = Color.FromArgb(20, 83, 45);        // #14532D
                    break;
                case IndicatorState.Offline:
                    fill = Color.FromArgb(245, 158, 11);      // amber
                    highlight = Color.FromArgb(251, 191, 36);
                    edge = Color.FromArgb(180, 83, 9);
                    break;
                case IndicatorState.NoInternet:
                    fill = Color.FromArgb(239, 68, 68);       // red
                    highlight = Color.FromArgb(248, 113, 113);
                    edge = Color.FromArgb(185, 28, 28);
                    break;
                default:
                    fill = Color.FromArgb(100, 116, 139);     // slate grey
                    highlight = Color.FromArgb(148, 163, 184);
                    edge = Color.FromArgb(71, 85, 105);
                    break;
            }

            using (Bitmap bitmap = new Bitmap(Size, Size, PixelFormat.Format32bppArgb))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.CompositingQuality = CompositingQuality.HighQuality;

                RectangleF circle = new RectangleF(2f, 2f, Size - 4f, Size - 4f);
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddEllipse(circle);

                    using (LinearGradientBrush fillBrush = new LinearGradientBrush(
                        new PointF(0f, circle.Top),
                        new PointF(0f, circle.Bottom),
                        WithAlpha(highlight, alpha),
                        WithAlpha(fill, alpha)))
                    {
                        graphics.FillPath(fillBrush, path);
                    }

                    // Soft highlight across the top half, clipped to the disc.
                    GraphicsState saved = graphics.Save();
                    graphics.SetClip(path);
                    using (GraphicsPath glowPath = new GraphicsPath())
                    {
                        glowPath.AddEllipse(5f, 3.5f, Size - 10f, 11f);
                        using (LinearGradientBrush glowBrush = new LinearGradientBrush(
                            new PointF(0f, 3.5f),
                            new PointF(0f, 14.5f),
                            Color.FromArgb((int)(alpha * 0.22f), 255, 255, 255),
                            Color.FromArgb(0, 255, 255, 255)))
                        {
                            graphics.FillPath(glowBrush, glowPath);
                        }
                    }
                    graphics.Restore(saved);

                    using (Pen edgePen = new Pen(WithAlpha(edge, alpha), 2f))
                    {
                        graphics.DrawPath(edgePen, path);
                    }
                }

                Color glyph = Color.FromArgb(alpha, 255, 255, 255);
                switch (state)
                {
                    case IndicatorState.Online:
                        DrawCheck(graphics, glyph);
                        break;
                    case IndicatorState.Offline:
                        DrawExclamation(graphics, glyph);
                        break;
                    case IndicatorState.NoInternet:
                        DrawCross(graphics, glyph);
                        break;
                    default:
                        DrawEllipsis(graphics, glyph);
                        break;
                }

                return FromBitmap(bitmap);
            }
        }

        private static void DrawCheck(Graphics graphics, Color color)
        {
            using (Pen pen = new Pen(color, 3.9f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                graphics.DrawLines(pen, new PointF[]
                {
                    new PointF(9.2f, 16.6f),
                    new PointF(13.9f, 21.3f),
                    new PointF(23.0f, 11.5f)
                });
            }
        }

        private static void DrawExclamation(Graphics graphics, Color color)
        {
            using (Pen pen = new Pen(color, 4.2f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                graphics.DrawLine(pen, 16f, 9.2f, 16f, 17.8f);
            }

            using (SolidBrush brush = new SolidBrush(color))
            {
                graphics.FillEllipse(brush, 13.75f, 21.0f, 4.5f, 4.5f);
            }
        }

        private static void DrawCross(Graphics graphics, Color color)
        {
            using (Pen pen = new Pen(color, 4.0f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                graphics.DrawLine(pen, 10.8f, 10.8f, 21.2f, 21.2f);
                graphics.DrawLine(pen, 21.2f, 10.8f, 10.8f, 21.2f);
            }
        }

        private static void DrawEllipsis(Graphics graphics, Color color)
        {
            using (SolidBrush brush = new SolidBrush(color))
            {
                const float diameter = 4.0f;
                graphics.FillEllipse(brush, 8.6f, 14.0f, diameter, diameter);
                graphics.FillEllipse(brush, 14.0f, 14.0f, diameter, diameter);
                graphics.FillEllipse(brush, 19.4f, 14.0f, diameter, diameter);
            }
        }

        private static Color WithAlpha(Color color, int alpha)
        {
            return Color.FromArgb(alpha, color.R, color.G, color.B);
        }

        private static Icon FromBitmap(Bitmap bitmap)
        {
            IntPtr iconHandle = bitmap.GetHicon();
            try
            {
                using (Icon temporary = Icon.FromHandle(iconHandle))
                {
                    return (Icon)temporary.Clone();
                }
            }
            finally
            {
                NativeMethods.DestroyIcon(iconHandle);
            }
        }
    }
}
