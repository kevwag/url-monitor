using System;
using System.Drawing;
using System.Windows.Forms;

namespace UrlMonitor
{
    /// <summary>
    /// Small modal dialog used to choose the URL that should be monitored.
    /// </summary>
    internal sealed class UrlDialog : Form
    {
        private readonly TextBox _urlBox;
        private string _normalizedUrl;

        public UrlDialog(string initialUrl)
        {
            Text = "URL Monitor - Set URL";
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(470, 158);
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = true;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception)
            {
                // The default window icon is fine if the executable icon cannot be read.
            }

            Label prompt = new Label();
            prompt.Text = "Enter the URL to monitor:";
            prompt.AutoSize = true;
            prompt.Location = new Point(18, 18);

            _urlBox = new TextBox();
            _urlBox.Text = initialUrl ?? string.Empty;
            _urlBox.Location = new Point(18, 44);
            _urlBox.Width = 434;
            _urlBox.MaxLength = 2048;

            Label hint = new Label();
            hint.Text = "Use a full web address. If you leave out the scheme, https:// is added.";
            hint.ForeColor = SystemColors.GrayText;
            hint.AutoSize = true;
            hint.Location = new Point(18, 76);

            Button okButton = new Button();
            okButton.Text = "OK";
            okButton.Location = new Point(278, 112);
            okButton.Size = new Size(84, 30);
            okButton.Click += OnOkClick;

            Button cancelButton = new Button();
            cancelButton.Text = "Cancel";
            cancelButton.Location = new Point(368, 112);
            cancelButton.Size = new Size(84, 30);
            cancelButton.DialogResult = DialogResult.Cancel;

            AcceptButton = okButton;
            CancelButton = cancelButton;

            Controls.Add(prompt);
            Controls.Add(_urlBox);
            Controls.Add(hint);
            Controls.Add(okButton);
            Controls.Add(cancelButton);
        }

        public string Url
        {
            get { return _normalizedUrl; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _urlBox.Focus();
            _urlBox.SelectAll();
        }

        private void OnOkClick(object sender, EventArgs e)
        {
            string normalized;
            if (!UrlHelper.TryNormalize(_urlBox.Text, out normalized))
            {
                MessageBox.Show(
                    this,
                    "Enter a valid http:// or https:// address, for example https://example.com.",
                    "Invalid URL",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                _urlBox.Focus();
                _urlBox.SelectAll();
                return;
            }

            _normalizedUrl = normalized;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
