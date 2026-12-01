/*
SPDX-License-Identifier: LicenseRef-PolyForm-Shield-1.0.0
Copyright (c) 2026 ItsRenji. All rights reserved.

Licensed under the PolyForm Shield License 1.0.0. See LICENSE.md in the Conduit package, or
https://polyformproject.org/licenses/shield/1.0.0
*/

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Reads and configures Cursor / Grok Build's local Desktop Bridge settings so Conduit notices can reach
    /// live Desktop threads even on machines without any other bridge manager installed.
    /// </summary>
    /// <remarks>
    /// Cursor gates its Desktop Bridge behind both a feature flag (<c>desktop_bridge</c>, cached on disk as
    /// <c>cursor.desktopBridge.enabled</c>) and a user setting (<c>cursor/desktopBridgeUserEnabled</c>). Both
    /// live in Cursor's SQLite state database (<c>state.vscdb</c>). Main-process startup reads
    /// <c>cursor.desktopBridge.enabled</c> before the renderer latches feature-flag overrides, which is why
    /// first-time setup requires restarting Cursor twice.
    /// <para>
    /// Database access goes directly through the operating system's native SQLite library
    /// (<c>winsqlite3.dll</c> on Windows, <c>libsqlite3</c> on macOS and Linux) with bounded busy timeouts and
    /// atomic transactions, adding no external runtime dependency. Removal is reference counted against
    /// remaining Conduit entries in <c>~/.cursor/mcp.json</c> and restores prior values only when Conduit was
    /// the tool that changed them.
    /// </para>
    /// </remarks>
    internal static class ConduitCursorDesktopBridge
    {
        #region Constants

        /// <summary>Client display name this installer handles.</summary>
        private const string CLIENT = "Cursor";

        /// <summary>Cached feature-gate key Cursor's main process checks at boot.</summary>
        private const string KEY_FEATURE_GATE = "cursor.desktopBridge.enabled";

        /// <summary>User authorization key for Desktop Bridge access.</summary>
        private const string KEY_USER_ENABLED = "cursor/desktopBridgeUserEnabled";

        /// <summary>Storage key holding local feature-flag overrides.</summary>
        private const string KEY_OVERRIDES = "workbench.experiments.featureFlagOverrides";

        /// <summary>Cached server configuration key read at renderer boot for override eligibility.</summary>
        private const string KEY_SERVER_CONFIG = "cursorai/serverConfig";

        /// <summary>Field in cached server configuration that allows local feature-flag overrides.</summary>
        private const string FIELD_DEV_ELIGIBLE = "isDevDoNotUseForSecretThingsBecauseCanBeSpoofedByUsers";

        /// <summary>Feature gate name that controls Cursor Desktop Bridge.</summary>
        private const string GATE_NAME = "desktop_bridge";

        /// <summary>SQLite busy wait limit so a locked database never blocks the editor thread.</summary>
        private const int BUSY_TIMEOUT_MS = 3000;

        /// <summary>SQLite result code for success.</summary>
        private const int SQLITE_OK = 0;

        /// <summary>SQLite step result indicating a row is ready.</summary>
        private const int SQLITE_ROW = 100;

        /// <summary>SQLite step result indicating execution finished.</summary>
        private const int SQLITE_DONE = 101;

        /// <summary>SQLite flag for read-only database open.</summary>
        private const int SQLITE_OPEN_READONLY = 0x00000001;

        /// <summary>SQLite flag for read-write database open.</summary>
        private const int SQLITE_OPEN_READWRITE = 0x00000002;

        /// <summary>Destructor sentinel telling SQLite to copy bound byte buffers immediately.</summary>
        private static readonly IntPtr SQLITE_TRANSIENT = new IntPtr(-1);

        #endregion

        #region Models

        /// <summary>Observed state of Cursor's Desktop Bridge on this machine.</summary>
        internal sealed class BridgeState
        {
            /// <summary>Whether Cursor's global state database exists on disk.</summary>
            public bool DatabaseFound;

            /// <summary>Whether a verified live Desktop Bridge instance is currently running.</summary>
            public bool LiveBridgeRunning;

            /// <summary>Whether <c>cursor/desktopBridgeUserEnabled</c> is true.</summary>
            public bool UserEnabled;

            /// <summary>Whether <c>cursor.desktopBridge.enabled</c> is true.</summary>
            public bool FeatureGateEnabled;

            /// <summary>Whether an active <c>desktop_bridge</c> feature-flag override is stored.</summary>
            public bool OverrideEnabled;

            /// <summary>Whether cached server config marks local overrides eligible.</summary>
            public bool DevEligible;

            /// <summary>Error message when the state database could not be read, or null on success.</summary>
            public string ReadError;

            /// <summary>True when every Desktop Bridge setting is already enabled in Cursor's state.</summary>
            public bool IsConfigured
            {
                get { return UserEnabled && FeatureGateEnabled && OverrideEnabled && DevEligible; }
            }
        }

        /// <summary>Result of checking or enabling Cursor Desktop Bridge during Connect.</summary>
        internal sealed class InstallOutcome
        {
            /// <summary>Short summary for the window notification bar.</summary>
            public string Message;

            /// <summary>True when the user should be shown the prominent restart-twice warning.</summary>
            public bool NeedsDoubleRestartWarning;
        }

        #endregion

        #region Paths

        /// <summary>Whether this client is the one that uses Cursor Desktop Bridge.</summary>
        /// <param name="client">Client display name as the window's cards spell it.</param>
        /// <returns>True for Cursor only.</returns>
        internal static bool Handles(string client)
        {
            return string.Equals(client, CLIENT, StringComparison.Ordinal);
        }

        /// <summary>Absolute path to Cursor's global state SQLite database.</summary>
        /// <returns>Platform-specific path to <c>state.vscdb</c>.</returns>
        internal static string StateDatabasePath()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, "Cursor", "User", "globalStorage", "state.vscdb");
            }

            if (Directory.Exists(Path.Combine(home, "Library", "Application Support")))
            {
                return Path.Combine(
                    home, "Library", "Application Support", "Cursor", "User", "globalStorage", "state.vscdb");
            }

            return Path.Combine(home, ".config", "Cursor", "User", "globalStorage", "state.vscdb");
        }

        /// <summary>Absolute path to Cursor's user-level MCP configuration file.</summary>
        /// <returns>Path to <c>~/.cursor/mcp.json</c>.</returns>
        private static string McpConfigPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cursor", "mcp.json");
        }

        /// <summary>Absolute path where Conduit stores its pre-change Desktop Bridge snapshot.</summary>
        /// <returns>Path under Conduit's per-user application data folder.</returns>
        private static string BackupPath()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, "ItsRenji", "Conduit", "cursor-desktop-bridge-backup.json");
            }

            if (Directory.Exists(Path.Combine(home, "Library", "Application Support")))
            {
                return Path.Combine(
                    home, "Library", "Application Support", "ItsRenji", "Conduit",
                    "cursor-desktop-bridge-backup.json");
            }

            return Path.Combine(home, ".config", "ItsRenji", "Conduit", "cursor-desktop-bridge-backup.json");
        }

        #endregion

        #region Public operations

        /// <summary>Reads the current Desktop Bridge live status and SQLite settings.</summary>
        /// <returns>Observed bridge state.</returns>
        internal static BridgeState ReadState()
        {
            return ReadState(StateDatabasePath(), true);
        }

        /// <summary>Reads Desktop Bridge state from an explicit database path, for testing and live checks.</summary>
        /// <param name="dbPath">Path to <c>state.vscdb</c>.</param>
        /// <param name="checkLiveBridge">Whether to inspect live Desktop Bridge discovery files.</param>
        /// <returns>Observed bridge state.</returns>
        internal static BridgeState ReadState(string dbPath, bool checkLiveBridge)
        {
            var state = new BridgeState
            {
                LiveBridgeRunning = checkLiveBridge && ConduitCursorInbox.HasLiveBridge(),
                DatabaseFound = !string.IsNullOrEmpty(dbPath) && File.Exists(dbPath),
            };

            if (!state.DatabaseFound) return state;

            IntPtr db;
            string openError;
            if (!TryOpen(dbPath, SQLITE_OPEN_READONLY, out db, out openError))
            {
                state.ReadError = openError;
                return state;
            }

            try
            {
                string userValue;
                if (TryReadKey(db, KEY_USER_ENABLED, out userValue))
                {
                    state.UserEnabled = string.Equals(userValue, "true", StringComparison.OrdinalIgnoreCase);
                }

                string gateValue;
                if (TryReadKey(db, KEY_FEATURE_GATE, out gateValue))
                {
                    state.FeatureGateEnabled = string.Equals(gateValue, "true", StringComparison.OrdinalIgnoreCase);
                }

                string overridesRaw;
                if (TryReadKey(db, KEY_OVERRIDES, out overridesRaw))
                {
                    state.OverrideEnabled = HasActiveDesktopBridgeOverride(overridesRaw);
                }

                string serverConfigRaw;
                if (TryReadKey(db, KEY_SERVER_CONFIG, out serverConfigRaw))
                {
                    state.DevEligible = HasDevEligibility(serverConfigRaw);
                }
            }
            catch (Exception ex)
            {
                state.ReadError = ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                NativeClose(db);
            }

            return state;
        }

        /// <summary>Ensures Cursor Desktop Bridge settings are enabled, detecting prior setup cleanly.</summary>
        /// <param name="client">Client display name.</param>
        /// <returns>Install outcome, or null when this client does not use Cursor Desktop Bridge.</returns>
        internal static InstallOutcome Install(string client)
        {
            if (!Handles(client)) return null;

            string dbPath = StateDatabasePath();
            BridgeState state = ReadState(dbPath, true);
            if (state.LiveBridgeRunning && state.UserEnabled && state.FeatureGateEnabled)
            {
                return new InstallOutcome
                {
                    Message = "Cursor Desktop Bridge is already enabled and running",
                    NeedsDoubleRestartWarning = false,
                };
            }

            if (!state.DatabaseFound)
            {
                return new InstallOutcome
                {
                    Message = "Cursor's state database was not found - open Cursor once, then click Connect again",
                    NeedsDoubleRestartWarning = false,
                };
            }

            if (state.ReadError != null)
            {
                throw new InvalidOperationException("Could not read Cursor's state database: " + state.ReadError);
            }

            if (state.IsConfigured)
            {
                return new InstallOutcome
                {
                    Message = state.LiveBridgeRunning
                        ? "Cursor Desktop Bridge is already enabled and running"
                        : "Cursor Desktop Bridge is enabled - restart Cursor twice if notices are not arriving yet",
                    NeedsDoubleRestartWarning = !state.LiveBridgeRunning,
                };
            }

            EnableInDatabase(dbPath, BackupPath());
            return new InstallOutcome
            {
                Message = "enabled Cursor Desktop Bridge - restart Cursor twice to activate notifications",
                NeedsDoubleRestartWarning = !state.LiveBridgeRunning,
            };
        }

        /// <summary>
        /// Restores Cursor's previous Desktop Bridge settings only when Conduit changed them and no other
        /// Unity project remains connected in Cursor's MCP config.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>What happened, or null when nothing needed restoring.</returns>
        internal static string Remove(string client)
        {
            if (!Handles(client)) return null;

            string backupPath = BackupPath();
            if (!File.Exists(backupPath)) return null;

            JObject mcpConfig;
            string readError;
            if (!TryReadJsonFile(McpConfigPath(), out mcpConfig, out readError))
            {
                return "Cursor Desktop Bridge settings were left in place: " + readError;
            }

            int stillConnected = ConduitBridgeEntryCount(mcpConfig);
            if (stillConnected > 0)
            {
                return "this project's Cursor entry was removed; Cursor Desktop Bridge stays enabled because "
                    + stillConnected + " other project" + (stillConnected == 1 ? " is" : "s are")
                    + " still connected to it";
            }

            string dbPath = StateDatabasePath();
            if (!File.Exists(dbPath))
            {
                try { File.Delete(backupPath); } catch (Exception) { }
                return null;
            }

            RestoreInDatabase(dbPath, backupPath);
            return "restored Cursor's previous Desktop Bridge settings";
        }

        /// <summary>Counts Cursor MCP entries carrying Conduit's project identity header.</summary>
        /// <param name="mcpConfig">Parsed <c>~/.cursor/mcp.json</c> document.</param>
        /// <returns>Number of Conduit entries remaining.</returns>
        internal static int ConduitBridgeEntryCount(JObject mcpConfig)
        {
            if (mcpConfig == null) return 0;

            var servers = mcpConfig[ConduitConnectPlan.ServerMapKeyFor(CLIENT)] as JObject;
            if (servers == null) return 0;

            int count = 0;
            foreach (var pair in servers)
            {
                var entry = pair.Value as JObject;
                if (entry == null) continue;

                var headers = entry["headers"] as JObject;
                if (headers == null) continue;

                foreach (var header in headers)
                {
                    if (!string.Equals(
                            header.Key, ConduitConnectPlan.IDENTITY_HEADER, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    count++;
                    break;
                }
            }

            return count;
        }

        #endregion

        #region Database mutations

        /// <summary>Writes the Desktop Bridge settings atomically and records a first-time backup snapshot.</summary>
        /// <param name="dbPath">Path to <c>state.vscdb</c>.</param>
        /// <param name="backupPath">Path to write the backup snapshot if none exists yet.</param>
        internal static void EnableInDatabase(string dbPath, string backupPath)
        {
            IntPtr db;
            string openError;
            if (!TryOpen(dbPath, SQLITE_OPEN_READWRITE, out db, out openError))
            {
                throw new InvalidOperationException("Could not open Cursor's state database: " + openError);
            }

            try
            {
                string prevUser;
                bool hadUser = TryReadKey(db, KEY_USER_ENABLED, out prevUser);
                string prevGate;
                bool hadGate = TryReadKey(db, KEY_FEATURE_GATE, out prevGate);
                string prevOverridesRaw;
                bool hadOverrides = TryReadKey(db, KEY_OVERRIDES, out prevOverridesRaw);
                string prevServerRaw;
                bool hadServer = TryReadKey(db, KEY_SERVER_CONFIG, out prevServerRaw);

                JObject overrides = ParseObjectOrEmpty(prevOverridesRaw);
                JObject serverConfig = ParseObjectOrNull(prevServerRaw);
                if (serverConfig == null)
                {
                    throw new InvalidOperationException(
                        "Cursor's cached server configuration was not found; open Cursor online once first");
                }

                if (!string.IsNullOrEmpty(backupPath) && !File.Exists(backupPath))
                {
                    var snapshot = new JObject
                    {
                        ["userEnabled"] = FieldSnapshot(hadUser, prevUser),
                        ["featureGateEnabled"] = FieldSnapshot(hadGate, prevGate),
                        ["desktopBridgeOverride"] = TokenSnapshot(overrides, GATE_NAME),
                        ["devEligible"] = TokenSnapshot(serverConfig, FIELD_DEV_ELIGIBLE),
                    };

                    Directory.CreateDirectory(Path.GetDirectoryName(backupPath));
                    File.WriteAllText(
                        backupPath, snapshot.ToString(Formatting.Indented) + Environment.NewLine,
                        new UTF8Encoding(false));
                }

                serverConfig[FIELD_DEV_ELIGIBLE] = true;
                overrides[GATE_NAME] = new JObject
                {
                    ["value"] = true,
                    ["expiresAt"] = JValue.CreateNull(),
                };

                ExecSimple(db, "BEGIN IMMEDIATE");
                try
                {
                    UpsertKey(db, KEY_USER_ENABLED, "true");
                    UpsertKey(db, KEY_FEATURE_GATE, "true");
                    UpsertKey(db, KEY_SERVER_CONFIG, serverConfig.ToString(Formatting.None));
                    UpsertKey(db, KEY_OVERRIDES, overrides.ToString(Formatting.None));
                    ExecSimple(db, "COMMIT");
                }
                catch
                {
                    try { ExecSimple(db, "ROLLBACK"); } catch (Exception) { }
                    throw;
                }
            }
            finally
            {
                NativeClose(db);
            }
        }

        /// <summary>Restores the exact prior fields captured by <see cref="EnableInDatabase"/>.</summary>
        /// <param name="dbPath">Path to <c>state.vscdb</c>.</param>
        /// <param name="backupPath">Path to the backup snapshot.</param>
        internal static void RestoreInDatabase(string dbPath, string backupPath)
        {
            JObject snapshot = JObject.Parse(File.ReadAllText(backupPath, Encoding.UTF8));

            IntPtr db;
            string openError;
            if (!TryOpen(dbPath, SQLITE_OPEN_READWRITE, out db, out openError))
            {
                throw new InvalidOperationException("Could not open Cursor's state database: " + openError);
            }

            try
            {
                string currentOverridesRaw;
                TryReadKey(db, KEY_OVERRIDES, out currentOverridesRaw);
                JObject overrides = ParseObjectOrEmpty(currentOverridesRaw);

                string currentServerRaw;
                TryReadKey(db, KEY_SERVER_CONFIG, out currentServerRaw);
                JObject serverConfig = ParseObjectOrNull(currentServerRaw);

                if (serverConfig != null && (bool?)serverConfig[FIELD_DEV_ELIGIBLE] == true)
                {
                    RestoreToken(serverConfig, FIELD_DEV_ELIGIBLE, snapshot["devEligible"] as JObject);
                }

                var installedOverride = overrides[GATE_NAME] as JObject;
                if (installedOverride != null && (bool?)installedOverride["value"] == true
                    && (installedOverride["expiresAt"] == null || installedOverride["expiresAt"].Type == JTokenType.Null))
                {
                    RestoreToken(overrides, GATE_NAME, snapshot["desktopBridgeOverride"] as JObject);
                }

                ExecSimple(db, "BEGIN IMMEDIATE");
                try
                {
                    RestoreStringKey(db, KEY_USER_ENABLED, snapshot["userEnabled"] as JObject);
                    RestoreStringKey(db, KEY_FEATURE_GATE, snapshot["featureGateEnabled"] as JObject);
                    if (serverConfig != null) UpsertKey(db, KEY_SERVER_CONFIG, serverConfig.ToString(Formatting.None));
                    if (overrides.Count == 0) DeleteKey(db, KEY_OVERRIDES);
                    else UpsertKey(db, KEY_OVERRIDES, overrides.ToString(Formatting.None));
                    ExecSimple(db, "COMMIT");
                }
                catch
                {
                    try { ExecSimple(db, "ROLLBACK"); } catch (Exception) { }
                    throw;
                }
            }
            finally
            {
                NativeClose(db);
            }

            File.Delete(backupPath);
        }

        #endregion

        #region JSON helpers

        /// <summary>Checks whether the overrides JSON carries an active Desktop Bridge entry.</summary>
        /// <param name="raw">Raw JSON text from <c>workbench.experiments.featureFlagOverrides</c>.</param>
        /// <returns>True when the override is true and unexpired.</returns>
        private static bool HasActiveDesktopBridgeOverride(string raw)
        {
            JObject parsed = ParseObjectOrNull(raw);
            var entry = parsed == null ? null : parsed[GATE_NAME] as JObject;
            if (entry == null || (bool?)entry["value"] != true) return false;

            JToken expires = entry["expiresAt"];
            if (expires == null || expires.Type == JTokenType.Null) return true;

            long expiresMs;
            if (long.TryParse(expires.ToString(), out expiresMs))
            {
                return expiresMs > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }

            return false;
        }

        /// <summary>Checks whether cached server config marks local overrides eligible.</summary>
        /// <param name="raw">Raw JSON text from <c>cursorai/serverConfig</c>.</param>
        /// <returns>True when the eligibility flag is true.</returns>
        private static bool HasDevEligibility(string raw)
        {
            JObject parsed = ParseObjectOrNull(raw);
            return parsed != null && (bool?)parsed[FIELD_DEV_ELIGIBLE] == true;
        }

        /// <summary>Parses a JSON object or returns null when absent or malformed.</summary>
        /// <param name="raw">Raw JSON text.</param>
        /// <returns>Parsed object or null.</returns>
        private static JObject ParseObjectOrNull(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            try { return JObject.Parse(raw); }
            catch (Exception) { return null; }
        }

        /// <summary>Parses a JSON object or returns an empty object when absent or malformed.</summary>
        /// <param name="raw">Raw JSON text.</param>
        /// <returns>Parsed or empty object.</returns>
        private static JObject ParseObjectOrEmpty(string raw)
        {
            return ParseObjectOrNull(raw) ?? new JObject();
        }

        /// <summary>Captures presence and value of a string row in <c>ItemTable</c>.</summary>
        /// <param name="present">Whether the key existed.</param>
        /// <param name="value">Existing string value.</param>
        /// <returns>Snapshot object.</returns>
        private static JObject FieldSnapshot(bool present, string value)
        {
            var snap = new JObject { ["present"] = present };
            if (present) snap["value"] = value;
            return snap;
        }

        /// <summary>Captures presence and value of one property inside a JSON object.</summary>
        /// <param name="owner">Object to inspect.</param>
        /// <param name="key">Property name.</param>
        /// <returns>Snapshot object.</returns>
        private static JObject TokenSnapshot(JObject owner, string key)
        {
            JToken existing = owner[key];
            if (existing == null) return new JObject { ["present"] = false };
            return new JObject { ["present"] = true, ["value"] = existing.DeepClone() };
        }

        /// <summary>Restores one JSON property from its snapshot.</summary>
        /// <param name="owner">Target object.</param>
        /// <param name="key">Property name.</param>
        /// <param name="snapshot">Captured snapshot.</param>
        private static void RestoreToken(JObject owner, string key, JObject snapshot)
        {
            if (snapshot != null && (bool?)snapshot["present"] == true) owner[key] = snapshot["value"].DeepClone();
            else owner.Remove(key);
        }

        /// <summary>Restores one <c>ItemTable</c> string row from its snapshot.</summary>
        /// <param name="db">Open SQLite handle.</param>
        /// <param name="key">Row key.</param>
        /// <param name="snapshot">Captured snapshot.</param>
        private static void RestoreStringKey(IntPtr db, string key, JObject snapshot)
        {
            if (snapshot != null && (bool?)snapshot["present"] == true)
            {
                UpsertKey(db, key, (string)snapshot["value"] ?? string.Empty);
            }
            else
            {
                DeleteKey(db, key);
            }
        }

        /// <summary>Reads one JSON file, treating absence as an empty object and malformed JSON as an error.</summary>
        /// <param name="path">Absolute file path.</param>
        /// <param name="document">Receives the parsed object.</param>
        /// <param name="error">Receives the read or parse error.</param>
        /// <returns>True on success.</returns>
        private static bool TryReadJsonFile(string path, out JObject document, out string error)
        {
            document = null;
            error = null;
            if (!File.Exists(path))
            {
                document = new JObject();
                return true;
            }

            string raw;
            try { raw = File.ReadAllText(path, Encoding.UTF8); }
            catch (Exception ex) { error = "it could not be read (" + ex.Message + ")"; return false; }

            try { document = JObject.Parse(raw); return true; }
            catch (Exception ex)
            {
                error = "it is not valid JSON (" + ex.Message + "), so it was left untouched";
                return false;
            }
        }

        #endregion

        #region Native SQLite

        /// <summary>Encodes a string as null-terminated UTF-8 bytes for SQLite C APIs.</summary>
        /// <param name="value">Managed string.</param>
        /// <returns>Null-terminated UTF-8 byte array.</returns>
        private static byte[] Utf8Z(string value)
        {
            byte[] encoded = Encoding.UTF8.GetBytes(value ?? string.Empty);
            var terminated = new byte[encoded.Length + 1];
            Buffer.BlockCopy(encoded, 0, terminated, 0, encoded.Length);
            return terminated;
        }

        /// <summary>Opens a SQLite database with a bounded busy timeout.</summary>
        /// <param name="path">Database file path.</param>
        /// <param name="flags">SQLite open flags.</param>
        /// <param name="db">Receives the open handle.</param>
        /// <param name="error">Receives why the open failed.</param>
        /// <returns>True on success.</returns>
        private static bool TryOpen(string path, int flags, out IntPtr db, out string error)
        {
            db = IntPtr.Zero;
            error = null;
            try
            {
                int rc = NativeOpen(Utf8Z(path), out db, flags);
                if (rc != SQLITE_OK)
                {
                    error = "SQLite open failed (" + rc + (db != IntPtr.Zero ? ": " + NativeErrMsg(db) : string.Empty) + ")";
                    if (db != IntPtr.Zero) NativeClose(db);
                    db = IntPtr.Zero;
                    return false;
                }

                NativeBusyTimeout(db, BUSY_TIMEOUT_MS);
                return true;
            }
            catch (DllNotFoundException ex)
            {
                error = "system SQLite library was not found (" + ex.Message + ")";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                if (db != IntPtr.Zero) NativeClose(db);
                db = IntPtr.Zero;
                return false;
            }
        }

        /// <summary>Reads one text value from Cursor's <c>ItemTable</c>.</summary>
        /// <param name="db">Open SQLite handle.</param>
        /// <param name="key">Key to look up.</param>
        /// <param name="value">Receives the stored value when present.</param>
        /// <returns>True when a row was found.</returns>
        private static bool TryReadKey(IntPtr db, string key, out string value)
        {
            value = null;
            IntPtr stmt;
            int rc = NativePrepare(db, Utf8Z("SELECT value FROM ItemTable WHERE key = ?1"), out stmt);
            if (rc != SQLITE_OK)
            {
                throw new InvalidOperationException("SQLite prepare failed (" + rc + "): " + NativeErrMsg(db));
            }

            try
            {
                byte[] keyBytes = Encoding.UTF8.GetBytes(key);
                rc = NativeBindText(stmt, 1, keyBytes, keyBytes.Length);
                if (rc != SQLITE_OK)
                {
                    throw new InvalidOperationException("SQLite bind failed (" + rc + "): " + NativeErrMsg(db));
                }

                rc = NativeStep(stmt);
                if (rc != SQLITE_ROW) return false;

                IntPtr ptr = NativeColumnText(stmt, 0);
                int len = NativeColumnBytes(stmt, 0);
                if (ptr == IntPtr.Zero || len <= 0)
                {
                    value = string.Empty;
                    return true;
                }

                var buffer = new byte[len];
                Marshal.Copy(ptr, buffer, 0, len);
                value = Encoding.UTF8.GetString(buffer);
                return true;
            }
            finally
            {
                NativeFinalize(stmt);
            }
        }

        /// <summary>Inserts or updates one row in <c>ItemTable</c>.</summary>
        /// <param name="db">Open writable SQLite handle.</param>
        /// <param name="key">Row key.</param>
        /// <param name="value">String value to store.</param>
        private static void UpsertKey(IntPtr db, string key, string value)
        {
            IntPtr stmt;
            int rc = NativePrepare(
                db,
                Utf8Z("INSERT INTO ItemTable(key, value) VALUES (?1, ?2) ON CONFLICT(key) DO UPDATE SET value = excluded.value"),
                out stmt);
            if (rc != SQLITE_OK)
            {
                throw new InvalidOperationException("SQLite prepare upsert failed (" + rc + "): " + NativeErrMsg(db));
            }

            try
            {
                byte[] keyBytes = Encoding.UTF8.GetBytes(key);
                byte[] valBytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
                rc = NativeBindText(stmt, 1, keyBytes, keyBytes.Length);
                if (rc != SQLITE_OK) throw new InvalidOperationException("SQLite bind key failed: " + NativeErrMsg(db));

                rc = NativeBindText(stmt, 2, valBytes, valBytes.Length);
                if (rc != SQLITE_OK) throw new InvalidOperationException("SQLite bind value failed: " + NativeErrMsg(db));

                rc = NativeStep(stmt);
                if (rc != SQLITE_DONE)
                {
                    throw new InvalidOperationException("SQLite upsert failed (" + rc + "): " + NativeErrMsg(db));
                }
            }
            finally
            {
                NativeFinalize(stmt);
            }
        }

        /// <summary>Deletes one row from <c>ItemTable</c>.</summary>
        /// <param name="db">Open writable SQLite handle.</param>
        /// <param name="key">Row key.</param>
        private static void DeleteKey(IntPtr db, string key)
        {
            IntPtr stmt;
            int rc = NativePrepare(db, Utf8Z("DELETE FROM ItemTable WHERE key = ?1"), out stmt);
            if (rc != SQLITE_OK)
            {
                throw new InvalidOperationException("SQLite prepare delete failed (" + rc + "): " + NativeErrMsg(db));
            }

            try
            {
                byte[] keyBytes = Encoding.UTF8.GetBytes(key);
                rc = NativeBindText(stmt, 1, keyBytes, keyBytes.Length);
                if (rc != SQLITE_OK) throw new InvalidOperationException("SQLite bind delete failed: " + NativeErrMsg(db));

                rc = NativeStep(stmt);
                if (rc != SQLITE_DONE)
                {
                    throw new InvalidOperationException("SQLite delete failed (" + rc + "): " + NativeErrMsg(db));
                }
            }
            finally
            {
                NativeFinalize(stmt);
            }
        }

        /// <summary>Executes one parameterless SQL statement such as a transaction boundary.</summary>
        /// <param name="db">Open SQLite handle.</param>
        /// <param name="sql">SQL text.</param>
        private static void ExecSimple(IntPtr db, string sql)
        {
            IntPtr stmt;
            int rc = NativePrepare(db, Utf8Z(sql), out stmt);
            if (rc != SQLITE_OK)
            {
                throw new InvalidOperationException("SQLite prepare failed (" + rc + "): " + NativeErrMsg(db));
            }

            try
            {
                rc = NativeStep(stmt);
                if (rc != SQLITE_DONE)
                {
                    throw new InvalidOperationException("SQLite exec failed (" + rc + "): " + NativeErrMsg(db));
                }
            }
            finally
            {
                NativeFinalize(stmt);
            }
        }

        /// <summary>Whether this editor runs on Windows (selecting <c>winsqlite3.dll</c>).</summary>
        private static bool IsWindows
        {
            get { return Environment.OSVersion.Platform == PlatformID.Win32NT; }
        }

        /// <summary>Dispatches <c>sqlite3_open_v2</c> to the platform's native SQLite library.</summary>
        /// <param name="path">Null-terminated UTF-8 path.</param>
        /// <param name="db">Receives handle.</param>
        /// <param name="flags">Open flags.</param>
        /// <returns>SQLite status code.</returns>
        private static int NativeOpen(byte[] path, out IntPtr db, int flags)
        {
            return IsWindows
                ? WindowsSqlite.sqlite3_open_v2(path, out db, flags, IntPtr.Zero)
                : UnixSqlite.sqlite3_open_v2(path, out db, flags, IntPtr.Zero);
        }

        /// <summary>Dispatches <c>sqlite3_close_v2</c> to the platform's native SQLite library.</summary>
        /// <param name="db">Database handle.</param>
        private static void NativeClose(IntPtr db)
        {
            if (db == IntPtr.Zero) return;
            if (IsWindows) WindowsSqlite.sqlite3_close_v2(db);
            else UnixSqlite.sqlite3_close_v2(db);
        }

        /// <summary>Dispatches <c>sqlite3_busy_timeout</c> to the platform's native SQLite library.</summary>
        /// <param name="db">Database handle.</param>
        /// <param name="ms">Timeout in milliseconds.</param>
        private static void NativeBusyTimeout(IntPtr db, int ms)
        {
            if (IsWindows) WindowsSqlite.sqlite3_busy_timeout(db, ms);
            else UnixSqlite.sqlite3_busy_timeout(db, ms);
        }

        /// <summary>Dispatches <c>sqlite3_prepare_v2</c> to the platform's native SQLite library.</summary>
        /// <param name="db">Database handle.</param>
        /// <param name="sql">Null-terminated UTF-8 SQL.</param>
        /// <param name="stmt">Receives statement handle.</param>
        /// <returns>SQLite status code.</returns>
        private static int NativePrepare(IntPtr db, byte[] sql, out IntPtr stmt)
        {
            IntPtr tail;
            return IsWindows
                ? WindowsSqlite.sqlite3_prepare_v2(db, sql, -1, out stmt, out tail)
                : UnixSqlite.sqlite3_prepare_v2(db, sql, -1, out stmt, out tail);
        }

        /// <summary>Dispatches <c>sqlite3_bind_text</c> to the platform's native SQLite library.</summary>
        /// <param name="stmt">Statement handle.</param>
        /// <param name="index">1-based parameter index.</param>
        /// <param name="value">UTF-8 bytes.</param>
        /// <param name="length">Byte length.</param>
        /// <returns>SQLite status code.</returns>
        private static int NativeBindText(IntPtr stmt, int index, byte[] value, int length)
        {
            return IsWindows
                ? WindowsSqlite.sqlite3_bind_text(stmt, index, value, length, SQLITE_TRANSIENT)
                : UnixSqlite.sqlite3_bind_text(stmt, index, value, length, SQLITE_TRANSIENT);
        }

        /// <summary>Dispatches <c>sqlite3_step</c> to the platform's native SQLite library.</summary>
        /// <param name="stmt">Statement handle.</param>
        /// <returns>SQLite status code.</returns>
        private static int NativeStep(IntPtr stmt)
        {
            return IsWindows ? WindowsSqlite.sqlite3_step(stmt) : UnixSqlite.sqlite3_step(stmt);
        }

        /// <summary>Dispatches <c>sqlite3_column_text</c> to the platform's native SQLite library.</summary>
        /// <param name="stmt">Statement handle.</param>
        /// <param name="col">0-based column index.</param>
        /// <returns>Pointer to UTF-8 text.</returns>
        private static IntPtr NativeColumnText(IntPtr stmt, int col)
        {
            return IsWindows
                ? WindowsSqlite.sqlite3_column_text(stmt, col)
                : UnixSqlite.sqlite3_column_text(stmt, col);
        }

        /// <summary>Dispatches <c>sqlite3_column_bytes</c> to the platform's native SQLite library.</summary>
        /// <param name="stmt">Statement handle.</param>
        /// <param name="col">0-based column index.</param>
        /// <returns>Byte length.</returns>
        private static int NativeColumnBytes(IntPtr stmt, int col)
        {
            return IsWindows
                ? WindowsSqlite.sqlite3_column_bytes(stmt, col)
                : UnixSqlite.sqlite3_column_bytes(stmt, col);
        }

        /// <summary>Dispatches <c>sqlite3_finalize</c> to the platform's native SQLite library.</summary>
        /// <param name="stmt">Statement handle.</param>
        private static void NativeFinalize(IntPtr stmt)
        {
            if (stmt == IntPtr.Zero) return;
            if (IsWindows) WindowsSqlite.sqlite3_finalize(stmt);
            else UnixSqlite.sqlite3_finalize(stmt);
        }

        /// <summary>Reads the latest UTF-8 error message from a SQLite handle.</summary>
        /// <param name="db">Database handle.</param>
        /// <returns>Error text, or an empty string.</returns>
        private static string NativeErrMsg(IntPtr db)
        {
            IntPtr ptr = IsWindows ? WindowsSqlite.sqlite3_errmsg(db) : UnixSqlite.sqlite3_errmsg(db);
            return ptr == IntPtr.Zero ? string.Empty : (Marshal.PtrToStringAnsi(ptr) ?? string.Empty);
        }

        /// <summary>Windows built-in SQLite exports from <c>winsqlite3.dll</c>.</summary>
        private static class WindowsSqlite
        {
            /// <summary>Native library name shipped with Windows 10 and 11.</summary>
            private const string LIB = "winsqlite3.dll";

            /// <summary>Opens a database connection.</summary>
            /// <param name="filename">UTF-8 path.</param>
            /// <param name="db">Receives handle.</param>
            /// <param name="flags">Open flags.</param>
            /// <param name="zVfs">Optional VFS name.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr zVfs);

            /// <summary>Closes a database connection.</summary>
            /// <param name="db">Database handle.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_close_v2(IntPtr db);

            /// <summary>Sets the busy handler timeout.</summary>
            /// <param name="db">Database handle.</param>
            /// <param name="ms">Timeout in milliseconds.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_busy_timeout(IntPtr db, int ms);

            /// <summary>Compiles one SQL statement.</summary>
            /// <param name="db">Database handle.</param>
            /// <param name="sql">UTF-8 SQL.</param>
            /// <param name="nByte">Byte length or -1.</param>
            /// <param name="stmt">Receives statement handle.</param>
            /// <param name="tail">Receives unused tail pointer.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_prepare_v2(
                IntPtr db, byte[] sql, int nByte, out IntPtr stmt, out IntPtr tail);

            /// <summary>Binds a UTF-8 text parameter.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <param name="index">1-based index.</param>
            /// <param name="val">UTF-8 bytes.</param>
            /// <param name="nBytes">Byte length.</param>
            /// <param name="destructor">Destructor sentinel.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_bind_text(
                IntPtr stmt, int index, byte[] val, int nBytes, IntPtr destructor);

            /// <summary>Advances a compiled statement.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_step(IntPtr stmt);

            /// <summary>Returns a pointer to UTF-8 text in a result column.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <param name="col">0-based column index.</param>
            /// <returns>Pointer to UTF-8 bytes.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);

            /// <summary>Returns the UTF-8 byte length of a result column.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <param name="col">0-based column index.</param>
            /// <returns>Byte length.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_column_bytes(IntPtr stmt, int col);

            /// <summary>Finalizes a compiled statement.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_finalize(IntPtr stmt);

            /// <summary>Returns the latest error message pointer.</summary>
            /// <param name="db">Database handle.</param>
            /// <returns>Pointer to null-terminated message.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern IntPtr sqlite3_errmsg(IntPtr db);
        }

        /// <summary>macOS and Linux system SQLite exports from <c>libsqlite3</c>.</summary>
        private static class UnixSqlite
        {
            /// <summary>Native library name resolved by Mono on macOS and Linux.</summary>
            private const string LIB = "sqlite3";

            /// <summary>Opens a database connection.</summary>
            /// <param name="filename">UTF-8 path.</param>
            /// <param name="db">Receives handle.</param>
            /// <param name="flags">Open flags.</param>
            /// <param name="zVfs">Optional VFS name.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr zVfs);

            /// <summary>Closes a database connection.</summary>
            /// <param name="db">Database handle.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_close_v2(IntPtr db);

            /// <summary>Sets the busy handler timeout.</summary>
            /// <param name="db">Database handle.</param>
            /// <param name="ms">Timeout in milliseconds.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_busy_timeout(IntPtr db, int ms);

            /// <summary>Compiles one SQL statement.</summary>
            /// <param name="db">Database handle.</param>
            /// <param name="sql">UTF-8 SQL.</param>
            /// <param name="nByte">Byte length or -1.</param>
            /// <param name="stmt">Receives statement handle.</param>
            /// <param name="tail">Receives unused tail pointer.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_prepare_v2(
                IntPtr db, byte[] sql, int nByte, out IntPtr stmt, out IntPtr tail);

            /// <summary>Binds a UTF-8 text parameter.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <param name="index">1-based index.</param>
            /// <param name="val">UTF-8 bytes.</param>
            /// <param name="nBytes">Byte length.</param>
            /// <param name="destructor">Destructor sentinel.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_bind_text(
                IntPtr stmt, int index, byte[] val, int nBytes, IntPtr destructor);

            /// <summary>Advances a compiled statement.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_step(IntPtr stmt);

            /// <summary>Returns a pointer to UTF-8 text in a result column.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <param name="col">0-based column index.</param>
            /// <returns>Pointer to UTF-8 bytes.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);

            /// <summary>Returns the UTF-8 byte length of a result column.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <param name="col">0-based column index.</param>
            /// <returns>Byte length.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_column_bytes(IntPtr stmt, int col);

            /// <summary>Finalizes a compiled statement.</summary>
            /// <param name="stmt">Statement handle.</param>
            /// <returns>SQLite status code.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern int sqlite3_finalize(IntPtr stmt);

            /// <summary>Returns the latest error message pointer.</summary>
            /// <param name="db">Database handle.</param>
            /// <returns>Pointer to null-terminated message.</returns>
            [DllImport(LIB, CallingConvention = CallingConvention.Cdecl)]
            internal static extern IntPtr sqlite3_errmsg(IntPtr db);
        }

        #endregion
    }
}
