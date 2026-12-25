using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace UrlMonitor
{
    /// <summary>
    /// The tabbed settings panel: Monitor, Logging and About.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private static readonly Color AccentGreen = Color.FromArgb(22, 163, 74);
        private static readonly Color AccentGreenDark = Color.FromArgb(21, 145, 66);
        private static readonly Color AccentGreenPressed = Color.FromArgb(20, 128, 61);

        private readonly TabControl _tabs;
        private readonly TabPage _monitorPage;
        private readonly TabPage _loggingPage;
        private readonly TabPage _aboutPage;
        private readonly TextBox _targetBox;
        private readonly RadioButton _fullRadio;
        private readonly RadioButton _reachableRadio;
        private readonly ToggleSwitch _loggingToggle;
        private readonly Label _loggingStateLabel;
        private readonly TextBox _logPathBox;
        private readonly Button _changeStateButton;
        private readonly Button _verboseButton;
        private readonly Label _modeDescriptionLabel;

        private LogMode _selectedLogMode;
        private AppSettings _result;

        public SettingsForm(AppSettings current)
        {
            AppSettings settings = current ?? AppSettings.CreateDefault(SettingsStore.GetDefaultLogFilePath());

            Text = AppInfo.ProductName + " - Settings";
            Font = new Font("Segoe UI", 9.5f);
            ClientSize = new Size(600, 482);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = SystemColors.Control;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception)
            {
                // The default window icon is fine if the executable icon cannot be read.
            }

            _tabs = new TabControl();
            _tabs.Location = new Point(12, 12);
            _tabs.Size = new Size(576, 414);
            _tabs.Padding = new Point(18, 6);

            _monitorPage = CreatePage("Monitor");
            _loggingPage = CreatePage("Logging");
            _aboutPage = CreatePage("About");

            _tabs.TabPages.Add(_monitorPage);
            _tabs.TabPages.Add(_loggingPage);
            _tabs.TabPages.Add(_aboutPage);

            // ----- Monitor tab -----
            Label targetLabel = new Label();
            targetLabel.Text = "URL or IP address:";
            targetLabel.AutoSize = true;
            targetLabel.Location = new Point(24, 22);

            _targetBox = new TextBox();
            _targetBox.Text = settings.Target ?? string.Empty;
            _targetBox.Location = new Point(24, 46);
            _targetBox.Width = 528;
            _targetBox.MaxLength = 2048;
            _targetBox.Font = new Font("Segoe UI", 10.5f);

            Label targetHint = new Label();
            targetHint.Text = "Examples: www.google.com, https://example.com/status, 192.168.1.10";
            targetHint.ForeColor = SystemColors.GrayText;
            targetHint.AutoSize = true;
            targetHint.Location = new Point(24, 82);

            GroupBox typeGroup = new GroupBox();
            typeGroup.Text = "Monitoring type";
            typeGroup.Location = new Point(20, 118);
            typeGroup.Size = new Size(528, 192);

            _fullRadio = new RadioButton();
            _fullRadio.Text = "Full";
            _fullRadio.AutoSize = true;
            _fullRadio.Location = new Point(18, 30);

            Label fullDescription = new Label();
            fullDescription.Text = "Check the full URL and require a healthy HTTP response (200-399).";
            fullDescription.ForeColor = SystemColors.GrayText;
            fullDescription.Location = new Point(40, 54);
            fullDescription.Size = new Size(468, 22);
            fullDescription.Cursor = Cursors.Hand;
            fullDescription.Click += delegate { _fullRadio.Checked = true; };

            _reachableRadio = new RadioButton();
            _reachableRadio.Text = "Reachable";
            _reachableRadio.AutoSize = true;
            _reachableRadio.Location = new Point(18, 92);

            Label reachableDescription = new Label();
            reachableDescription.Text = "Online if the host or IP answers a ping, or the URL returns any HTTP response.";
            reachableDescription.ForeColor = SystemColors.GrayText;
            reachableDescription.Location = new Point(40, 116);
            reachableDescription.Size = new Size(468, 38);
            reachableDescription.Cursor = Cursors.Hand;
            reachableDescription.Click += delegate { _reachableRadio.Checked = true; };

            typeGroup.Controls.Add(_fullRadio);
            typeGroup.Controls.Add(fullDescription);
            typeGroup.Controls.Add(_reachableRadio);
            typeGroup.Controls.Add(reachableDescription);

            if (settings.MonitorMode == MonitorMode.Reachable)
            {
                _reachableRadio.Checked = true;
            }
            else
            {
                _fullRadio.Checked = true;
            }

            Label monitorFootnote = new Label();
            monitorFootnote.Text = "Checks run every 15 seconds. The tray icon shows the latest status.";
            monitorFootnote.ForeColor = SystemColors.GrayText;
            monitorFootnote.AutoSize = true;
            monitorFootnote.Location = new Point(24, 326);

            _monitorPage.Controls.Add(targetLabel);
            _monitorPage.Controls.Add(_targetBox);
            _monitorPage.Controls.Add(targetHint);
            _monitorPage.Controls.Add(typeGroup);
            _monitorPage.Controls.Add(monitorFootnote);

            // ----- Logging tab -----
            _loggingToggle = new ToggleSwitch();
            _loggingToggle.Location = new Point(24, 22);
            _loggingToggle.Checked = settings.LoggingEnabled;
            _loggingToggle.AccessibleName = "Enable logging";
            _loggingToggle.CheckedChanged += delegate { UpdateLoggingStateLabel(); };

            Label enableLoggingLabel = new Label();
            enableLoggingLabel.Text = "Enable logging";
            enableLoggingLabel.Font = new Font("Segoe UI", 10f);
            enableLoggingLabel.AutoSize = true;
            enableLoggingLabel.Location = new Point(86, 26);
            enableLoggingLabel.Cursor = Cursors.Hand;
            enableLoggingLabel.Click += delegate { _loggingToggle.Checked = !_loggingToggle.Checked; };

            _loggingStateLabel = new Label();
            _loggingStateLabel.AutoSize = true;
            _loggingStateLabel.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _loggingStateLabel.Location = new Point(198, 27);

            Label loggingDescription = new Label();
            loggingDescription.Text = "Write a record of URL Monitor's checks and status changes to a log file.";
            loggingDescription.ForeColor = SystemColors.GrayText;
            loggingDescription.AutoSize = true;
            loggingDescription.Location = new Point(24, 55);

            GroupBox fileGroup = new GroupBox();
            fileGroup.Text = "Log file location";
            fileGroup.Location = new Point(20, 88);
            fileGroup.Size = new Size(528, 98);

            Label logPathLabel = new Label();
            logPathLabel.Text = "Log file:";
            logPathLabel.AutoSize = true;
            logPathLabel.Location = new Point(16, 24);

            _logPathBox = new TextBox();
            _logPathBox.Text = settings.LogFilePath ?? string.Empty;
            _logPathBox.Location = new Point(16, 47);
            _logPathBox.Width = 396;
            _logPathBox.MaxLength = 1024;

            Button browseButton = new Button();
            browseButton.Text = "Browse...";
            browseButton.Location = new Point(420, 45);
            browseButton.Size = new Size(92, 28);
            browseButton.Click += OnBrowseClick;

            fileGroup.Controls.Add(logPathLabel);
            fileGroup.Controls.Add(_logPathBox);
            fileGroup.Controls.Add(browseButton);

            GroupBox detailGroup = new GroupBox();
            detailGroup.Text = "What to log";
            detailGroup.Location = new Point(20, 198);
            detailGroup.Size = new Size(528, 140);

            Label modeLabel = new Label();
            modeLabel.Text = "Logging level:";
            modeLabel.AutoSize = true;
            modeLabel.Location = new Point(16, 23);

            Panel modePanel = new Panel();
            modePanel.Location = new Point(16, 46);
            modePanel.Size = new Size(288, 36);
            modePanel.BackColor = Color.FromArgb(203, 213, 225);

            _changeStateButton = CreateModeButton("Change State", new Point(1, 1));
            _changeStateButton.Click += delegate
            {
                _selectedLogMode = LogMode.ChangeState;
                UpdateLogModeButtons();
            };

            _verboseButton = CreateModeButton("Verbose", new Point(144, 1));
            _verboseButton.Click += delegate
            {
                _selectedLogMode = LogMode.Verbose;
                UpdateLogModeButtons();
            };

            modePanel.Controls.Add(_changeStateButton);
            modePanel.Controls.Add(_verboseButton);

            _modeDescriptionLabel = new Label();
            _modeDescriptionLabel.ForeColor = SystemColors.GrayText;
            _modeDescriptionLabel.Location = new Point(16, 94);
            _modeDescriptionLabel.Size = new Size(496, 38);

            detailGroup.Controls.Add(modeLabel);
            detailGroup.Controls.Add(modePanel);
            detailGroup.Controls.Add(_modeDescriptionLabel);

            Label loggingFootnote = new Label();
            loggingFootnote.Text = "Entries are appended to the log file; existing entries are kept.";
            loggingFootnote.ForeColor = SystemColors.GrayText;
            loggingFootnote.AutoSize = true;
            loggingFootnote.Location = new Point(24, 348);

            _loggingPage.Controls.Add(_loggingToggle);
            _loggingPage.Controls.Add(enableLoggingLabel);
            _loggingPage.Controls.Add(_loggingStateLabel);
            _loggingPage.Controls.Add(loggingDescription);
            _loggingPage.Controls.Add(fileGroup);
            _loggingPage.Controls.Add(detailGroup);
            _loggingPage.Controls.Add(loggingFootnote);

            _selectedLogMode = settings.LogMode;
            UpdateLoggingStateLabel();
            UpdateLogModeButtons();

            // ----- About tab -----
            TableLayoutPanel aboutLayout = new TableLayoutPanel();
            aboutLayout.Dock = DockStyle.Fill;
            aboutLayout.ColumnCount = 1;
            aboutLayout.RowCount = 6;
            aboutLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 29f));
            aboutLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));
            aboutLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
            aboutLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
            aboutLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
            aboutLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 29f));

            aboutLayout.Controls.Add(CreateAboutLabel("\"" + AppInfo.ProductName + "\"", 16f, FontStyle.Bold), 0, 1);
            aboutLayout.Controls.Add(CreateAboutLabel("\"v" + AppInfo.Version + "\"", 10f, FontStyle.Regular), 0, 2);
            aboutLayout.Controls.Add(CreateAboutLabel("\"By " + AppInfo.Author + "\"", 10f, FontStyle.Regular), 0, 3);
            aboutLayout.Controls.Add(CreateAboutLabel("\"" + AppInfo.Website + "\"", 10f, FontStyle.Regular), 0, 4);

            _aboutPage.Controls.Add(aboutLayout);

            // ----- Dialog buttons -----
            Button okButton = new Button();
            okButton.Text = "OK";
            okButton.Location = new Point(404, 440);
            okButton.Size = new Size(84, 30);
            okButton.Click += OnOkClick;

            Button cancelButton = new Button();
            cancelButton.Text = "Cancel";
            cancelButton.Location = new Point(496, 440);
            cancelButton.Size = new Size(84, 30);
            cancelButton.DialogResult = DialogResult.Cancel;

            AcceptButton = okButton;
            CancelButton = cancelButton;

            Controls.Add(_tabs);
            Controls.Add(okButton);
            Controls.Add(cancelButton);
        }

        /// <summary>The validated settings produced when the user clicks OK.</summary>
        public AppSettings ResultSettings
        {
            get { return _result; }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _targetBox.Focus();
            _targetBox.SelectAll();
        }

        private static TabPage CreatePage(string title)
        {
            TabPage page = new TabPage(title);
            page.BackColor = Color.White;
            page.UseVisualStyleBackColor = false;
            return page;
        }

        private static Button CreateModeButton(string text, Point location)
        {
            Button button = new Button();
            button.Text = text;
            button.Location = location;
            button.Size = new Size(142, 34);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.UseVisualStyleBackColor = false;
            button.TabStop = true;
            return button;
        }

        private static Label CreateAboutLabel(string text, float size, FontStyle style)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = new Font("Segoe UI", size, style);
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleCenter;
            label.AutoSize = false;
            label.Margin = new Padding(0);
            return label;
        }

        private void UpdateLoggingStateLabel()
        {
            if (_loggingToggle.Checked)
            {
                _loggingStateLabel.Text = "On";
                _loggingStateLabel.ForeColor = Color.FromArgb(21, 128, 61);
            }
            else
            {
                _loggingStateLabel.Text = "Off";
                _loggingStateLabel.ForeColor = SystemColors.GrayText;
            }
        }

        private void UpdateLogModeButtons()
        {
            bool changeState = _selectedLogMode == LogMode.ChangeState;
            StyleModeButton(_changeStateButton, changeState);
            StyleModeButton(_verboseButton, !changeState);

            if (changeState)
            {
                _modeDescriptionLabel.Text = "Only state changes are recorded, such as Online to Offline or a complete internet outage.";
            }
            else
            {
                _modeDescriptionLabel.Text = "Every check is recorded, including its result and how long it took.";
            }
        }

        private static void StyleModeButton(Button button, bool selected)
        {
            if (selected)
            {
                button.BackColor = AccentGreen;
                button.ForeColor = Color.White;
                button.FlatAppearance.MouseOverBackColor = AccentGreenDark;
                button.FlatAppearance.MouseDownBackColor = AccentGreenPressed;
            }
            else
            {
                button.BackColor = Color.FromArgb(241, 245, 249);
                button.ForeColor = Color.FromArgb(51, 65, 85);
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(203, 213, 225);
            }

            button.Invalidate();
        }

        private void OnBrowseClick(object sender, EventArgs e)
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Choose log file location";
                dialog.Filter = "Log files (*.log)|*.log|All files (*.*)|*.*";
                dialog.FilterIndex = 1;
                dialog.OverwritePrompt = false;
                dialog.CheckFileExists = false;
                dialog.CheckPathExists = true;
                dialog.RestoreDirectory = true;

                string current = _logPathBox.Text.Trim();
                string directory = null;
                string fileName = null;
                if (current.Length > 0)
                {
                    try
                    {
                        string fullPath = Path.GetFullPath(current);
                        directory = Path.GetDirectoryName(fullPath);
                        fileName = Path.GetFileName(fullPath);
                    }
                    catch (Exception)
                    {
                        directory = null;
                        fileName = null;
                    }
                }

                if (string.IsNullOrEmpty(directory))
                {
                    directory = SettingsStore.GetSettingsDirectory();
                }

                if (!Directory.Exists(directory))
                {
                    try
                    {
                        Directory.CreateDirectory(directory);
                    }
                    catch (Exception)
                    {
                    }
                }

                if (Directory.Exists(directory))
                {
                    dialog.InitialDirectory = directory;
                }

                if (!string.IsNullOrEmpty(fileName))
                {
                    dialog.FileName = fileName;
                }

                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _logPathBox.Text = dialog.FileName;
                }
            }
        }

        private void OnOkClick(object sender, EventArgs e)
        {
            string targetText = _targetBox.Text.Trim();
            MonitorMode mode = _fullRadio.Checked ? MonitorMode.Full : MonitorMode.Reachable;

            MonitorTarget parsedTarget;
            string targetError;
            if (!MonitorTarget.TryParse(targetText, mode, out parsedTarget, out targetError))
            {
                MessageBox.Show(this, targetError, AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _tabs.SelectedTab = _monitorPage;
                _targetBox.Focus();
                _targetBox.SelectAll();
                return;
            }

            string logPath;
            string logError;
            if (!FileLogger.ValidateLogFilePath(_logPathBox.Text, _loggingToggle.Checked, out logPath, out logError))
            {
                MessageBox.Show(this, logError, AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _tabs.SelectedTab = _loggingPage;
                _logPathBox.Focus();
                _logPathBox.SelectAll();
                return;
            }

            _result = new AppSettings
            {
                Target = targetText,
                MonitorMode = mode,
                LoggingEnabled = _loggingToggle.Checked,
                LogFilePath = logPath,
                LogMode = _selectedLogMode
            };

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
