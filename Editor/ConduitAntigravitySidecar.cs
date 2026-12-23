/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Installs the Antigravity delivery bridge that lets a notice outlive the call that produced it.
    /// </summary>
    /// <remarks>
    /// Antigravity 2.35 keeps its language-server credential out of reach: the token arrives on that process's
    /// stdin rather than on its command line, and its own page serves an empty token, so the Connect endpoint
    /// Conduit used to call answers 401. The supported route is a sidecar Antigravity launches and restarts
    /// itself, which is handed the language-server address, its CSRF token and the agentapi executable in its
    /// environment. Conduit installs that sidecar and writes one line per notice to its pipe.
    /// <para>
    /// The sidecar directory is Conduit's own, beside any other tool's, and removal unregisters and deletes it
    /// only once no Conduit MCP entry remains in Antigravity's config, leaving every other tool's sidecar alone.
    /// The local secret in that directory proves a request came from Conduit on this machine; the bridge refuses
    /// everything else.
    /// </para>
    /// </remarks>
    internal static class ConduitAntigravitySidecar
    {
        #region Constants

        /// <summary>The only client this installs for.</summary>
        private const string CLIENT = "Antigravity";

        /// <summary>Folder Conduit owns under Antigravity's sidecar directory.</summary>
        private const string SIDECAR_ID = "conduit";

        /// <summary>Source file that becomes the bridge implementation.</summary>
        private const string BRIDGE_SOURCE = "antigravity-bridge.mjs";

        /// <summary>Installed name for the bridge implementation.</summary>
        private const string BRIDGE_TARGET = "bridge.mjs";

        /// <summary>Source file that becomes the sidecar descriptor.</summary>
        private const string DESCRIPTOR_SOURCE = "antigravity-sidecar.json";

        /// <summary>Installed name for the sidecar descriptor.</summary>
        private const string DESCRIPTOR_TARGET = "sidecar.json";

        /// <summary>File holding the local secret the bridge checks every request against.</summary>
        private const string SECRET_FILE = "bridge.secret";

        /// <summary>Antigravity's MCP server configuration file, used to count projects still connected.</summary>
        private const string MCP_CONFIG_FILE = "mcp_config.json";

        /// <summary>Schema version written into Conduit's entry in Antigravity's config.</summary>
        private const int SCHEMA_VERSION = 1;

        #endregion

        #region Paths

        /// <summary>Whether this client is the one that takes a delivery sidecar.</summary>
        /// <param name="client">Client display name as the window's cards spell it.</param>
        /// <returns>True for Antigravity only.</returns>
        internal static bool Handles(string client)
        {
            return string.Equals(client, CLIENT, StringComparison.Ordinal);
        }

        /// <summary>Antigravity's configuration directory.</summary>
        /// <returns>Absolute path.</returns>
        private static string ConfigDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "config");
        }

        /// <summary>Antigravity's own configuration file, which enables sidecars.</summary>
        /// <returns>Absolute path.</returns>
        private static string ConfigPath()
        {
            return Path.Combine(ConfigDir(), "config.json");
        }

        /// <summary>Antigravity's MCP server configuration file.</summary>
        /// <returns>Absolute path.</returns>
        private static string McpConfigPath()
        {
            return Path.Combine(ConfigDir(), MCP_CONFIG_FILE);
        }

        /// <summary>Conduit's sidecar directory.</summary>
        /// <returns>Absolute path.</returns>
        private static string SidecarDir()
        {
            return Path.Combine(ConfigDir(), "sidecars", SIDECAR_ID);
        }

        /// <summary>Folder holding the bridge sources shipped in this package.</summary>
        /// <returns>Absolute folder, or an empty string when Conduit's own folder cannot be found.</returns>
        private static string SourceDir()
        {
            string root = ConduitSkills.ConduitRoot();
            return root.Length == 0 ? string.Empty : root + "/Harness";
        }

        #endregion

        #region Install and remove

        /// <summary>Installs and enables the delivery sidecar, reporting what actually changed.</summary>
        /// <param name="client">Client display name.</param>
        /// <returns>What happened, or null when this client takes no sidecar.</returns>
        internal static string Install(string client)
        {
            if (!Handles(client)) return null;

            string sourceDir = SourceDir();
            if (sourceDir.Length == 0)
            {
                return "the Antigravity delivery sidecar was NOT installed: Conduit's own folder could not be "
                    + "resolved, so there was nothing to copy";
            }

            string[] required = { BRIDGE_SOURCE, DESCRIPTOR_SOURCE };
            foreach (string file in required)
            {
                if (!File.Exists(Path.Combine(sourceDir, file)))
                {
                    return "the Antigravity delivery sidecar was NOT installed: " + file + " is missing from "
                        + "this Conduit install, so the bridge would fail at load";
                }
            }

            bool filesChanged;
            try
            {
                Directory.CreateDirectory(SidecarDir());
                filesChanged = CopyIfChanged(Path.Combine(sourceDir, BRIDGE_SOURCE), Path.Combine(SidecarDir(), BRIDGE_TARGET));
                filesChanged |= CopyIfChanged(Path.Combine(sourceDir, DESCRIPTOR_SOURCE), Path.Combine(SidecarDir(), DESCRIPTOR_TARGET));
                EnsureSecret();
            }
            catch (Exception ex)
            {
                return "the Antigravity delivery sidecar was NOT installed: " + ex.GetType().Name + ": " + ex.Message;
            }

            bool configChanged;
            string configError;
            if (!Enable(out configChanged, out configError))
            {
                return "the Antigravity delivery sidecar files were written but NOT enabled: " + configError;
            }

            if (!filesChanged && !configChanged)
            {
                return "the Antigravity delivery sidecar was already installed and enabled";
            }

            // Antigravity reads its sidecar list at start, so the new bridge starts with the next launch.
            return (configChanged ? "installed" : "updated")
                + " the Antigravity delivery sidecar - restart Antigravity once so it loads";
        }

        /// <summary>
        /// Unregisters and deletes the shared sidecar, but only once no project is still connected.
        /// </summary>
        /// <remarks>
        /// Called after this project's own MCP entry has already been removed, so the remaining count in
        /// Antigravity's MCP config answers for the other projects rather than including this one.
        /// </remarks>
        /// <param name="client">Client display name.</param>
        /// <returns>What happened, or null when this client takes no sidecar.</returns>
        internal static string Remove(string client)
        {
            if (!Handles(client)) return null;

            JObject mcpConfig;
            string mcpReadError;
            if (!TryReadJsonFile(McpConfigPath(), out mcpConfig, out mcpReadError))
            {
                return "the Antigravity delivery sidecar was left in place: " + mcpReadError;
            }

            // The other projects' entries are the reference count. Leaving the shared sidecar registered while
            // any remain prevents removing one project from silently breaking delivery for every other project.
            int stillConnected = ConduitBridgeEntryCount(mcpConfig);
            if (stillConnected > 0)
            {
                return "this project's Antigravity entry was removed; the shared delivery sidecar stays because "
                    + stillConnected + " other project" + (stillConnected == 1 ? " is" : "s are")
                    + " still connected to it";
            }

            bool removedEntry;
            string configError;
            if (!Disable(out removedEntry, out configError))
            {
                return "the Antigravity delivery sidecar was left in place: " + configError;
            }

            bool removedFiles = false;
            string directory = SidecarDir();
            try
            {
                if (Directory.Exists(directory))
                {
                    // Refused unless the path is exactly the folder this class builds, so a recursive delete
                    // driven by a path composed elsewhere cannot reach somebody else's sidecar.
                    string expected = Path.GetFullPath(Path.Combine(ConfigDir(), "sidecars", SIDECAR_ID));
                    if (!string.Equals(Path.GetFullPath(directory), expected, StringComparison.OrdinalIgnoreCase))
                    {
                        return "the Antigravity sidecar entry was removed, but its folder was left alone: the "
                            + "path did not resolve to Conduit's own folder";
                    }

                    Directory.Delete(directory, true);
                    removedFiles = true;
                }
            }
            catch (Exception ex)
            {
                return "the Antigravity sidecar entry was removed but its folder could not be deleted: " + ex.Message;
            }

            if (!removedEntry && !removedFiles) return "no Antigravity delivery sidecar to remove";

            return "removed the Antigravity delivery sidecar - restart Antigravity once so it stops loading";
        }

        #endregion

        #region Files

        /// <summary>Copies one file only when its bytes differ, so a reinstall writes nothing.</summary>
        /// <param name="source">Source file.</param>
        /// <param name="target">Installed file.</param>
        /// <returns>True when the target was written.</returns>
        private static bool CopyIfChanged(string source, string target)
        {
            byte[] wanted = File.ReadAllBytes(source);
            if (File.Exists(target) && SameBytes(File.ReadAllBytes(target), wanted)) return false;
            File.WriteAllBytes(target, wanted);
            return true;
        }

        /// <summary>
        /// Creates the local secret once.
        /// </summary>
        /// <remarks>
        /// Never regenerated on install: a running bridge holds the value it read at start, and a new secret
        /// would refuse every notice from the editor until Antigravity restarts the sidecar.
        /// </remarks>
        private static void EnsureSecret()
        {
            string path = Path.Combine(SidecarDir(), SECRET_FILE);
            if (File.Exists(path)) return;

            byte[] value = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(value);

            var text = new StringBuilder(value.Length * 2 + 1);
            foreach (byte item in value) text.Append(item.ToString("x2"));
            text.Append('\n');

            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        /// <summary>Compares two files byte for byte.</summary>
        /// <param name="left">First content.</param>
        /// <param name="right">Second content.</param>
        /// <returns>True when identical.</returns>
        private static bool SameBytes(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index]) return false;
            }

            return true;
        }

        #endregion

        #region Configuration

        /// <summary>Enables Conduit's sidecar in Antigravity's config, preserving everything else.</summary>
        /// <param name="changed">Receives whether the file was modified.</param>
        /// <param name="error">Receives why it could not be done.</param>
        /// <returns>True when the entry is enabled afterwards.</returns>
        private static bool Enable(out bool changed, out string error)
        {
            changed = false;
            JObject config;
            if (!TryReadConfig(out config, out error)) return false;

            var sidecars = config["sidecars"] as JObject;
            if (sidecars == null)
            {
                sidecars = new JObject();
                config["sidecars"] = sidecars;
            }

            string projectId = ExistingProjectId(sidecars);
            JObject current = sidecars[SIDECAR_ID] as JObject;
            var wanted = new JObject { ["enabled"] = true, ["schemaVersion"] = SCHEMA_VERSION };
            if (projectId.Length > 0) wanted["projectId"] = projectId;

            if (current != null && JToken.DeepEquals(current, wanted)) return true;

            // Assigned, never replacing the map: every other tool's sidecar lives in this same object.
            sidecars[SIDECAR_ID] = wanted;
            if (!TryWriteConfig(config, out error)) return false;

            changed = true;
            return true;
        }

        /// <summary>Removes only Conduit's own sidecar entry.</summary>
        /// <param name="changed">Receives whether the file was modified.</param>
        /// <param name="error">Receives why it could not be done.</param>
        /// <returns>True when the entry is absent afterwards.</returns>
        private static bool Disable(out bool changed, out string error)
        {
            changed = false;
            JObject config;
            if (!TryReadConfig(out config, out error)) return false;

            var sidecars = config["sidecars"] as JObject;
            if (sidecars == null || sidecars[SIDECAR_ID] == null) return true;

            sidecars.Remove(SIDECAR_ID);
            if (sidecars.Count == 0) config.Remove("sidecars");
            if (!TryWriteConfig(config, out error)) return false;

            changed = true;
            return true;
        }

        /// <summary>
        /// Reuses the project this machine already runs sidecars under, so nothing has to be invented.
        /// </summary>
        /// <param name="sidecars">The config's sidecar map.</param>
        /// <returns>An existing project id, or an empty string.</returns>
        private static string ExistingProjectId(JObject sidecars)
        {
            foreach (JToken entry in sidecars.Values())
            {
                var value = entry["projectId"] as JValue;
                if (value == null) continue;
                string id = value.Value as string;
                if (!string.IsNullOrEmpty(id)) return id;
            }

            return string.Empty;
        }

        /// <summary>
        /// Reads Antigravity's MCP config and returns how many Conduit bridge entries remain registered.
        /// Used as the shared reference count by the delivery sidecar, global skills, and doc-gate hook.
        /// </summary>
        /// <param name="error">Receives why mcp_config.json could not be read, or null on success.</param>
        /// <returns>Number of Conduit entries remaining, or -1 when mcp_config.json could not be read.</returns>
        internal static int RemainingConnectedProjectCount(out string error)
        {
            JObject mcpConfig;
            if (!TryReadJsonFile(McpConfigPath(), out mcpConfig, out error))
            {
                return -1;
            }

            return ConduitBridgeEntryCount(mcpConfig);
        }

        /// <summary>Counts the Antigravity MCP entries that are Conduit bridges, whichever project each belongs to.</summary>
        /// <param name="mcpConfig">Parsed Antigravity MCP config.</param>
        /// <returns>How many Conduit bridges are registered.</returns>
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

        /// <summary>Reads Antigravity's config, refusing rather than guessing at one that does not parse.</summary>
        /// <param name="config">Receives the parsed config, or an empty object when the file is absent.</param>
        /// <param name="error">Receives why it could not be read.</param>
        /// <returns>True on success.</returns>
        private static bool TryReadConfig(out JObject config, out string error)
        {
            return TryReadJsonFile(ConfigPath(), out config, out error);
        }

        /// <summary>Reads one JSON config file, refusing rather than guessing at one that does not parse.</summary>
        /// <param name="path">Absolute path to read.</param>
        /// <param name="document">Receives the parsed object, or an empty object when the file is absent.</param>
        /// <param name="error">Receives why it could not be read.</param>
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

            // Refused rather than replaced: these files configure every tool on the machine, and Antigravity
            // will not load a malformed one either.
            try { document = JObject.Parse(raw); return true; }
            catch (Exception ex)
            {
                error = "it is not valid JSON (" + ex.Message + "), so it was left untouched";
                return false;
            }
        }

        /// <summary>Writes Antigravity's config back atomically, preserving readable formatting.</summary>
        /// <param name="config">Config to store.</param>
        /// <param name="error">Receives the failure reason.</param>
        /// <returns>True on success.</returns>
        private static bool TryWriteConfig(JObject config, out string error)
        {
            error = null;
            string temporary = ConfigPath() + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(ConfigDir());
                File.WriteAllText(temporary, config.ToString(Formatting.Indented) + Environment.NewLine, new UTF8Encoding(false));
                if (File.Exists(ConfigPath())) File.Replace(temporary, ConfigPath(), null);
                else File.Move(temporary, ConfigPath());
                return true;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        #endregion
    }
}
