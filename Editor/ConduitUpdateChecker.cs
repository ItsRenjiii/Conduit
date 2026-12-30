/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
#if UNITY_EDITOR_WIN
using Microsoft.Win32;
#endif
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Periodically checks the ItsRenji VPM listing for newer Conduit package releases
    /// without blocking the Unity Editor, so long-running editor sessions are notified
    /// when an update ships without needing a project restart.
    /// </summary>
    [InitializeOnLoad]
    internal static class ConduitUpdateChecker
    {
        #region Constants

        private const string LOG_PREFIX = "[Conduit]";
        private const string PACKAGE_NAME = "com.itsrenji.conduit";
        private const string PACKAGE_JSON_PATH = "Packages/com.itsrenji.conduit/package.json";
        private const string VPM_INDEX_URL = "https://itsrenjilabs.github.io/vpm/index.json";
        private const string RELEASES_TAG_URL_PREFIX = "https://github.com/ItsRenjiii/conduit-unity-mcp/releases/tag/v";

        private const string PREF_SKIPPED_VERSION = "ItsRenji.Conduit.Update.SkippedVersion";
        private const string PREF_CACHED_ETAG = "ItsRenji.Conduit.Update.CachedETag";
        private const string SESSION_DISMISSED_VERSION = "ItsRenji.Conduit.Update.SessionDismissedVersion";

        /// <summary>SessionState key holding the installed version latched while the editor was unfocused.</summary>
        private const string SESSION_PENDING_INSTALLED_VERSION = "ItsRenji.Conduit.Update.PendingInstalledVersion";

        /// <summary>SessionState key holding the latest version latched while the editor was unfocused.</summary>
        private const string SESSION_PENDING_LATEST_VERSION = "ItsRenji.Conduit.Update.PendingLatestVersion";

        private const double INITIAL_DELAY_SECONDS = 8.0;       // wait for editor settle after domain reload
        private const double POLL_INTERVAL_SECONDS = 1800.0;    // 30 minutes between background checks
        private const int REQUEST_TIMEOUT_SECONDS = 10;         // bounded HTTP timeout

        private static readonly Regex SemVerPattern = new Regex(
            "^(\\d+)\\.(\\d+)\\.(\\d+)(?:-([0-9A-Za-z.-]+))?$",
            RegexOptions.Compiled);

        #endregion

        #region Types

        /// <summary>
        /// Describes an installed VPM desktop client discovered from the OS registry.
        /// </summary>
        internal readonly struct InstalledVpmApp
        {
            /// <summary>Short display name shown on the launcher button (ALCOM or VCC).</summary>
            public readonly string Name;

            /// <summary>Resolved full path to the application executable.</summary>
            public readonly string ExecutablePath;

            /// <summary>True when this application is registered as the default vcc:// handler.</summary>
            public readonly bool IsDefault;

            /// <summary>
            /// Initializes an installed VPM app descriptor.
            /// </summary>
            /// <param name="name">Short display name.</param>
            /// <param name="executablePath">Full path to the executable.</param>
            /// <param name="isDefault">Whether it owns the default vcc:// protocol handler.</param>
            public InstalledVpmApp(string name, string executablePath, bool isDefault)
            {
                Name = name;
                ExecutablePath = executablePath;
                IsDefault = isDefault;
            }
        }

        #endregion

        #region Private State

        /// <summary>Next EditorApplication.timeSinceStartup timestamp for a background poll.</summary>
        private static double _nextCheckTime;

        /// <summary>Active non-blocking HTTP request, or null when idle.</summary>
        private static UnityWebRequest _activeRequest;

        /// <summary>Async operation handle for the active HTTP request.</summary>
        private static UnityWebRequestAsyncOperation _activeOperation;

        /// <summary>Whether the in-flight request was triggered manually by the user.</summary>
        private static bool _activeCheckIsManual;

        #endregion

        #region Initialization

        /// <summary>
        /// Registers the periodic non-blocking update tick on domain reload.
        /// </summary>
        static ConduitUpdateChecker()
        {
            _nextCheckTime = EditorApplication.timeSinceStartup + INITIAL_DELAY_SECONDS;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
        }

        #endregion

        #region Menu Items

        /// <summary>
        /// Forces an immediate live check against the ItsRenji VPM index, bypassing
        /// the 30-minute timer, cached ETag, and skipped/dismissed version latches.
        /// </summary>
        [MenuItem("ItsRenji/Check for Conduit Updates", false, 50)]
        private static void MenuCheckForUpdates()
        {
            StartVersionCheck(true);
        }

        #endregion

        #region Public Helpers

        /// <summary>
        /// Records a version as dismissed for the remainder of the current Unity session
        /// and clears any matching deferred update notification.
        /// </summary>
        /// <param name="version">Version string to mute until Unity restarts.</param>
        internal static void DismissForSession(string version)
        {
            if (string.IsNullOrEmpty(version))
            {
                Debug.LogError($"{LOG_PREFIX} DismissForSession called with an empty version string.");
                return;
            }

            SessionState.SetString(SESSION_DISMISSED_VERSION, version);
            ClearPendingUpdateIfMatching(version);
        }

        /// <summary>
        /// Persists a version as skipped across Unity restarts and clears any matching
        /// deferred update notification.
        /// </summary>
        /// <param name="version">Version string to skip permanently.</param>
        internal static void SkipVersion(string version)
        {
            if (string.IsNullOrEmpty(version))
            {
                Debug.LogError($"{LOG_PREFIX} SkipVersion called with an empty version string.");
                return;
            }

            EditorPrefs.SetString(PREF_SKIPPED_VERSION, version);
            SessionState.SetString(SESSION_DISMISSED_VERSION, version);
            ClearPendingUpdateIfMatching(version);
        }

        /// <summary>
        /// Opens the GitHub release notes page for the specified version.
        /// </summary>
        /// <param name="version">Target release version without a leading 'v'.</param>
        internal static void OpenReleaseNotes(string version)
        {
            if (string.IsNullOrEmpty(version))
            {
                Debug.LogError($"{LOG_PREFIX} OpenReleaseNotes called with an empty version string.");
                return;
            }

            Application.OpenURL(RELEASES_TAG_URL_PREFIX + version);
        }

        /// <summary>
        /// Detects installed VPM desktop apps (ALCOM and VRChat Creator Companion) from the
        /// Windows registry so custom install locations are resolved accurately.
        /// </summary>
        /// <returns>Installed apps ordered with the default vcc:// handler first.</returns>
        internal static List<InstalledVpmApp> DetectInstalledVpmApps()
        {
            List<InstalledVpmApp> apps = new List<InstalledVpmApp>();

#if UNITY_EDITOR_WIN
            string defaultHandlerExe = ReadDefaultVccHandlerExecutable();
            string alcomExe = FindUninstallExecutable("ALCOM", "ALCOM.exe");
            string vccExe = FindUninstallExecutable("VRChat Creator Companion", "CreatorCompanion.exe");

            // Handle portable or non-MSI installs that still registered the vcc:// URI handler.
            if (!string.IsNullOrEmpty(defaultHandlerExe) && File.Exists(defaultHandlerExe))
            {
                string fileName = Path.GetFileName(defaultHandlerExe);
                if (string.IsNullOrEmpty(alcomExe) &&
                    string.Equals(fileName, "ALCOM.exe", StringComparison.OrdinalIgnoreCase))
                {
                    alcomExe = defaultHandlerExe;
                }
                else if (string.IsNullOrEmpty(vccExe) &&
                    string.Equals(fileName, "CreatorCompanion.exe", StringComparison.OrdinalIgnoreCase))
                {
                    vccExe = defaultHandlerExe;
                }
            }

            bool alcomIsDefault = !string.IsNullOrEmpty(alcomExe) &&
                !string.IsNullOrEmpty(defaultHandlerExe) &&
                string.Equals(Path.GetFullPath(alcomExe), Path.GetFullPath(defaultHandlerExe), StringComparison.OrdinalIgnoreCase);

            bool vccIsDefault = !string.IsNullOrEmpty(vccExe) &&
                !string.IsNullOrEmpty(defaultHandlerExe) &&
                string.Equals(Path.GetFullPath(vccExe), Path.GetFullPath(defaultHandlerExe), StringComparison.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(alcomExe))
            {
                apps.Add(new InstalledVpmApp("ALCOM", alcomExe, alcomIsDefault));
            }

            if (!string.IsNullOrEmpty(vccExe))
            {
                apps.Add(new InstalledVpmApp("VCC", vccExe, vccIsDefault));
            }

            // Place whichever app owns the default vcc:// handler first.
            if (apps.Count == 2 && !apps[0].IsDefault && apps[1].IsDefault)
            {
                InstalledVpmApp first = apps[1];
                apps[1] = apps[0];
                apps[0] = first;
            }
#endif

            return apps;
        }

        /// <summary>
        /// Launches a detected VPM desktop application detached from the Unity process.
        /// </summary>
        /// <param name="app">Installed VPM app descriptor to launch.</param>
        internal static void LaunchVpmApp(InstalledVpmApp app)
        {
            if (string.IsNullOrEmpty(app.ExecutablePath) || !File.Exists(app.ExecutablePath))
            {
                Debug.LogError($"{LOG_PREFIX} Cannot launch {app.Name}: executable not found at '{app.ExecutablePath}'.");
                return;
            }

            try
            {
                ProcessStartInfo info = new ProcessStartInfo
                {
                    FileName = app.ExecutablePath,
                    WorkingDirectory = Path.GetDirectoryName(app.ExecutablePath) ?? string.Empty,
                    UseShellExecute = true,
                };
                Process.Start(info);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{LOG_PREFIX} Failed to launch {app.Name} at '{app.ExecutablePath}': {ex.Message}");
            }
        }

        #endregion

        #region Update Loop & HTTP Poll

        /// <summary>
        /// Polls the in-flight request, presents any deferred update notification once the
        /// Unity Editor regains focus, or starts a scheduled background check when idle.
        /// </summary>
        private static void OnEditorUpdate()
        {
            if (_activeOperation != null)
            {
                if (_activeOperation.isDone)
                {
                    CompleteActiveRequest();
                }

                return;
            }

            if (Application.isBatchMode) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

            TryShowPendingUpdate();

            if (EditorApplication.timeSinceStartup < _nextCheckTime) return;

            StartVersionCheck(false);
        }

        /// <summary>
        /// Presents a background update notification that was deferred while Unity was unfocused,
        /// re-validating installed, skipped, and session-dismissed state before opening the window.
        /// </summary>
        private static void TryShowPendingUpdate()
        {
            if (!InternalEditorUtility.isApplicationActive) return;

            string pendingLatest = SessionState.GetString(SESSION_PENDING_LATEST_VERSION, string.Empty);
            if (string.IsNullOrEmpty(pendingLatest)) return;

            string pendingInstalled = SessionState.GetString(SESSION_PENDING_INSTALLED_VERSION, string.Empty);
            ClearPendingUpdate();

            string installed = ReadInstalledVersion();
            if (string.IsNullOrEmpty(installed))
            {
                if (!string.IsNullOrEmpty(pendingInstalled))
                {
                    Debug.LogError($"{LOG_PREFIX} Could not re-read installed Conduit version; falling back to latched version v{pendingInstalled}.");
                    installed = pendingInstalled;
                }
                else
                {
                    Debug.LogError($"{LOG_PREFIX} Could not determine installed Conduit version while presenting deferred update v{pendingLatest}.");
                    return;
                }
            }

            if (CompareSemVer(pendingLatest, installed) <= 0) return;

            string skipped = EditorPrefs.GetString(PREF_SKIPPED_VERSION, string.Empty);
            if (string.Equals(skipped, pendingLatest, StringComparison.Ordinal)) return;

            string sessionDismissed = SessionState.GetString(SESSION_DISMISSED_VERSION, string.Empty);
            if (string.Equals(sessionDismissed, pendingLatest, StringComparison.Ordinal)) return;

            ConduitUpdateWindow.ShowPopup(installed, pendingLatest);
        }

        /// <summary>
        /// Clears any deferred update notification latched while the editor was unfocused.
        /// </summary>
        private static void ClearPendingUpdate()
        {
            SessionState.EraseString(SESSION_PENDING_INSTALLED_VERSION);
            SessionState.EraseString(SESSION_PENDING_LATEST_VERSION);
        }

        /// <summary>
        /// Clears the deferred update latch when it matches the specified version.
        /// </summary>
        /// <param name="version">Version string being dismissed or skipped.</param>
        private static void ClearPendingUpdateIfMatching(string version)
        {
            string pendingLatest = SessionState.GetString(SESSION_PENDING_LATEST_VERSION, string.Empty);
            if (string.Equals(pendingLatest, version, StringComparison.Ordinal))
            {
                ClearPendingUpdate();
            }
        }

        /// <summary>
        /// Starts a non-blocking HTTP GET against the VPM index with a bounded timeout.
        /// </summary>
        /// <param name="manual">True when triggered from the menu; bypasses ETag cache and reports status.</param>
        private static void StartVersionCheck(bool manual)
        {
            if (_activeRequest != null)
            {
                return;
            }

            _nextCheckTime = EditorApplication.timeSinceStartup + POLL_INTERVAL_SECONDS;
            _activeCheckIsManual = manual;

            UnityWebRequest request = UnityWebRequest.Get(VPM_INDEX_URL);
            request.timeout = REQUEST_TIMEOUT_SECONDS;

            if (!manual)
            {
                string cachedEtag = EditorPrefs.GetString(PREF_CACHED_ETAG, string.Empty);
                if (!string.IsNullOrEmpty(cachedEtag))
                {
                    request.SetRequestHeader("If-None-Match", cachedEtag);
                }
            }

            _activeRequest = request;
            _activeOperation = request.SendWebRequest();
        }

        /// <summary>
        /// Processes the completed HTTP response, updates the cached ETag, and either opens the
        /// update window immediately or latches the update in SessionState until Unity regains focus.
        /// </summary>
        private static void CompleteActiveRequest()
        {
            UnityWebRequest request = _activeRequest;
            bool manual = _activeCheckIsManual;

            _activeRequest = null;
            _activeOperation = null;
            _activeCheckIsManual = false;

            if (request == null)
            {
                Debug.LogError($"{LOG_PREFIX} CompleteActiveRequest invoked with a null request.");
                return;
            }

            try
            {
                if (request.responseCode == 304)
                {
                    return;
                }

                if (request.result != UnityWebRequest.Result.Success)
                {
                    // Background checks expect offline or firewalled editors; surface errors only on manual checks.
                    if (manual)
                    {
                        EditorUtility.DisplayDialog(
                            "ItsRenji Conduit",
                            $"Could not check for Conduit updates ({request.responseCode}): {request.error}",
                            "OK");
                    }

                    return;
                }

                string responseEtag = request.GetResponseHeader("ETag");
                if (!string.IsNullOrEmpty(responseEtag))
                {
                    EditorPrefs.SetString(PREF_CACHED_ETAG, responseEtag);
                }

                string installed = ReadInstalledVersion();
                if (string.IsNullOrEmpty(installed))
                {
                    Debug.LogError($"{LOG_PREFIX} Could not determine installed Conduit version.");
                    return;
                }

                string body = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                string latest = ExtractLatestConduitVersion(body);
                if (string.IsNullOrEmpty(latest))
                {
                    Debug.LogError($"{LOG_PREFIX} Could not parse {PACKAGE_NAME} versions from VPM index.");
                    return;
                }

                if (CompareSemVer(latest, installed) <= 0)
                {
                    if (manual)
                    {
                        EditorUtility.DisplayDialog(
                            "ItsRenji Conduit",
                            $"Conduit is up to date (v{installed}).",
                            "OK");
                    }

                    return;
                }

                if (!manual)
                {
                    string skipped = EditorPrefs.GetString(PREF_SKIPPED_VERSION, string.Empty);
                    if (string.Equals(skipped, latest, StringComparison.Ordinal)) return;

                    string sessionDismissed = SessionState.GetString(SESSION_DISMISSED_VERSION, string.Empty);
                    if (string.Equals(sessionDismissed, latest, StringComparison.Ordinal)) return;

                    if (!InternalEditorUtility.isApplicationActive)
                    {
                        SessionState.SetString(SESSION_PENDING_INSTALLED_VERSION, installed);
                        SessionState.SetString(SESSION_PENDING_LATEST_VERSION, latest);
                        return;
                    }
                }

                ClearPendingUpdate();
                ConduitUpdateWindow.ShowPopup(installed, latest);
            }
            finally
            {
                request.Dispose();
            }
        }

        #endregion

        #region Version Parsing

        /// <summary>
        /// Reads the installed Conduit version from PackageManager metadata with a package.json fallback.
        /// </summary>
        /// <returns>The installed version string, or empty if unavailable.</returns>
        internal static string ReadInstalledVersion()
        {
            PackageInfo info = PackageInfo.FindForAssembly(typeof(ConduitUpdateChecker).Assembly);
            if (info != null && !string.IsNullOrEmpty(info.version))
            {
                return info.version;
            }

            TextAsset manifest = AssetDatabase.LoadAssetAtPath<TextAsset>(PACKAGE_JSON_PATH);
            if (manifest == null || string.IsNullOrEmpty(manifest.text))
            {
                return string.Empty;
            }

            try
            {
                JObject obj = JObject.Parse(manifest.text);
                return obj.Value<string>("version") ?? string.Empty;
            }
            catch (Exception ex)
            {
                Debug.LogError($"{LOG_PREFIX} Failed parsing {PACKAGE_JSON_PATH}: {ex.Message}");
                return string.Empty;
            }
        }

        /// <summary>
        /// Extracts the highest published SemVer for com.itsrenji.conduit from a VPM index JSON string.
        /// </summary>
        /// <param name="json">Raw VPM index JSON payload.</param>
        /// <returns>The highest SemVer string found, or empty if parsing failed.</returns>
        private static string ExtractLatestConduitVersion(string json)
        {
            if (string.IsNullOrEmpty(json)) return string.Empty;

            try
            {
                JObject root = JObject.Parse(json);
                JObject versions = root["packages"]?[PACKAGE_NAME]?["versions"] as JObject;
                if (versions == null) return string.Empty;

                string highest = string.Empty;
                foreach (JProperty property in versions.Properties())
                {
                    string candidate = property.Name;
                    if (!SemVerPattern.IsMatch(candidate)) continue;

                    if (string.IsNullOrEmpty(highest) || CompareSemVer(candidate, highest) > 0)
                    {
                        highest = candidate;
                    }
                }

                return highest;
            }
            catch (Exception ex)
            {
                Debug.LogError($"{LOG_PREFIX} Failed parsing VPM index JSON: {ex.Message}");
                return string.Empty;
            }
        }

        /// <summary>
        /// Compares two SemVer strings (major.minor.patch with optional prerelease tag).
        /// Stable releases sort above prereleases of the same core version.
        /// </summary>
        /// <param name="a">First version string.</param>
        /// <param name="b">Second version string.</param>
        /// <returns>Positive if a &gt; b, negative if a &lt; b, zero if equal.</returns>
        private static int CompareSemVer(string a, string b)
        {
            Match ma = SemVerPattern.Match(a ?? string.Empty);
            Match mb = SemVerPattern.Match(b ?? string.Empty);
            if (!ma.Success || !mb.Success)
            {
                return string.CompareOrdinal(a, b);
            }

            for (int i = 1; i <= 3; i++)
            {
                int va = int.Parse(ma.Groups[i].Value);
                int vb = int.Parse(mb.Groups[i].Value);
                if (va != vb) return va.CompareTo(vb);
            }

            string preA = ma.Groups[4].Value;
            string preB = mb.Groups[4].Value;
            bool hasPreA = !string.IsNullOrEmpty(preA);
            bool hasPreB = !string.IsNullOrEmpty(preB);

            if (!hasPreA && !hasPreB) return 0;
            if (!hasPreA) return 1;
            if (!hasPreB) return -1;
            return string.CompareOrdinal(preA, preB);
        }

        #endregion

        #region Windows Registry Detection

#if UNITY_EDITOR_WIN
        /// <summary>
        /// Reads the executable path registered for the vcc:// protocol handler.
        /// </summary>
        /// <returns>The resolved executable path, or empty if unregistered.</returns>
        private static string ReadDefaultVccHandlerExecutable()
        {
            const string subKey = @"Software\Classes\vcc\shell\open\command";
            RegistryKey[] roots = { Registry.CurrentUser, Registry.LocalMachine };

            for (int i = 0; i < roots.Length; i++)
            {
                try
                {
                    using (RegistryKey key = roots[i].OpenSubKey(subKey))
                    {
                        if (key == null) continue;
                        string raw = key.GetValue(string.Empty) as string;
                        string exe = ExtractExecutableFromCommand(raw);
                        if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                        {
                            return exe;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"{LOG_PREFIX} Failed reading vcc:// protocol handler from registry: {ex.Message}");
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// Scans Windows Uninstall registry hives for an installed application and resolves its executable.
        /// </summary>
        /// <param name="displayNamePrefix">Prefix of the Uninstall entry DisplayName.</param>
        /// <param name="expectedExeName">Expected executable file name inside InstallLocation.</param>
        /// <returns>Full path to the existing executable, or empty if not installed.</returns>
        private static string FindUninstallExecutable(string displayNamePrefix, string expectedExeName)
        {
            (RegistryKey Root, string SubKey)[] hives =
            {
                (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
                (Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
                (Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            };

            for (int h = 0; h < hives.Length; h++)
            {
                try
                {
                    using (RegistryKey uninstallKey = hives[h].Root.OpenSubKey(hives[h].SubKey))
                    {
                        if (uninstallKey == null) continue;

                        string[] subKeys = uninstallKey.GetSubKeyNames();
                        for (int i = 0; i < subKeys.Length; i++)
                        {
                            using (RegistryKey entry = uninstallKey.OpenSubKey(subKeys[i]))
                            {
                                if (entry == null) continue;

                                string displayName = entry.GetValue("DisplayName") as string;
                                if (string.IsNullOrEmpty(displayName) ||
                                    !displayName.StartsWith(displayNamePrefix, StringComparison.OrdinalIgnoreCase))
                                {
                                    continue;
                                }

                                string displayIcon = ExtractExecutableFromCommand(entry.GetValue("DisplayIcon") as string);
                                if (!string.IsNullOrEmpty(displayIcon) &&
                                    displayIcon.EndsWith(expectedExeName, StringComparison.OrdinalIgnoreCase) &&
                                    File.Exists(displayIcon))
                                {
                                    return displayIcon;
                                }

                                string installLocation = entry.GetValue("InstallLocation") as string;
                                if (!string.IsNullOrEmpty(installLocation))
                                {
                                    string trimmed = installLocation.Trim().Trim('"');
                                    string candidate = Path.Combine(trimmed, expectedExeName);
                                    if (File.Exists(candidate))
                                    {
                                        return candidate;
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"{LOG_PREFIX} Failed scanning Windows Uninstall registry for {displayNamePrefix}: {ex.Message}");
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// Extracts an executable file path from a Windows registry command or DisplayIcon string.
        /// </summary>
        /// <param name="raw">Raw command string such as "\"C:\\Path\\App.exe\" link \"%1\"".</param>
        /// <returns>The unquoted executable path, or empty if none could be parsed.</returns>
        private static string ExtractExecutableFromCommand(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            string trimmed = raw.Trim();
            if (trimmed.StartsWith("\"", StringComparison.Ordinal))
            {
                int closingQuote = trimmed.IndexOf('"', 1);
                if (closingQuote > 1)
                {
                    return trimmed.Substring(1, closingQuote - 1);
                }
            }

            int commaIndex = trimmed.IndexOf(',');
            if (commaIndex > 0)
            {
                trimmed = trimmed.Substring(0, commaIndex).Trim();
            }

            int exeIndex = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIndex > 0)
            {
                return trimmed.Substring(0, exeIndex + 4);
            }

            return trimmed;
        }
#endif

        #endregion
    }
}
