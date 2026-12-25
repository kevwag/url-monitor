using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UrlMonitor
{
    /// <summary>
    /// Owns the tray icon, its context menu, the monitoring loop, logging and settings.
    /// All members are used on the WinForms UI thread unless noted otherwise.
    /// </summary>
    internal sealed class UrlMonitorContext : ApplicationContext
    {
        private const string AppTitle = AppInfo.ProductName;
        private const int MaxTooltipLength = 63;      // NotifyIcon.Text limit on .NET Framework
        private const int MaxBalloonLength = 250;
        private const int PollIntervalMs = 15000;
        private const int BlinkIntervalMs = 500;

        private readonly SynchronizationContext _ui;
        private readonly NotifyIcon _trayIcon;
        private readonly ContextMenuStrip _menu;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly System.Windows.Forms.Timer _blinkTimer;
        private readonly UrlChecker _checker;
        private readonly FileLogger _logger;
        private readonly Icon _onlineIcon;
        private readonly Icon _offlineIcon;
        private readonly Icon _redIcon;
        private readonly Icon _redDimIcon;
        private readonly Icon _checkingIcon;
        private readonly bool _firstRun;

        private AppSettings _settings;
        private MonitorTarget _runtimeTarget;
        private string _targetDisplay;
        private IndicatorState _state = IndicatorState.Checking;
        private bool _hasResult;
        private DateTime _lastChecked = DateTime.MinValue;
        private int _generation;
        private CancellationTokenSource _checkCts;
        private bool _blinkOn;
        private bool _exiting;
        private bool _cleanedUp;

        public UrlMonitorContext()
        {
            // A WinForms synchronization context lets background checks marshal results
            // back to the UI thread even though there is no visible main form.
            _ui = new WindowsFormsSynchronizationContext();

            bool migratedFromLegacy;
            AppSettings loaded = SettingsStore.Load(out migratedFromLegacy);
            _firstRun = loaded == null;

            if (_firstRun)
            {
                _settings = AppSettings.CreateDefault(SettingsStore.GetDefaultLogFilePath());
            }
            else
            {
                _settings = loaded;
                if (migratedFromLegacy)
                {
                    try
                    {
                        SettingsStore.Save(_settings);
                    }
                    catch (Exception)
                    {
                        // The in-memory migration still works; the next launch will retry.
                    }
                }
            }

            _targetDisplay = _settings.Target;

            _onlineIcon = IconFactory.Create(IndicatorState.Online, false);
            _offlineIcon = IconFactory.Create(IndicatorState.Offline, false);
            _redIcon = IconFactory.Create(IndicatorState.NoInternet, false);
            _redDimIcon = IconFactory.Create(IndicatorState.NoInternet, true);
            _checkingIcon = IconFactory.Create(IndicatorState.Checking, false);

            _checker = new UrlChecker();
            _logger = new FileLogger();
            _logger.WriteFailed += OnLoggerWriteFailed;

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("Settings...");
            settingsItem.Click += OnSettingsClick;

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += OnExitClick;

            _menu = new ContextMenuStrip();
            _menu.Items.Add(settingsItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon();
            _trayIcon.ContextMenuStrip = _menu;
            _trayIcon.Icon = _checkingIcon;
            _trayIcon.Text = BuildTooltip();
            _trayIcon.Visible = true;
            _trayIcon.MouseClick += OnTrayMouseClick;

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = PollIntervalMs;
            _pollTimer.Tick += OnPollTick;

            _blinkTimer = new System.Windows.Forms.Timer();
            _blinkTimer.Interval = BlinkIntervalMs;
            _blinkTimer.Tick += OnBlinkTick;

            // Start once the message loop is running so modal dialogs and marshaling work.
            Application.Idle += OnApplicationIdle;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _exiting = true;
                _generation++;
                CancelCurrentCheck();
                Cleanup();
            }

            base.Dispose(disposing);
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value ?? string.Empty;
            }

            if (maxLength <= 3)
            {
                return value.Substring(0, maxLength);
            }

            return value.Substring(0, maxLength - 3) + "...";
        }

        private void OnApplicationIdle(object sender, EventArgs e)
        {
            Application.Idle -= OnApplicationIdle;
            if (_exiting)
            {
                return;
            }

            if (_firstRun)
            {
                RunFirstStart();
            }
            else
            {
                StartMonitoring();
            }
        }

        private void RunFirstStart()
        {
            AppSettings selected;
            if (ShowSettingsDialog(_settings, out selected))
            {
                _settings = selected;
            }

            // If the first-run panel is cancelled, the defaults (www.google.com, Full,
            // logging off) are kept and remembered.
            PersistSettings(_settings);
            StartMonitoring();
        }

        private void StartMonitoring()
        {
            MonitorTarget target;
            string error;
            if (!MonitorTarget.TryParse(_settings.Target, _settings.MonitorMode, out target, out error))
            {
                // Stored settings are validated on load, so this is only a safety net.
                _settings = AppSettings.CreateDefault(SettingsStore.GetDefaultLogFilePath());
                MonitorTarget.TryParse(_settings.Target, _settings.MonitorMode, out target, out error);
            }

            _runtimeTarget = target;
            _targetDisplay = target.Display;
            _logger.Configure(_settings, null, true);
            StartCheck(true);
        }

        private bool ShowSettingsDialog(AppSettings current, out AppSettings chosen)
        {
            using (SettingsForm form = new SettingsForm(current))
            {
                bool accepted = form.ShowDialog() == DialogResult.OK;
                chosen = accepted ? form.ResultSettings : null;
                return accepted;
            }
        }

        private void OnSettingsClick(object sender, EventArgs e)
        {
            if (_exiting)
            {
                return;
            }

            AppSettings selected;
            if (!ShowSettingsDialog(_settings, out selected) || selected == null)
            {
                return;
            }

            ApplySettings(selected);
        }

        private void ApplySettings(AppSettings selected)
        {
            bool monitorChanged = !_settings.HasSameMonitorSettings(selected);
            bool loggingChanged = !_settings.HasSameLoggingSettings(selected);

            if (!monitorChanged && !loggingChanged)
            {
                return;
            }

            _settings = selected.Clone();
            PersistSettings(_settings);

            MonitorTarget parsedTarget = _runtimeTarget;
            if (monitorChanged)
            {
                string error;
                if (!MonitorTarget.TryParse(_settings.Target, _settings.MonitorMode, out parsedTarget, out error))
                {
                    return;
                }

                _runtimeTarget = parsedTarget;
                _targetDisplay = parsedTarget.Display;
            }

            bool loggerReconfigured = false;
            if (loggingChanged || (monitorChanged && _settings.LoggingEnabled))
            {
                IndicatorState? baseline = (!monitorChanged && _hasResult) ? (IndicatorState?)_state : null;
                _logger.Configure(_settings, baseline, true);
                loggerReconfigured = true;
            }

            if (monitorChanged)
            {
                if (!loggerReconfigured)
                {
                    _logger.ResetBaseline(null);
                }

                StartCheck(true);
                ShowBalloon(
                    "Now tracking",
                    _targetDisplay + " (" + MonitorTarget.ModeText(_runtimeTarget.Mode) + ")",
                    2500,
                    ToolTipIcon.None);
            }
            else
            {
                // Only logging settings changed; no new monitor check is needed.
                UpdateTooltip();
            }
        }

        private void PersistSettings(AppSettings settings)
        {
            try
            {
                SettingsStore.Save(settings);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    AppTitle + " could not save its settings.\n\n" + ex.Message,
                    AppTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private void OnLoggerWriteFailed(object sender, string message)
        {
            PostToUi(delegate
            {
                if (_exiting)
                {
                    return;
                }

                ShowBalloon(
                    "Logging stopped",
                    message + "\nOpen Settings and click OK to try logging again.",
                    6000,
                    ToolTipIcon.Warning);
            });
        }

        private void OnExitClick(object sender, EventArgs e)
        {
            if (_exiting)
            {
                return;
            }

            _exiting = true;
            _generation++;
            CancelCurrentCheck();
            Cleanup();
            ExitThread();
        }

        private void CancelCurrentCheck()
        {
            if (_checkCts == null)
            {
                return;
            }

            try
            {
                _checkCts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            _checkCts = null;
        }

        private void Cleanup()
        {
            if (_cleanedUp)
            {
                return;
            }

            _cleanedUp = true;
            Application.Idle -= OnApplicationIdle;

            _pollTimer.Stop();
            _blinkTimer.Stop();

            _logger.WriteFailed -= OnLoggerWriteFailed;

            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _menu.Dispose();
            _pollTimer.Dispose();
            _blinkTimer.Dispose();
            _checker.Dispose();
            _logger.Dispose();

            _onlineIcon.Dispose();
            _offlineIcon.Dispose();
            _redIcon.Dispose();
            _redDimIcon.Dispose();
            _checkingIcon.Dispose();
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (_exiting || _checkCts != null)
            {
                return;
            }

            StartCheck(false);
        }

        private void StartCheck(bool monitorChanged)
        {
            if (_exiting)
            {
                return;
            }

            int generation = ++_generation;
            CancelCurrentCheck();

            CancellationTokenSource cts = new CancellationTokenSource();
            _checkCts = cts;

            if (monitorChanged)
            {
                _hasResult = false;
                _lastChecked = DateTime.MinValue;
                _logger.ResetBaseline(null);
            }

            if (!_hasResult)
            {
                SetState(IndicatorState.Checking);
            }
            else
            {
                UpdateTooltip();
            }

            _pollTimer.Stop();
            _pollTimer.Start();

            MonitorTarget target = _runtimeTarget;
            Task<CheckResult> task = _checker.CheckAsync(target, cts.Token);
            task.ContinueWith(
                delegate(Task<CheckResult> completed)
                {
                    if (completed.IsFaulted && completed.Exception != null)
                    {
                        // Accessing Exception marks it as observed; a failed check is treated as cancelled.
                    }

                    CheckResult result = (completed.IsFaulted || completed.IsCanceled)
                        ? null
                        : completed.Result;

                    PostToUi(delegate
                    {
                        CompleteCheck(generation, cts, result, target);
                    });
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
        }

        private void PostToUi(SendOrPostCallback callback)
        {
            try
            {
                _ui.Post(callback, null);
            }
            catch (InvalidOperationException)
            {
                // The message loop has already shut down (also covers ObjectDisposedException).
            }
        }

        private void CompleteCheck(
            int generation,
            CancellationTokenSource cts,
            CheckResult result,
            MonitorTarget target)
        {
            if (_exiting || generation != _generation)
            {
                // A newer check superseded this one, or the application is exiting.
                return;
            }

            _checkCts = null;
            cts.Dispose();

            _pollTimer.Stop();
            _pollTimer.Start();

            if (result == null || result.Outcome == CheckOutcome.Cancelled)
            {
                return;
            }

            _lastChecked = DateTime.Now;
            _hasResult = true;

            IndicatorState newState = FileLogger.StateFromOutcome(result.Outcome);
            SetState(newState);
            _logger.LogCheck(result, target);
        }

        private void SetState(IndicatorState state)
        {
            if (_cleanedUp)
            {
                return;
            }

            _state = state;

            if (state == IndicatorState.NoInternet)
            {
                _blinkTimer.Stop();
                _blinkOn = true;
                _trayIcon.Icon = _redIcon;
                _blinkTimer.Start();
            }
            else
            {
                _blinkTimer.Stop();
                switch (state)
                {
                    case IndicatorState.Online:
                        _trayIcon.Icon = _onlineIcon;
                        break;
                    case IndicatorState.Offline:
                        _trayIcon.Icon = _offlineIcon;
                        break;
                    default:
                        _trayIcon.Icon = _checkingIcon;
                        break;
                }
            }

            UpdateTooltip();
        }

        private void OnBlinkTick(object sender, EventArgs e)
        {
            if (_exiting || _state != IndicatorState.NoInternet)
            {
                _blinkTimer.Stop();
                return;
            }

            _blinkOn = !_blinkOn;
            _trayIcon.Icon = _blinkOn ? _redIcon : _redDimIcon;
        }

        private string BuildTooltip()
        {
            string headline = AppTitle + " - " + FileLogger.StateText(_state);
            return Truncate(headline + "\n" + (_targetDisplay ?? string.Empty), MaxTooltipLength);
        }

        private void UpdateTooltip()
        {
            if (_cleanedUp)
            {
                return;
            }

            _trayIcon.Text = BuildTooltip();
        }

        private void ShowBalloon(string title, string text, int timeout, ToolTipIcon icon)
        {
            if (_cleanedUp)
            {
                return;
            }

            _trayIcon.ShowBalloonTip(
                timeout,
                AppTitle + " - " + title,
                Truncate(text, MaxBalloonLength),
                icon);
        }

        private void OnTrayMouseClick(object sender, MouseEventArgs e)
        {
            if (_exiting || e.Button != MouseButtons.Left)
            {
                return;
            }

            string body = _targetDisplay;
            if (_runtimeTarget != null)
            {
                body += "\nMode: " + MonitorTarget.ModeText(_runtimeTarget.Mode);
            }

            if (_lastChecked != DateTime.MinValue)
            {
                body += "\nLast checked: " + _lastChecked.ToString("HH:mm:ss");
            }

            ShowBalloon(FileLogger.StateText(_state), body, 3000, ToolTipIcon.None);
        }
    }
}
