/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

// The tool catalogue this Editor publishes over MCP, built once per domain directly from
// ConduitVerbRegistry and then immutable.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ItsRenji.Conduit
{
    /// <summary>Holds this domain's published MCP tool catalogue and pre-built JSON Schemas.</summary>
    internal static class ConduitMcpCatalog
    {
        #region Private state

        /// <summary>Guards publication, so a worker cannot observe a half-built snapshot.</summary>
        private static readonly object _gate = new object();

        /// <summary>The published tools array, or null until the snapshot is built.</summary>
        private static JArray _tools;

        /// <summary>Bridge verb keyed by tool name, so a durable admission records the canonical verb.</summary>
        private static Dictionary<string, string> _verbs;

        /// <summary>Published input schema keyed by tool name, so validation never scans the catalogue.</summary>
        private static Dictionary<string, JObject> _schemas;

        /// <summary>Stable digest of the published catalogue.</summary>
        private static string _revision;

        /// <summary>Why the snapshot could not be built, or null.</summary>
        private static string _error;

        /// <summary>Instructions served at initialize, snapshotted with the catalogue and refreshed on edit.</summary>
        private static string _instructions;

        /// <summary>
        /// Where the conventions index lives, resolved on the main thread at publish and kept so the
        /// instructions can be rebuilt later from a thread that must not touch the AssetDatabase.
        /// </summary>
        private static string _conventionsPath;

        /// <summary>Modification stamps of every document the instructions were built from.</summary>
        private static string _conventionsStamp;

        /// <summary>
        /// Characters of server instructions a Claude client keeps by default. Anything past it is cut before
        /// the model sees it, so the text served to those clients has to fit whole.
        /// </summary>
        internal const int CLAUDE_INSTRUCTIONS_LIMIT = 4096;

        /// <summary>
        /// Prepended to the result of an authoring command, so the mandate to read the conventions stays in
        /// the agent's live context after a compaction has wiped its memory of the system prompt. Read-only
        /// queries and transient editor controls stay clean. One wording serves every client, because a
        /// durable result can be answered by a later domain that no longer knows who asked.
        /// </summary>
        internal static string CONVENTIONS_REMINDER
        {
            get
            {
                string index = ConduitSkills.IndexDocumentPath();
                return "[Conduit] Authoring command. If Conduit's conventions are not in this context (including "
                    + "since the last compaction/summary), load the conduit-instructions skill and its hard stops"
                    + (index.Length == 0 ? string.Empty : ", or read " + index + " in full,")
                    + " before continuing.";
            }
        }

        /// <summary>True for a verb explicitly classified as <see cref="ConduitVerbKind.Authoring"/>.</summary>
        /// <param name="name">Canonical verb name.</param>
        /// <returns>True when the conventions reminder applies.</returns>
        internal static bool IsAuthoringCommand(string name)
        {
            return ConduitVerbRegistry.IsAuthoring(name);
        }

        /// <summary>
        /// The instructions served at initialize, or a short fallback when none were readable.
        /// Rebuilt when a convention document has been edited since the snapshot was taken.
        /// </summary>
        internal static string Instructions
        {
            get
            {
                string path;
                string stamp;
                lock (_gate)
                {
                    path = _conventionsPath;
                    stamp = _conventionsStamp;
                }

                if (!string.IsNullOrEmpty(path))
                {
                    var current = ConventionsStamp(path);
                    if (!string.Equals(current, stamp, StringComparison.Ordinal))
                    {
                        var rebuilt = BuildInstructions(path);
                        lock (_gate)
                        {
                            _instructions = rebuilt;
                            _conventionsStamp = current;
                            return _instructions;
                        }
                    }
                }

                lock (_gate)
                {
                    return _instructions ?? "Unity editor bridge for this project.";
                }
            }
        }

        /// <summary>
        /// The instructions for one client: the short opener for a Claude client, which cuts a longer text and
        /// can load the conventions as skills, and the full conventions text for every other.
        /// </summary>
        /// <param name="caller">Authenticated client name, or null when it is not known.</param>
        /// <returns>The instructions to serve to that client.</returns>
        internal static string InstructionsFor(string caller)
        {
            if (!ConduitClaudeSessionCacheReset.IsClaudeCaller(caller)) return Instructions;

            string path;
            lock (_gate)
            {
                path = _conventionsPath;
            }

            return BuildClaudeInstructions(path);
        }

        /// <summary>
        /// A comparable stamp over every document the instructions are built from.
        /// </summary>
        /// <param name="conventionsPath">Where the conventions index lives.</param>
        /// <returns>A value that differs whenever any source document has changed.</returns>
        private static string ConventionsStamp(string conventionsPath)
        {
            var stamp = new StringBuilder();
            foreach (var file in new[] { conventionsPath, "AGENTS.md", "CONDUIT.md" })
            {
                try
                {
                    stamp.Append(File.Exists(file)
                        ? File.GetLastWriteTimeUtc(file).Ticks.ToString(CultureInfo.InvariantCulture)
                        : "absent");
                }
                catch (Exception)
                {
                    stamp.Append("unreadable");
                }

                stamp.Append('|');
            }

            return stamp.ToString();
        }

        #endregion

        #region Publication

        /// <summary>True once a catalogue is published and the transport may serve tool calls.</summary>
        internal static bool IsPublished
        {
            get { lock (_gate) { return _tools != null; } }
        }

        /// <summary>Why publication failed, or null when it succeeded or has not been attempted.</summary>
        internal static string PublicationError
        {
            get { lock (_gate) { return _error; } }
        }

        /// <summary>Stable digest of the published catalogue, or "unpublished".</summary>
        internal static string Revision
        {
            get { lock (_gate) { return _revision ?? "unpublished"; } }
        }

        /// <summary>Number of published tools, or 0.</summary>
        internal static int ToolCount
        {
            get { lock (_gate) { return _tools == null ? 0 : _tools.Count; } }
        }

        /// <summary>
        /// The published tools array. Returned as a deep clone so external callers cannot mutate the
        /// shared immutable snapshot.
        /// </summary>
        /// <returns>A copy of the tools array, or an empty array when unpublished.</returns>
        internal static JArray ToolsSnapshot()
        {
            lock (_gate) { return _tools == null ? new JArray() : (JArray)_tools.DeepClone(); }
        }

        /// <summary>
        /// Finds the published input schema for a tool and returns a private defensive clone for callers
        /// outside the read-only validator hot path.
        /// </summary>
        /// <param name="toolName">Published tool name.</param>
        /// <param name="schema">Receives a private copy of the schema.</param>
        /// <returns>True when the tool is published.</returns>
        internal static bool TryGetSchema(string toolName, out JObject schema)
        {
            lock (_gate)
            {
                schema = null;
                if (_schemas == null) return false;

                JObject published;
                if (!_schemas.TryGetValue(toolName, out published)) return false;

                schema = (JObject)published.DeepClone();
                return true;
            }
        }

        /// <summary>
        /// Finds the published input schema without cloning, for read-only internal validation on the
        /// <see cref="ConduitJsonSchemaValidator"/> hot path. Callers must never mutate the returned object.
        /// </summary>
        /// <param name="toolName">Published tool name.</param>
        /// <param name="schema">Receives the immutable published schema reference.</param>
        /// <returns>True when the tool is published.</returns>
        internal static bool TryGetSchemaReadOnly(string toolName, out JObject schema)
        {
            lock (_gate)
            {
                schema = null;
                return _schemas != null && _schemas.TryGetValue(toolName, out schema);
            }
        }

        /// <summary>Finds the canonical bridge verb behind a tool name.</summary>
        /// <param name="toolName">Published tool name.</param>
        /// <param name="verb">Receives the verb.</param>
        /// <returns>True when the tool is published.</returns>
        internal static bool TryGetVerb(string toolName, out string verb)
        {
            lock (_gate)
            {
                verb = null;
                return _verbs != null && _verbs.TryGetValue(toolName, out verb);
            }
        }

        /// <summary>
        /// Builds and publishes the catalogue directly from <see cref="ConduitVerbRegistry.EffectiveVerbs"/>.
        /// Runs on the main thread during domain load, before the transport accepts a request.
        /// </summary>
        internal static void Publish()
        {
            lock (_gate)
            {
                if (_tools != null) return;

                try
                {
                    var effectiveVerbs = ConduitVerbRegistry.EffectiveVerbs();
                    var tools = new JArray();
                    var verbs = new Dictionary<string, string>(effectiveVerbs.Count + 2, StringComparer.Ordinal);

                    for (int i = 0; i < effectiveVerbs.Count; i++)
                    {
                        ConduitVerb entry = effectiveVerbs[i];
                        tools.Add(entry.BuildToolDefinition(ConduitBridge.CommandNote(entry.Name)));
                        verbs[entry.Name] = entry.Name;
                    }

                    AppendConduitRunTool(tools, verbs);
                    AppendJobStatusTool(tools, verbs);

                    var schemas = new Dictionary<string, JObject>(tools.Count, StringComparer.Ordinal);
                    foreach (var tool in tools)
                    {
                        schemas[(string)tool["name"]] = (JObject)tool["inputSchema"].DeepClone();
                    }

                    _tools = tools;
                    _verbs = verbs;
                    _schemas = schemas;
                    _revision = DigestOf(tools);
                    _conventionsPath = ConduitSkills.IndexDocumentPath();
                    _conventionsStamp = ConventionsStamp(_conventionsPath);
                    _instructions = BuildInstructions(_conventionsPath);
                    _error = null;
                }
                catch (Exception ex)
                {
                    _tools = null;
                    _verbs = null;
                    _schemas = null;
                    _revision = null;
                    _instructions = null;
                    _error = ex.GetType().Name + ": " + ex.Message;
                }
            }
        }

        /// <summary>
        /// Appends <c>conduit-run</c>, the structured JSON escape hatch for invoking any registered Conduit
        /// bridge verb by canonical name and typed <c>arguments</c> object (for example a verb added after
        /// this session cached <c>tools/list</c>).
        /// </summary>
        /// <param name="tools">Catalogue being built.</param>
        /// <param name="verbs">Verb map being built.</param>
        private static void AppendConduitRunTool(JArray tools, Dictionary<string, string> verbs)
        {
            tools.Add(new JObject
            {
                ["name"] = "conduit-run",
                ["description"] =
                    "Invoke any registered Conduit bridge verb by canonical name with a structured JSON arguments " +
                    "object (e.g. {\"verb\": \"ping\"}, {\"verb\": \"rename-object\", \"arguments\": {\"target\": \"Door\", \"newName\": \"Door | Outer\"}}). " +
                    "Intended for verbs added after this session connected - a new verb is live in Unity the moment it compiles, " +
                    "before the client reloads its typed tool wrappers - and validates arguments against the target verb's live schema.",
                ["inputSchema"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = new JObject
                    {
                        ["verb"] = new JObject
                        {
                            ["type"] = "string",
                            ["minLength"] = 1,
                            ["description"] = "Canonical hyphenated Conduit bridge verb name (see unity-tool-list).",
                        },
                        ["arguments"] = new JObject
                        {
                            ["type"] = "object",
                            ["description"] = "(optional) Structured JSON arguments object matching the target verb's published inputSchema.",
                        },
                    },
                    ["required"] = new JArray { "verb" },
                    ["additionalProperties"] = false,
                },
            });

            verbs["conduit-run"] = "conduit-run";
        }

        /// <summary>
        /// Appends the one tool the transport owns rather than the bridge. It reads a durable job's record, so
        /// it has no bridge verb behind it and never reaches the main thread.
        /// </summary>
        /// <param name="tools">Catalogue being built.</param>
        /// <param name="verbs">Verb map being built.</param>
        private static void AppendJobStatusTool(JArray tools, Dictionary<string, string> verbs)
        {
            tools.Add(new JObject
            {
                ["name"] = "job_status",
                ["description"] =
                    "Read the durable record of a job created by a command that had to survive a domain reload. " +
                    "MCP calls normally keep their response across that reload; this reads the job when the wait " +
                    "budget expired, socket handoff was unavailable, or a raw /command caller received only its id.",
                ["inputSchema"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = new JObject
                    {
                        ["jobId"] = new JObject
                        {
                            ["type"] = "string",
                            ["minLength"] = 1,
                            ["description"] = "Job identifier returned when the command was admitted.",
                        },
                    },
                    ["required"] = new JArray { "jobId" },
                    ["additionalProperties"] = false,
                },
            });

            verbs["job_status"] = "job_status";
        }

        /// <summary>
        /// Assembles the instructions served at initialize, reading the convention documents from disk while
        /// the main thread is ours.
        /// </summary>
        /// <param name="conventionsPath">Where the conventions index lives.</param>
        /// <returns>The assembled instructions.</returns>
        private static string BuildInstructions(string conventionsPath)
        {
            var parts = new List<string>();

            parts.Add(
                "MANDATORY FIRST STEP - before ANY Conduit tool call, and AGAIN immediately after any context " +
                "compaction/summary: read the FULL conventions file at " + conventionsPath +
                " before editing code or Unity assets. Never skip it; treat a fresh or compacted context as a new session.");
            try
            {
                if (File.Exists(conventionsPath))
                {
                    var text = File.ReadAllText(conventionsPath, Encoding.UTF8).Trim();
                    if (text.Length > 0)
                    {
                        parts.Add(
                            "Before editing code or Unity assets through this bridge, read the project-local conventions file:\n" +
                            "- Unity asset path: " + conventionsPath + "\n\n" + text);
                    }
                }
            }
            catch
            {
                // An unreadable conventions file must not take the whole catalogue down with it.
            }

            foreach (var name in new[] { "AGENTS.md", "CONDUIT.md" })
            {
                try
                {
                    if (!File.Exists(name)) continue;

                    var text = File.ReadAllText(name, Encoding.UTF8).Trim();
                    if (text.Length == 0) continue;

                    parts.Add("--- This project's own conventions (" + name + ") ---\n" + text);
                    break;
                }
                catch
                {
                    // Same reasoning as above.
                }
            }

            return string.Join("\n\n", parts.ToArray());
        }

        /// <summary>
        /// Builds the opener served to Claude clients: what the bridge does, which conventions to load and
        /// when, and the few rules that matter before any of them is loaded. It points at the documents
        /// instead of carrying them, and must stay within <see cref="CLAUDE_INSTRUCTIONS_LIMIT"/>.
        /// </summary>
        /// <param name="conventionsPath">Where the conventions index lives.</param>
        /// <returns>The opener.</returns>
        private static string BuildClaudeInstructions(string conventionsPath)
        {
            var text = new StringBuilder();
            text.Append("Conduit drives the Unity editor open on this project: scenes, prefabs, components, assets, UdonSharp ")
                .Append("scripts, shaders, animators, ProBuilder, profiling, screenshots, Play Mode and VRChat builds. Search for ")
                .Append("its tools when a task touches any of these.\n\n")
                .Append("BEFORE THE FIRST CHANGE to code, scenes or assets, and again after a context compaction, load the ")
                .Append("`conduit-instructions` skill and read its `references/hard-stops.md` in full. Work that only reads or ")
                .Append("answers a question needs neither.");

            if (!string.IsNullOrEmpty(conventionsPath))
            {
                text.Append(" If that skill is not installed, read ").Append(conventionsPath).Append(" in full instead.");
            }

            text.Append("\n\nThen load the skills the work needs, each one when you reach that part of it:\n")
                .Append("- Any C#, UdonSharp or shader edit: `conduit-code-style`.\n")
                .Append("- An UdonSharp behaviour: `conduit-udonsharp` and both of its language-limits references.\n")
                .Append("- Synced state, ownership or network events: `conduit-networking`.\n")
                .Append("- A custom inspector, only if the user or their standing instructions ask for one: `conduit-editors`, then ")
                .Append("`conduit-inspector-examples` if it uses Conduit's optional framework. Its attribute reference replaces ")
                .Append("reading the framework's source, which is very large. Otherwise Unity's default inspector is enough.\n")
                .Append("- Anything else: the `conduit-*` skill whose description matches. When it is not clear which one owns ")
                .Append("the work, read the subject lists in the `conduit-instructions` references.\n\n")
                .Append("These documents are long and stay in context once loaded, so do not batch them at the start, even for a ")
                .Append("task that will touch many subjects. Before the first edit, load only what owns that edit, and leave the ")
                .Append("prefab, compile and Play Mode skills until you reach those steps. Read a skill's other references only ")
                .Append("when their \"Read when\" entry applies, and never reload one that is still in context. Do load the skill ")
                .Append("that owns what you are about to write: it holds measured behaviour that is not in training data.\n\n")
                .Append("True from the first call:\n")
                .Append("- Edit a `.cs` file under Assets/ or an embedded package with `udon-batch-edit`, and shader sources with ")
                .Append("`shader-batch-edit`, never with native file tools. Put the whole change in one call.\n")
                .Append("- Edit a prefab in Prefab Mode, never through a scene instance.\n")
                .Append("- A verb that compiles returns when the work is finished, so never poll `status` after it. Errors seen ")
                .Append("before its final report are stale.");

            foreach (var name in new[] { "AGENTS.md", "CONDUIT.md" })
            {
                if (!File.Exists(name)) continue;

                text.Append("\n\nThis project has conventions of its own in ").Append(name)
                    .Append(" at the project root. Read them before the first change.");
                break;
            }

            return text.ToString();
        }

        /// <summary>
        /// Stable digest of a catalogue, so a client can tell whether the copy it cached is still the one
        /// being served.
        /// </summary>
        /// <param name="tools">The tools array.</param>
        /// <returns>Full lowercase hex SHA-256.</returns>
        private static string DigestOf(JArray tools)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(tools.ToString(Formatting.None)));
                var text = new StringBuilder(hash.Length * 2);
                foreach (var b in hash) text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        #endregion
    }
}
