/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Installs Antigravity's global PreToolUse / PostToolUse doc-gate hook into ~/.gemini/config/hooks.json
    /// alongside Conduit's global skills.
    /// </summary>
    /// <remarks>
    /// Antigravity loads MCP servers globally across every workspace and cannot switch workspace mid-session,
    /// so both skills and lifecycle hooks must live in ~/.gemini/config/ rather than inside a single Unity
    /// project. The hook mechanically denies Conduit code, shader, prefab, animator, build, input, and
    /// ProBuilder writes until the agent has read the required Conduit convention docs in full in the current
    /// compaction window, and invalidates cached reads automatically after every CHECKPOINT compaction step.
    /// </remarks>
    internal static class ConduitAntigravityGate
    {
        #region Constants

        /// <summary>The only client this installs for.</summary>
        private const string CLIENT = "Antigravity";

        /// <summary>Top-level hook entry key Conduit owns inside ~/.gemini/config/hooks.json.</summary>
        private const string HOOK_KEY = "conduit-doc-gate";

        /// <summary>Source hook script shipped under Conduit's Harness folder.</summary>
        private const string GATE_SOURCE = "conduit-antigravity-gate.mjs";

        /// <summary>Installed hook script file name under ~/.gemini/config/hooks/.</summary>
        private const string GATE_TARGET = "conduit-gate.mjs";

        /// <summary>Global copy of the Conduit index router readable from any Antigravity workspace.</summary>
        private const string INDEX_FILE = "conduit-instructions.md";

        /// <summary>Hook command executed by Antigravity from ~/.gemini/config/.</summary>
        private const string HOOK_COMMAND = "node ./hooks/conduit-gate.mjs";

        /// <summary>Per-invocation timeout in seconds for the gate script.</summary>
        private const int HOOK_TIMEOUT_SECONDS = 10;

        #endregion

        #region Paths

        /// <summary>Whether this client is the one that takes the Antigravity doc-gate hook.</summary>
        /// <param name="client">Client display name.</param>
        /// <returns>True for Antigravity only.</returns>
        internal static bool Handles(string client)
        {
            return string.Equals(client, CLIENT, StringComparison.Ordinal);
        }

        /// <summary>Antigravity's global configuration directory (~/.gemini/config).</summary>
        /// <returns>Absolute path.</returns>
        internal static string ConfigDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "config");
        }

        /// <summary>Antigravity's global hooks directory (~/.gemini/config/hooks).</summary>
        /// <returns>Absolute path.</returns>
        internal static string HooksDir()
        {
            return Path.Combine(ConfigDir(), "hooks");
        }

        /// <summary>Antigravity's global hooks configuration file (~/.gemini/config/hooks.json).</summary>
        /// <returns>Absolute path.</returns>
        internal static string HooksConfigPath()
        {
            return Path.Combine(ConfigDir(), "hooks.json");
        }

        /// <summary>Folder holding the Harness scripts shipped inside Conduit.</summary>
        /// <returns>Absolute folder, or empty string when Conduit's own folder cannot be resolved.</returns>
        private static string HarnessDir()
        {
            string root = ConduitSkills.ConduitRoot();
            return root.Length == 0 ? string.Empty : root + "/Harness";
        }

        /// <summary>Folder holding Conduit's convention documents.</summary>
        /// <returns>Absolute folder, or empty string when Conduit's own folder cannot be resolved.</returns>
        private static string DocsDir()
        {
            string root = ConduitSkills.ConduitRoot();
            return root.Length == 0 ? string.Empty : root + "/Docs";
        }

        #endregion

        #region Install / Remove

        /// <summary>
        /// Whether the installed global Antigravity doc-gate script or global index copy is missing or differs
        /// from the files shipped in this Conduit package.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>True when Antigravity's gate files need refreshing.</returns>
        internal static bool IsStale(string client)
        {
            if (!Handles(client)) return false;

            string harnessDir = HarnessDir();
            string docsDir = DocsDir();
            if (harnessDir.Length == 0 || docsDir.Length == 0) return false;

            string gateSource = Path.Combine(harnessDir, GATE_SOURCE);
            string gateTarget = Path.Combine(HooksDir(), GATE_TARGET);
            if (File.Exists(gateSource) && FilesDiffer(gateSource, gateTarget)) return true;

            string indexSource = Path.Combine(docsDir, INDEX_FILE);
            string indexTarget = Path.Combine(HooksDir(), INDEX_FILE);
            if (File.Exists(indexSource) && FilesDiffer(indexSource, indexTarget)) return true;

            return false;
        }

        /// <summary>
        /// Installs or updates the global Antigravity doc-gate script, global index copy, and hooks.json entry.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>Human-readable status note, or null when this client does not use the gate.</returns>
        internal static string Install(string client)
        {
            if (!Handles(client)) return null;

            string harnessDir = HarnessDir();
            string docsDir = DocsDir();
            if (harnessDir.Length == 0 || docsDir.Length == 0)
            {
                return "Antigravity doc-gate hook was NOT installed: Conduit's folder could not be resolved";
            }

            string gateSource = Path.Combine(harnessDir, GATE_SOURCE);
            if (!File.Exists(gateSource))
            {
                return "Antigravity doc-gate hook was NOT installed: " + GATE_SOURCE + " is missing";
            }

            bool filesChanged = false;
            try
            {
                Directory.CreateDirectory(HooksDir());
                filesChanged |= CopyIfChanged(gateSource, Path.Combine(HooksDir(), GATE_TARGET));

                string indexSource = Path.Combine(docsDir, INDEX_FILE);
                if (File.Exists(indexSource))
                {
                    filesChanged |= CopyIfChanged(indexSource, Path.Combine(HooksDir(), INDEX_FILE));
                }
            }
            catch (Exception ex)
            {
                return "Antigravity doc-gate hook was NOT installed: " + ex.GetType().Name + ": " + ex.Message;
            }

            bool configChanged;
            string configError;
            if (!EnableInHooksJson(out configChanged, out configError))
            {
                return "Antigravity doc-gate script was written, but hooks.json was NOT updated: " + configError;
            }

            if (!filesChanged && !configChanged)
            {
                return "Antigravity doc-gate hook is already up to date";
            }

            return (configChanged ? "installed" : "updated") + " the Antigravity doc-gate hook in ~/.gemini/config/hooks.json";
        }

        /// <summary>
        /// Removes Conduit's doc-gate entry and files when no other Conduit project remains connected in Antigravity.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>Human-readable status note, or null when this client does not use the gate.</returns>
        internal static string Remove(string client)
        {
            if (!Handles(client)) return null;

            string countError;
            int remaining = ConduitAntigravitySidecar.RemainingConnectedProjectCount(out countError);
            if (countError != null)
            {
                return "Antigravity doc-gate hook was left in place: " + countError;
            }

            if (remaining > 0)
            {
                return "the shared Antigravity doc-gate hook stays because " + remaining + " other project"
                    + (remaining == 1 ? " is" : "s are") + " still connected";
            }

            bool configChanged;
            string configError;
            if (!DisableInHooksJson(out configChanged, out configError))
            {
                return "Antigravity doc-gate hook was left in place: " + configError;
            }

            bool removedFiles = false;
            try
            {
                string gateFile = Path.Combine(HooksDir(), GATE_TARGET);
                if (File.Exists(gateFile))
                {
                    File.Delete(gateFile);
                    removedFiles = true;
                }

                string indexFile = Path.Combine(HooksDir(), INDEX_FILE);
                if (File.Exists(indexFile))
                {
                    File.Delete(indexFile);
                    removedFiles = true;
                }

                if (Directory.Exists(HooksDir()) && Directory.GetFileSystemEntries(HooksDir()).Length == 0)
                {
                    Directory.Delete(HooksDir());
                }
            }
            catch (Exception ex)
            {
                return "removed the Antigravity doc-gate entry from hooks.json, but could not delete its files: " + ex.Message;
            }

            if (!configChanged && !removedFiles) return "no Antigravity doc-gate hook to remove";

            return "removed the Antigravity doc-gate hook";
        }

        #endregion

        #region Configuration

        /// <summary>Builds the hooks.json entry Conduit owns under <see cref="HOOK_KEY"/>.</summary>
        /// <returns>The hook spec object.</returns>
        internal static JObject BuildHookEntry()
        {
            var handler = new JObject
            {
                ["type"] = "command",
                ["command"] = HOOK_COMMAND,
                ["timeout"] = HOOK_TIMEOUT_SECONDS,
            };

            return new JObject
            {
                ["PreToolUse"] = new JArray
                {
                    new JObject
                    {
                        ["matcher"] = "*",
                        ["hooks"] = new JArray { handler.DeepClone() },
                    },
                },
                ["PostToolUse"] = new JArray
                {
                    new JObject
                    {
                        ["matcher"] = "*",
                        ["hooks"] = new JArray { handler.DeepClone() },
                    },
                },
            };
        }

        /// <summary>Merges Conduit's hook entry into hooks.json without touching any other user hook.</summary>
        /// <param name="changed">Receives whether hooks.json was modified.</param>
        /// <param name="error">Receives why the update failed, if it did.</param>
        /// <returns>True when hooks.json contains the expected entry afterwards.</returns>
        private static bool EnableInHooksJson(out bool changed, out string error)
        {
            changed = false;
            JObject config;
            if (!TryReadHooksJson(out config, out error)) return false;

            JObject wanted = BuildHookEntry();
            JObject current = config[HOOK_KEY] as JObject;
            if (current != null && JToken.DeepEquals(current, wanted)) return true;

            config[HOOK_KEY] = wanted;
            if (!TryWriteHooksJson(config, out error)) return false;

            changed = true;
            return true;
        }

        /// <summary>Removes only Conduit's own key from hooks.json, preserving all other user hooks.</summary>
        /// <param name="changed">Receives whether hooks.json was modified.</param>
        /// <param name="error">Receives why the update failed, if it did.</param>
        /// <returns>True when the entry is absent afterwards.</returns>
        private static bool DisableInHooksJson(out bool changed, out string error)
        {
            changed = false;
            string path = HooksConfigPath();
            if (!File.Exists(path))
            {
                error = null;
                return true;
            }

            JObject config;
            if (!TryReadHooksJson(out config, out error)) return false;

            if (config[HOOK_KEY] == null) return true;

            config.Remove(HOOK_KEY);
            if (!TryWriteHooksJson(config, out error)) return false;

            changed = true;
            return true;
        }

        /// <summary>Reads hooks.json, refusing rather than overwriting an unreadable or invalid JSON file.</summary>
        /// <param name="config">Receives the parsed object, or an empty object when the file does not exist.</param>
        /// <param name="error">Receives why reading failed.</param>
        /// <returns>True on success.</returns>
        private static bool TryReadHooksJson(out JObject config, out string error)
        {
            config = null;
            error = null;
            string path = HooksConfigPath();

            if (!File.Exists(path))
            {
                config = new JObject();
                return true;
            }

            string raw;
            try { raw = File.ReadAllText(path, Encoding.UTF8); }
            catch (Exception ex) { error = "it could not be read (" + ex.Message + ")"; return false; }

            try { config = JObject.Parse(raw); return true; }
            catch (Exception ex)
            {
                error = "it is not valid JSON (" + ex.Message + "), so it was left untouched";
                return false;
            }
        }

        /// <summary>Writes hooks.json atomically.</summary>
        /// <param name="config">JSON object to write.</param>
        /// <param name="error">Receives the failure reason.</param>
        /// <returns>True on success.</returns>
        private static bool TryWriteHooksJson(JObject config, out string error)
        {
            error = null;
            string path = HooksConfigPath();
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(ConfigDir());
                File.WriteAllText(temporary, config.ToString(Formatting.Indented) + Environment.NewLine, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                return true;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        /// <summary>Returns whether target is missing or differs byte-for-byte from source.</summary>
        /// <param name="source">Source file path.</param>
        /// <param name="target">Destination file path.</param>
        /// <returns>True when target does not exist or its bytes differ from source.</returns>
        private static bool FilesDiffer(string source, string target)
        {
            if (!File.Exists(target)) return true;

            byte[] wanted = File.ReadAllBytes(source);
            byte[] existing = File.ReadAllBytes(target);
            if (existing.Length != wanted.Length) return true;

            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != wanted[i]) return true;
            }

            return false;
        }

        /// <summary>Copies a file only when its bytes differ from the destination.</summary>
        /// <param name="source">Source file path.</param>
        /// <param name="target">Destination file path.</param>
        /// <returns>True when the destination was written.</returns>
        private static bool CopyIfChanged(string source, string target)
        {
            if (!FilesDiffer(source, target)) return false;

            File.WriteAllBytes(target, File.ReadAllBytes(source));
            return true;
        }

        #endregion
    }
}
