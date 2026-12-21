using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UrlMonitor
{
    /// <summary>
    /// Owns the tray icon, its context menu, the status checks and the settings.
    /// All members are used on the WinForms UI thread unless noted otherwise.
    /// </summary>
    internal sealed class UrlMonitorContext : ApplicationContext
    {
        private const string AppTitle = "URL Monitor";
        private const string DefaultUrl = "https://www.google.com/";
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
        private readonly Icon _onlineIcon;
        private readonly Icon _offlineIcon;
        private readonly Icon _redIcon;
        private readonly Icon _redDimIcon;
        private readonly Icon _checkingIcon;
        private readonly string _settingsPath;
        private readonly bool _firstRun;

        private string _url;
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

            _settingsPath = BuildSettingsPath();
            _url = LoadUrl();
            _firstRun = _url == null;
            if (_firstRun)
            {
                _url = DefaultUrl;
            }

            _onlineIcon = IconFactory.Create(IndicatorState.Online, false);
            _offlineIcon = IconFactory.Create(IndicatorState.Offline, false);
            _redIcon = IconFactory.Create(IndicatorState.NoInternet, false);
            _redDimIcon = IconFactory.Create(IndicatorState.NoInternet, true);
            _checkingIcon = IconFactory.Create(IndicatorState.Checking, false);

            _checker = new UrlChecker();

            ToolStripMenuItem setUrlItem = new ToolStripMenuItem("Set URL...");
            setUrlItem.Click += OnSetUrlClick;

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += OnExitClick;

            _menu = new ContextMenuStrip();
            _menu.Items.Add(setUrlItem);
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

        private static string BuildSettingsPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(appData))
            {
                appData = AppDomain.CurrentDomain.BaseDirectory;
            }

            return Path.Combine(Path.Combine(appData, "UrlMonitor"), "settings.txt");
        }

        private static string StatusText(IndicatorState state)
        {
            switch (state)
            {
                case IndicatorState.Online:
                    return "Online";
                case IndicatorState.Offline:
                    return "Offline";
                case IndicatorState.NoInternet:
                    return "No internet connection";
                default:
                    return "Checking...";
            }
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
                StartCheck(true);
            }
        }

        private void RunFirstStart()
        {
            string chosen;
            if (ShowUrlDialog(_url, out chosen))
            {
                _url = chosen;
            }

            // The default is kept (and remembered) when the first prompt is cancelled.
            SaveUrl(_url);
            StartCheck(true);
        }

        private bool ShowUrlDialog(string currentUrl, out string chosenUrl)
        {
            using (UrlDialog dialog = new UrlDialog(currentUrl))
            {
                bool accepted = dialog.ShowDialog() == DialogResult.OK;
                chosenUrl = accepted ? dialog.Url : null;
                return accepted;
            }
        }

        private string LoadUrl()
        {
            try
            {
                if (!File.Exists(_settingsPath))
                {
                    return null;
                }

                string normalized;
                return UrlHelper.TryNormalize(File.ReadAllText(_settingsPath), out normalized)
                    ? normalized
                    : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private bool SaveUrl(string url)
        {
            try
            {
                string directory = Path.GetDirectoryName(_settingsPath);
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(_settingsPath, url, new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    AppTitle + " could not save its settings.\n\n" + ex.Message,
                    AppTitle,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return false;
            }
        }

        private void OnSetUrlClick(object sender, EventArgs e)
        {
            if (_exiting)
            {
                return;
            }

            string chosen;
            if (!ShowUrlDialog(_url, out chosen))
            {
                return;
            }

            bool changed = !string.Equals(chosen, _url, StringComparison.Ordinal);
            _url = chosen;
            SaveUrl(_url);
            StartCheck(true);

            if (changed)
            {
                _trayIcon.ShowBalloonTip(2500, AppTitle + " - Now tracking", Truncate(_url, MaxBalloonLength), ToolTipIcon.None);
            }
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

            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _menu.Dispose();
            _pollTimer.Dispose();
            _blinkTimer.Dispose();
            _checker.Dispose();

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

        private void StartCheck(bool urlChanged)
        {
            if (_exiting)
            {
                return;
            }

            int generation = ++_generation;
            CancelCurrentCheck();

            CancellationTokenSource cts = new CancellationTokenSource();
            _checkCts = cts;

            if (urlChanged)
            {
                _hasResult = false;
                _lastChecked = DateTime.MinValue;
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

            string url = _url;
            Task<CheckOutcome> task = _checker.CheckAsync(url, cts.Token);
            task.ContinueWith(
                delegate(Task<CheckOutcome> completed)
                {
                    if (completed.IsFaulted && completed.Exception != null)
                    {
                        // Accessing Exception marks it as observed; a failed check is treated as cancelled.
                    }

                    CheckOutcome outcome = (completed.IsFaulted || completed.IsCanceled)
                        ? CheckOutcome.Cancelled
                        : completed.Result;

                    PostToUi(delegate
                    {
                        CompleteCheck(generation, cts, outcome);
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

        private void CompleteCheck(int generation, CancellationTokenSource cts, CheckOutcome outcome)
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

            if (outcome == CheckOutcome.Cancelled)
            {
                return;
            }

            _lastChecked = DateTime.Now;
            _hasResult = true;

            switch (outcome)
            {
                case CheckOutcome.Online:
                    SetState(IndicatorState.Online);
                    break;
                case CheckOutcome.Offline:
                    SetState(IndicatorState.Offline);
                    break;
                default:
                    SetState(IndicatorState.NoInternet);
                    break;
            }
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
            string headline = AppTitle + " - " + StatusText(_state);
            return Truncate(headline + "\n" + (_url ?? string.Empty), MaxTooltipLength);
        }

        private void UpdateTooltip()
        {
            if (_cleanedUp)
            {
                return;
            }

            _trayIcon.Text = BuildTooltip();
        }

        private void OnTrayMouseClick(object sender, MouseEventArgs e)
        {
            if (_exiting || e.Button != MouseButtons.Left)
            {
                return;
            }

            string title = AppTitle + " - " + StatusText(_state);
            string body = _url;
            if (_lastChecked != DateTime.MinValue)
            {
                body += "\nLast checked: " + _lastChecked.ToString("HH:mm:ss");
            }

            _trayIcon.ShowBalloonTip(3000, title, Truncate(body, MaxBalloonLength), ToolTipIcon.None);
        }
    }
}
