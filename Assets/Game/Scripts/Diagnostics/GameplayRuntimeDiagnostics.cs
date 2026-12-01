using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RAV.Scripts.Diagnostics
{
    public static class GameplayRuntimeDiagnostics
    {
        private const string RelativeLogPath = "Logs/GameplayRuntimeDiagnostics.log";
        private const string LogPathEnvironmentVariable = "RAV_GAMEPLAY_DIAGNOSTICS_PATH";
        private const string RoleLogDirectoryEnvironmentVariable = "RAV_BATTLE_LOG_DIRECTORY";
        private const string DesktopLogDirectoryName = "RAV_BattleLogs";
        private const long MaxLogBytes = 5 * 1024 * 1024;
        private const int RetainedLogFiles = 2;
        private static readonly object Sync = new object();
        private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);
        private static readonly string ProcessSessionId = Guid.NewGuid().ToString("N");
        private static readonly string ProcessLogStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        private static readonly Regex BearerSecret = new Regex(
            @"\bBearer\s+[^\s,;]+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex InlineSecret = new Regex(
            @"\b(password|pwd|secret|token|credential|authorization)\b\s*[:=]\s*[^\s,;]+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static string _logPath;
        private static bool _headerWritten;
        private static bool _writeFailureReported;
        private static string _clientLogPath;
        private static string _serverLogPath;
        private static bool _clientSessionActive;
        private static bool _serverSessionActive;
        private static bool _clientHeaderWritten;
        private static bool _serverHeaderWritten;
        private static bool _clientWriteFailureReported;
        private static bool _serverWriteFailureReported;

        private enum LogRole
        {
            Client,
            Server
        }

        public static string LogPath => GetLogPath();
        public static string ClientLogPath => GetRoleLogPath(LogRole.Client);
        public static string ServerLogPath => GetRoleLogPath(LogRole.Server);

        public static void BeginClientSession()
        {
            if (IsRoleSessionActive(LogRole.Client))
            {
                return;
            }

            BeginRoleSession(LogRole.Client);
        }

        public static void EndClientSession()
        {
            EndRoleSession(LogRole.Client);
        }

        public static void BeginServerSession()
        {
            if (IsRoleSessionActive(LogRole.Server))
            {
                return;
            }

            BeginRoleSession(LogRole.Server);
        }

        public static void EndServerSession()
        {
            EndRoleSession(LogRole.Server);
        }

        public static void Record(string eventName, params object[] fields)
        {
            if (string.IsNullOrWhiteSpace(eventName))
            {
                return;
            }

            WriteLine(BuildLine(eventName, "shared", fields));
        }

        public static void RecordClient(string eventName, params object[] fields)
        {
            RecordRole(LogRole.Client, eventName, fields);
        }

        public static void RecordServer(string eventName, params object[] fields)
        {
            RecordRole(LogRole.Server, eventName, fields);
        }

        private static void RecordRole(LogRole role, string eventName, object[] fields)
        {
            if (string.IsNullOrWhiteSpace(eventName))
            {
                return;
            }

            EnsureRoleSession(role);
            WriteRoleLine(role, BuildLine(eventName, role == LogRole.Client ? "client" : "server", fields));
        }

        private static string BuildLine(string eventName, string role, params object[] fields)
        {
            StringBuilder line = new StringBuilder(256);
            line.Append("timestamp=")
                .Append(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture))
                .Append(" event=")
                .Append(Sanitize(eventName))
                .Append(" frame=")
                .Append(Time.frameCount.ToString(CultureInfo.InvariantCulture))
                .Append(" scene=")
                .Append(Sanitize(SceneManager.GetActiveScene().name))
                .Append(" process=")
                .Append(Application.isBatchMode ? "batch" : "interactive")
                .Append(" role=")
                .Append(Sanitize(role))
                .Append(" session_id=")
                .Append(ProcessSessionId);

            if (fields != null)
            {
                for (int i = 0; i + 1 < fields.Length; i += 2)
                {
                    string key = fields[i] as string;
                    if (string.IsNullOrWhiteSpace(key))
                    {
                        continue;
                    }

                    line.Append(' ')
                        .Append(Sanitize(key))
                        .Append('=')
                        .Append(SanitizeFieldValue(key, fields[i + 1]));
                }
            }

            return line.ToString();
        }

        private static void WriteLine(string line)
        {
            lock (Sync)
            {
                AppendFileLine(
                    GetLogPath(),
                    line,
                    ref _headerWritten,
                    ref _writeFailureReported,
                    RelativeLogPath,
                    rotate: true);

                if (_clientSessionActive)
                {
                    AppendFileLine(
                        GetRoleLogPath(LogRole.Client),
                        line,
                        ref _clientHeaderWritten,
                        ref _clientWriteFailureReported,
                        "Desktop client log",
                        rotate: false);
                }

                if (_serverSessionActive)
                {
                    AppendFileLine(
                        GetRoleLogPath(LogRole.Server),
                        line,
                        ref _serverHeaderWritten,
                        ref _serverWriteFailureReported,
                        "Desktop server log",
                        rotate: false);
                }
            }
        }

        private static void WriteRoleLine(LogRole role, string line)
        {
            lock (Sync)
            {
                AppendFileLine(
                    GetLogPath(),
                    line,
                    ref _headerWritten,
                    ref _writeFailureReported,
                    RelativeLogPath,
                    rotate: true);

                if (role == LogRole.Client)
                {
                    AppendFileLine(
                        GetRoleLogPath(role),
                        line,
                        ref _clientHeaderWritten,
                        ref _clientWriteFailureReported,
                        "Desktop client log",
                        rotate: false);
                }
                else
                {
                    AppendFileLine(
                        GetRoleLogPath(role),
                        line,
                        ref _serverHeaderWritten,
                        ref _serverWriteFailureReported,
                        "Desktop server log",
                        rotate: false);
                }
            }
        }

        private static void AppendFileLine(
            string logPath,
            string line,
            ref bool headerWritten,
            ref bool writeFailureReported,
            string label,
            bool rotate)
        {
            try
            {
                string directory = Path.GetDirectoryName(logPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                if (rotate)
                {
                    RotateIfNeeded(logPath);
                }

                using (FileStream stream = new FileStream(
                           logPath,
                           FileMode.Append,
                           FileAccess.Write,
                           FileShare.ReadWrite))
                using (StreamWriter writer = new StreamWriter(stream, Utf8WithoutBom))
                {
                    if (!headerWritten)
                    {
                        writer.WriteLine(
                            $"==== GameplayRuntimeDiagnostics process started {DateTime.UtcNow:O} path={logPath} ====");
                        headerWritten = true;
                    }

                    writer.WriteLine(line);
                    writer.Flush();
                }
            }
            catch (Exception exception)
            {
                if (writeFailureReported)
                {
                    return;
                }

                writeFailureReported = true;
                Debug.LogWarning($"[GameplayDiag] Failed to write {label}: {exception.Message}");
            }
        }

        private static void BeginRoleSession(LogRole role)
        {
            lock (Sync)
            {
                SetRoleSessionState(role, active: true, createNewPath: true);
                string roleName = role == LogRole.Client ? "client" : "server";
                AppendFileLine(
                    GetRoleLogPath(role),
                    BuildLine("diagnostics_role_started", roleName, "role", roleName, "log_path", GetRoleLogPath(role)),
                    ref GetHeaderWrittenReference(role),
                    ref GetFailureReportedReference(role),
                    role == LogRole.Client ? "Desktop client log" : "Desktop server log",
                    rotate: false);
            }

            Debug.Log($"[GameplayDiag] {GetRoleName(role)} log: {GetRoleLogPath(role)}");
        }

        private static void EndRoleSession(LogRole role)
        {
            lock (Sync)
            {
                if (!IsRoleSessionActive(role))
                {
                    return;
                }

                string roleName = role == LogRole.Client ? "client" : "server";
                AppendFileLine(
                    GetRoleLogPath(role),
                    BuildLine("diagnostics_role_stopped", roleName),
                    ref GetHeaderWrittenReference(role),
                    ref GetFailureReportedReference(role),
                    role == LogRole.Client ? "Desktop client log" : "Desktop server log",
                    rotate: false);
                SetRoleSessionState(role, active: false, createNewPath: false);
            }
        }

        private static void EnsureRoleSession(LogRole role)
        {
            if (IsRoleSessionActive(role))
            {
                return;
            }

            BeginRoleSession(role);
        }

        private static void SetRoleSessionState(LogRole role, bool active, bool createNewPath)
        {
            if (role == LogRole.Client)
            {
                _clientSessionActive = active;
                if (createNewPath)
                {
                    _clientLogPath = null;
                    _clientHeaderWritten = false;
                    _clientWriteFailureReported = false;
                }
            }
            else
            {
                _serverSessionActive = active;
                if (createNewPath)
                {
                    _serverLogPath = null;
                    _serverHeaderWritten = false;
                    _serverWriteFailureReported = false;
                }
            }
        }

        private static bool IsRoleSessionActive(LogRole role)
        {
            return role == LogRole.Client ? _clientSessionActive : _serverSessionActive;
        }

        private static ref bool GetHeaderWrittenReference(LogRole role)
        {
            if (role == LogRole.Client)
            {
                return ref _clientHeaderWritten;
            }

            return ref _serverHeaderWritten;
        }

        private static ref bool GetFailureReportedReference(LogRole role)
        {
            if (role == LogRole.Client)
            {
                return ref _clientWriteFailureReported;
            }

            return ref _serverWriteFailureReported;
        }

        private static string GetRoleName(LogRole role)
        {
            return role == LogRole.Client ? "client" : "server";
        }

        private static void RotateIfNeeded(string logPath)
        {
            if (!File.Exists(logPath) || new FileInfo(logPath).Length < MaxLogBytes)
            {
                return;
            }

            string oldestBackup = logPath + "." + RetainedLogFiles.ToString(CultureInfo.InvariantCulture);
            if (File.Exists(oldestBackup))
            {
                File.Delete(oldestBackup);
            }

            for (int index = RetainedLogFiles - 1; index >= 1; index--)
            {
                string source = logPath + "." + index.ToString(CultureInfo.InvariantCulture);
                string destination = logPath + "." + (index + 1).ToString(CultureInfo.InvariantCulture);
                if (File.Exists(source))
                {
                    File.Move(source, destination);
                }
            }

            File.Move(logPath, logPath + ".1");
            _headerWritten = false;
        }

        private static string SanitizeFieldValue(string key, object value)
        {
            string normalizedKey = key.Replace("_", string.Empty).Replace("-", string.Empty);
            if (normalizedKey.IndexOf("token", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("secret", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("credential", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("authorization", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("cookie", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("privatekey", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("connectionstring", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "[REDACTED]";
            }

            string formatted = FormatValue(value);
            if (formatted.Length > 512)
            {
                formatted = formatted.Substring(0, 512) + "_truncated";
            }

            if (normalizedKey.IndexOf("reason", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("message", StringComparison.OrdinalIgnoreCase) >= 0
                || normalizedKey.IndexOf("exception", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                formatted = BearerSecret.Replace(formatted, "Bearer_[REDACTED]");
                formatted = InlineSecret.Replace(formatted, "$1=[REDACTED]");
            }

            return Sanitize(formatted);
        }

        private static string GetLogPath()
        {
            if (!string.IsNullOrEmpty(_logPath))
            {
                return _logPath;
            }

            string configuredPath = Environment.GetEnvironmentVariable(LogPathEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                try
                {
                    _logPath = Path.GetFullPath(configuredPath.Trim());
                    return _logPath;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[GameplayDiag] Invalid {LogPathEnvironmentVariable}: {exception.Message}");
                }
            }

            DirectoryInfo dataDirectory = new DirectoryInfo(Application.dataPath);
            DirectoryInfo projectDirectory = dataDirectory.Parent;
            string rootPath = projectDirectory != null
                ? projectDirectory.FullName
                : dataDirectory.FullName;
            _logPath = Path.Combine(rootPath, RelativeLogPath.Replace('/', Path.DirectorySeparatorChar));
            return _logPath;
        }

        private static string GetRoleLogPath(LogRole role)
        {
            if (role == LogRole.Client && !string.IsNullOrEmpty(_clientLogPath))
            {
                return _clientLogPath;
            }

            if (role == LogRole.Server && !string.IsNullOrEmpty(_serverLogPath))
            {
                return _serverLogPath;
            }

            string configuredDirectory = Environment.GetEnvironmentVariable(RoleLogDirectoryEnvironmentVariable);
            string rootDirectory = GetDefaultRoleLogDirectory();
            if (!string.IsNullOrWhiteSpace(configuredDirectory))
            {
                try
                {
                    rootDirectory = Path.GetFullPath(configuredDirectory.Trim());
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[GameplayDiag] Invalid {RoleLogDirectoryEnvironmentVariable}: {exception.Message}");
                }
            }
            string roleName = role == LogRole.Client ? "client" : "server";
            string fileName = string.Format(
                CultureInfo.InvariantCulture,
                "{0}_{1}_{2}.log",
                roleName,
                ProcessLogStamp,
                ProcessSessionId);
            string path = Path.Combine(rootDirectory, fileName);

            if (role == LogRole.Client)
            {
                _clientLogPath = path;
            }
            else
            {
                _serverLogPath = path;
            }

            return path;
        }

        private static string GetDefaultRoleLogDirectory()
        {
            string desktopDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrWhiteSpace(desktopDirectory))
            {
                desktopDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            }

            if (string.IsNullOrWhiteSpace(desktopDirectory))
            {
                desktopDirectory = Application.persistentDataPath;
            }

            return Path.Combine(desktopDirectory, DesktopLogDirectoryName);
        }

        private static string FormatValue(object value)
        {
            if (value == null)
            {
                return "null";
            }

            if (value is IFormattable formattable)
            {
                return formattable.ToString(null, CultureInfo.InvariantCulture);
            }

            return value.ToString();
        }

        private static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "-";
            }

            return value
                .Replace("\r", "_")
                .Replace("\n", "_")
                .Replace(" ", "_")
                .Replace("=", ":")
                .Replace("|", ":");
        }
    }
}
