using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace UrlMonitor
{
    internal enum LogMode
    {
        ChangeState,
        Verbose
    }

    internal sealed class AppSettings
    {
        public const string DefaultTarget = "www.google.com";
        public const int CurrentVersion = 2;

        public string Target { get; set; }
        public MonitorMode MonitorMode { get; set; }
        public bool LoggingEnabled { get; set; }
        public string LogFilePath { get; set; }
        public LogMode LogMode { get; set; }

        public static AppSettings CreateDefault(string defaultLogFilePath)
        {
            return new AppSettings
            {
                Target = DefaultTarget,
                MonitorMode = MonitorMode.Full,
                LoggingEnabled = false,
                LogFilePath = defaultLogFilePath,
                LogMode = LogMode.ChangeState
            };
        }

        public AppSettings Clone()
        {
            return new AppSettings
            {
                Target = Target,
                MonitorMode = MonitorMode,
                LoggingEnabled = LoggingEnabled,
                LogFilePath = LogFilePath,
                LogMode = LogMode
            };
        }

        public bool HasSameMonitorSettings(AppSettings other)
        {
            return other != null &&
                   string.Equals(Target, other.Target, StringComparison.Ordinal) &&
                   MonitorMode == other.MonitorMode;
        }

        public bool HasSameLoggingSettings(AppSettings other)
        {
            return other != null &&
                   LoggingEnabled == other.LoggingEnabled &&
                   string.Equals(LogFilePath, other.LogFilePath, StringComparison.OrdinalIgnoreCase) &&
                   LogMode == other.LogMode;
        }
    }

    /// <summary>
    /// Reads and writes the key=value settings file. Plain-text files written by v1.0.0
    /// (which contained only the URL) are migrated to Reachable mode automatically.
    /// </summary>
    internal static class SettingsStore
    {
        public static string GetSettingsDirectory()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(appData))
            {
                appData = AppDomain.CurrentDomain.BaseDirectory;
            }

            return Path.Combine(appData, "UrlMonitor");
        }

        public static string GetSettingsFilePath()
        {
            return Path.Combine(GetSettingsDirectory(), "settings.txt");
        }

        public static string GetDefaultLogFilePath()
        {
            return Path.Combine(GetSettingsDirectory(), "url-monitor.log");
        }

        public static AppSettings Load(out bool migratedFromLegacy)
        {
            return Load(GetSettingsFilePath(), GetDefaultLogFilePath(), out migratedFromLegacy);
        }

        public static AppSettings Load(string settingsPath, string defaultLogPath, out bool migratedFromLegacy)
        {
            migratedFromLegacy = false;

            string text;
            try
            {
                if (!File.Exists(settingsPath))
                {
                    return null;
                }

                text = File.ReadAllText(settingsPath);
            }
            catch (Exception)
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            string trimmed = text.Trim();
            Dictionary<string, string> values = ParseKeyValues(trimmed);

            if (values == null || !values.ContainsKey("SettingsVersion"))
            {
                // v1.0.0 stored nothing but the URL, which behaved like "any HTTP response".
                // Reachable mode is the closest match and also keeps the old URL green when
                // the server answers root requests with an error such as 404.
                MonitorTarget legacyTarget;
                string legacyError;
                if (!MonitorTarget.TryParse(trimmed, MonitorMode.Reachable, out legacyTarget, out legacyError))
                {
                    return null;
                }

                migratedFromLegacy = true;
                return new AppSettings
                {
                    Target = trimmed,
                    MonitorMode = MonitorMode.Reachable,
                    LoggingEnabled = false,
                    LogFilePath = defaultLogPath,
                    LogMode = LogMode.ChangeState
                };
            }

            string target = Get(values, "Target");
            MonitorMode monitorMode;
            if (!TryParseMonitorMode(Get(values, "MonitorType"), out monitorMode))
            {
                monitorMode = MonitorMode.Full;
            }

            MonitorTarget parsedTarget;
            string targetError;
            if (string.IsNullOrEmpty(target) ||
                !MonitorTarget.TryParse(target, monitorMode, out parsedTarget, out targetError))
            {
                return null;
            }

            bool loggingEnabled;
            if (!bool.TryParse(Get(values, "LoggingEnabled"), out loggingEnabled))
            {
                loggingEnabled = false;
            }

            string logFilePath = Get(values, "LogFilePath");
            if (!IsUsableStoredLogPath(logFilePath))
            {
                logFilePath = defaultLogPath;
            }

            LogMode logMode;
            if (!TryParseLogMode(Get(values, "LogMode"), out logMode))
            {
                logMode = LogMode.ChangeState;
            }

            return new AppSettings
            {
                Target = target,
                MonitorMode = monitorMode,
                LoggingEnabled = loggingEnabled,
                LogFilePath = logFilePath,
                LogMode = logMode
            };
        }

        public static void Save(AppSettings settings)
        {
            Save(GetSettingsFilePath(), settings);
        }

        public static void Save(string settingsPath, AppSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            string directory = Path.GetDirectoryName(settingsPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            StringBuilder builder = new StringBuilder();
            builder.AppendLine("SettingsVersion=" + AppSettings.CurrentVersion);
            builder.AppendLine("Target=" + (settings.Target ?? string.Empty));
            builder.AppendLine("MonitorType=" + MonitorTarget.ModeText(settings.MonitorMode));
            builder.AppendLine("LoggingEnabled=" + (settings.LoggingEnabled ? "true" : "false"));
            builder.AppendLine("LogFilePath=" + (settings.LogFilePath ?? string.Empty));
            builder.AppendLine("LogMode=" + (settings.LogMode == LogMode.Verbose ? "Verbose" : "ChangeState"));

            File.WriteAllText(settingsPath, builder.ToString(), new UTF8Encoding(false));
        }

        internal static bool TryParseMonitorMode(string text, out MonitorMode mode)
        {
            if (string.Equals(text, "Full", StringComparison.OrdinalIgnoreCase))
            {
                mode = MonitorMode.Full;
                return true;
            }

            if (string.Equals(text, "Reachable", StringComparison.OrdinalIgnoreCase))
            {
                mode = MonitorMode.Reachable;
                return true;
            }

            mode = MonitorMode.Full;
            return false;
        }

        internal static bool TryParseLogMode(string text, out LogMode mode)
        {
            if (string.Equals(text, "Verbose", StringComparison.OrdinalIgnoreCase))
            {
                mode = LogMode.Verbose;
                return true;
            }

            if (string.Equals(text, "ChangeState", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(text, "Change State", StringComparison.OrdinalIgnoreCase))
            {
                mode = LogMode.ChangeState;
                return true;
            }

            mode = LogMode.ChangeState;
            return false;
        }

        private static Dictionary<string, string> ParseKeyValues(string text)
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                int separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                if (key.Length > 0)
                {
                    values[key] = value;
                }
            }

            return values;
        }

        private static string Get(Dictionary<string, string> values, string key)
        {
            string value;
            return values.TryGetValue(key, out value) ? value : string.Empty;
        }

        private static bool IsUsableStoredLogPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            try
            {
                string trimmed = path.Trim();
                if (!Path.IsPathRooted(trimmed))
                {
                    return false;
                }

                string fullPath = Path.GetFullPath(trimmed);
                if (Directory.Exists(fullPath))
                {
                    return false;
                }

                return !string.IsNullOrEmpty(Path.GetFileName(fullPath));
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
