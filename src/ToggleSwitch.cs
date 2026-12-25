using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace UrlMonitor
{
    /// <summary>Small owner-drawn on/off switch used by the settings panel.</summary>
    internal sealed class ToggleSwitch : Control
    {
        private bool _checked;

        public ToggleSwitch()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor |
                ControlStyles.Selectable,
                true);

            Size = new Size(50, 26);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value)
                {
                    return;
                }

                _checked = value;
                Invalidate();
                OnCheckedChanged(EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF track = new RectangleF(1f, 2f, Width - 2f, Height - 4f);
            Color trackColor;
            if (!Enabled)
            {
                trackColor = Color.FromArgb(210, 214, 220);
            }
            else if (_checked)
            {
                trackColor = Color.FromArgb(22, 163, 74);
            }
            else
            {
                trackColor = Color.FromArgb(166, 175, 186);
            }

            using (GraphicsPath path = CreateRoundedRectangle(track, track.Height / 2f))
            using (SolidBrush trackBrush = new SolidBrush(trackColor))
            {
                graphics.FillPath(trackBrush, path);
            }

            float knobDiameter = Height - 10f;
            float knobX = _checked ? Width - knobDiameter - 5f : 5f;
            float knobY = (Height - knobDiameter) / 2f;

            using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(28, 0, 0, 0)))
            {
                graphics.FillEllipse(shadowBrush, knobX, knobY + 1f, knobDiameter, knobDiameter);
            }

            using (SolidBrush knobBrush = new SolidBrush(Color.White))
            {
                graphics.FillEllipse(knobBrush, knobX, knobY, knobDiameter, knobDiameter);
            }

            if (Focused && ShowFocusCues)
            {
                Rectangle focusRect = new Rectangle(0, 0, Width - 1, Height - 1);
                ControlPaint.DrawFocusRectangle(graphics, focusRect, Color.Black, BackColor);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            if (Enabled)
            {
                Checked = !Checked;
            }

            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && e.KeyCode == Keys.Space)
            {
                Checked = !Checked;
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        private void OnCheckedChanged(EventArgs e)
        {
            EventHandler handler = CheckedChanged;
            if (handler != null)
            {
                handler(this, e);
            }
        }

        private static GraphicsPath CreateRoundedRectangle(RectangleF rectangle, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float diameter = radius * 2f;
            path.AddArc(rectangle.X, rectangle.Y, diameter, diameter, 180f, 90f);
            path.AddArc(rectangle.Right - diameter, rectangle.Y, diameter, diameter, 270f, 90f);
            path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0f, 90f);
            path.AddArc(rectangle.X, rectangle.Bottom - diameter, diameter, diameter, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }
}
