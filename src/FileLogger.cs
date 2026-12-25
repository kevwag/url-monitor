using System;
using System.IO;
using System.Text;

namespace UrlMonitor
{
    /// <summary>
    /// Appends check results or state changes to a log file. Writes are guarded so a
    /// broken log path can never crash the tray application.
    /// </summary>
    internal sealed class FileLogger : IDisposable
    {
        private readonly object _sync = new object();
        private StreamWriter _writer;
        private bool _enabled;
        private bool _faulted;
        private LogMode _mode = LogMode.ChangeState;
        private string _logFilePath;
        private IndicatorState? _lastState;

        public event EventHandler<string> WriteFailed;

        public bool IsActive
        {
            get
            {
                lock (_sync)
                {
                    return _enabled && !_faulted && _writer != null;
                }
            }
        }

        /// <summary>
        /// Applies new logging settings. Any previous writer is closed and a session header
        /// is written when logging is enabled. currentState seeds the baseline used by
        /// "Change State" mode; pass null when the next result should become the baseline.
        /// </summary>
        public void Configure(AppSettings settings, IndicatorState? currentState, bool writeHeader)
        {
            string failure = null;

            lock (_sync)
            {
                CloseWriter();
                _faulted = false;
                _enabled = settings != null && settings.LoggingEnabled;
                _mode = settings != null ? settings.LogMode : LogMode.ChangeState;
                _logFilePath = settings != null ? settings.LogFilePath : null;
                _lastState = NormalizeState(currentState);

                if (!_enabled)
                {
                    return;
                }

                try
                {
                    string directory = Path.GetDirectoryName(_logFilePath);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    FileStream stream = new FileStream(
                        _logFilePath,
                        FileMode.Append,
                        FileAccess.Write,
                        FileShare.ReadWrite);
                    _writer = new StreamWriter(stream, new UTF8Encoding(false));
                    _writer.AutoFlush = true;

                    if (writeHeader)
                    {
                        WriteHeader(settings);
                    }
                }
                catch (Exception ex)
                {
                    CloseWriter();
                    _faulted = true;
                    failure = "Could not open log file: " + ex.Message;
                }
            }

            if (failure != null)
            {
                RaiseWriteFailed(failure);
            }
        }

        public void ResetBaseline(IndicatorState? currentState)
        {
            lock (_sync)
            {
                _lastState = NormalizeState(currentState);
            }
        }

        /// <summary>
        /// Records a completed check. Verbose mode writes every result; Change State mode
        /// writes only when the indicator state differs from the previous check.
        /// </summary>
        public void LogCheck(CheckResult result, MonitorTarget target)
        {
            if (result == null || result.Outcome == CheckOutcome.Cancelled)
            {
                return;
            }

            string failure = null;

            lock (_sync)
            {
                if (!_enabled || _faulted)
                {
                    return;
                }

                IndicatorState state = StateFromOutcome(result.Outcome);

                try
                {
                    if (_mode == LogMode.Verbose)
                    {
                        if (_writer != null)
                        {
                            _writer.WriteLine(
                                Timestamp() + " [Check] " + StateText(state) +
                                " (" + Sanitize(result.Detail) + ", " + (long)result.Elapsed.TotalMilliseconds + " ms)" +
                                " | " + target.Display + " | " + MonitorTarget.ModeText(target.Mode));
                        }

                        _lastState = state;
                    }
                    else
                    {
                        if (_lastState.HasValue && _lastState.Value != state && _writer != null)
                        {
                            _writer.WriteLine(
                                Timestamp() + " [State change] " + StateText(_lastState.Value) + " -> " + StateText(state) +
                                " (" + Sanitize(result.Detail) + ")" +
                                " | " + target.Display + " | " + MonitorTarget.ModeText(target.Mode));
                        }

                        _lastState = state;
                    }
                }
                catch (Exception ex)
                {
                    CloseWriter();
                    _faulted = true;
                    failure = "Could not write log file: " + ex.Message;
                }
            }

            if (failure != null)
            {
                RaiseWriteFailed(failure);
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                _enabled = false;
                CloseWriter();
            }
        }

        /// <summary>
        /// Checks that a path is absolute and (optionally) that the file can be opened for
        /// appending. Used by the settings panel before accepting the Logging tab.
        /// </summary>
        public static bool ValidateLogFilePath(
            string input,
            bool requireWritable,
            out string fullPath,
            out string error)
        {
            fullPath = null;
            error = null;

            if (string.IsNullOrWhiteSpace(input))
            {
                error = "Choose a log file location.";
                return false;
            }

            string trimmed = input.Trim();
            if (!Path.IsPathRooted(trimmed))
            {
                error = "Enter a full path for the log file, or use Browse... to choose one.";
                return false;
            }

            try
            {
                fullPath = Path.GetFullPath(trimmed);
                if (Directory.Exists(fullPath))
                {
                    error = "The log file location points to a folder. Include a file name, for example url-monitor.log.";
                    fullPath = null;
                    return false;
                }

                string directory = Path.GetDirectoryName(fullPath);
                if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(Path.GetFileName(fullPath)))
                {
                    error = "Enter a valid log file path, including a file name.";
                    fullPath = null;
                    return false;
                }

                if (requireWritable)
                {
                    Directory.CreateDirectory(directory);
                    using (FileStream stream = new FileStream(
                        fullPath,
                        FileMode.Append,
                        FileAccess.Write,
                        FileShare.ReadWrite))
                    {
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = "The log file location is not usable: " + ex.Message;
                fullPath = null;
                return false;
            }
        }

        public static string StateText(IndicatorState state)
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

        public static string LogModeText(LogMode mode)
        {
            return mode == LogMode.Verbose ? "Verbose" : "Change State";
        }

        public static IndicatorState StateFromOutcome(CheckOutcome outcome)
        {
            switch (outcome)
            {
                case CheckOutcome.Online:
                    return IndicatorState.Online;
                case CheckOutcome.Offline:
                    return IndicatorState.Offline;
                case CheckOutcome.NoInternet:
                    return IndicatorState.NoInternet;
                default:
                    return IndicatorState.Checking;
            }
        }

        private static string Timestamp()
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        }

        private static IndicatorState? NormalizeState(IndicatorState? state)
        {
            if (!state.HasValue || state.Value == IndicatorState.Checking)
            {
                return null;
            }

            return state;
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "No details";
            }

            string singleLine = value.Replace("\r", " ").Replace("\n", " ").Trim();
            if (singleLine.Length > 200)
            {
                singleLine = singleLine.Substring(0, 200) + "...";
            }

            return singleLine;
        }

        private void WriteHeader(AppSettings settings)
        {
            string targetDisplay = settings.Target ?? string.Empty;
            MonitorTarget target;
            string error;
            if (MonitorTarget.TryParse(settings.Target, settings.MonitorMode, out target, out error))
            {
                targetDisplay = target.Display;
            }

            _writer.WriteLine(
                Timestamp() + " ===== " + AppInfo.ProductName + " v" + AppInfo.Version +
                " | " + MonitorTarget.ModeText(settings.MonitorMode) + ": " + targetDisplay +
                " | Logging: " + LogModeText(settings.LogMode) + " =====");
        }

        private void CloseWriter()
        {
            if (_writer != null)
            {
                try
                {
                    _writer.Dispose();
                }
                catch (Exception)
                {
                }

                _writer = null;
            }
        }

        private void RaiseWriteFailed(string message)
        {
            EventHandler<string> handler = WriteFailed;
            if (handler != null)
            {
                handler(this, message);
            }
        }
    }
}
