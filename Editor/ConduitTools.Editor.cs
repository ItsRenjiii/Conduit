/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Editor application, console, selection, and Conduit command-list tools as typed verbs.
    /// </summary>
    internal static partial class ConduitBridge
    {
        #region Console Commands

        /// <summary>
        /// Returns the latest Unity Console entries through the Conduit console reader (<c>console-get-logs</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying optional <c>count</c> (default 40, max 500).</param>
        /// <returns>Formatted log entries.</returns>
        internal static string ConsoleGetLogsCommand(ConduitArgs args)
        {
            int count = args.GetPositiveInt("count", 40, MAX_CONSOLE_ENTRIES);
            List<ConsoleEntry> entries = ReadConsoleEntries();
            List<ConsoleEntry> slice = TakeLast(entries, count);
            return FormatEntries(slice, entries.Count - slice.Count + 1);
        }

        #endregion

        #region Editor Application Commands

        /// <summary>
        /// Returns editor play, pause, compile, update, queued UdonSharp authoring, and version state as compact JSON.
        ///
        /// Every value comes from <see cref="ConduitEditorActivity"/> rather than from EditorApplication, so
        /// this answers from any thread and never has to queue behind the work it is reporting on. The
        /// flags are captured, the version is a constant, and the clock is reproduced from a load-time anchor
        /// because it was measured advancing with wall time through a blocked main thread.
        /// </summary>
        /// <param name="args">Validated command arguments (none).</param>
        /// <returns>A compact JSON status object.</returns>
        internal static string EditorApplicationGetStateCommand(ConduitArgs args)
        {
            var state = ConduitEditorActivity.Current.State;
            return "{\"unityVersion\":" + JsonQuote(ConduitEditorActivity.UnityVersion) +
                ",\"isPlaying\":" + (state.Playing ? "true" : "false") +
                ",\"isPlayingOrWillChangePlaymode\":" + (state.WillChangePlaymode ? "true" : "false") +
                ",\"isPaused\":" + (state.Paused ? "true" : "false") +
                ",\"isCompiling\":" + (state.Compiling ? "true" : "false") +
                ",\"isUpdating\":" + (state.Updating ? "true" : "false") +
                ",\"isUdonSharpCreatePending\":" + (System.IO.File.Exists(PendingUdonSharpCreatePath) ? "true" : "false") +
                ",\"timeSinceStartup\":" + JsonNumber(ConduitEditorActivity.TimeSinceStartup) + "}";
        }

        /// <summary>
        /// Changes editor play or pause state through the same deferred lifecycle handlers as the dedicated
        /// play, stop, pause, and resume verbs (<c>editor-application-set-state</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying required <c>state</c> (play, stop, pause, resume, or unpause).</param>
        /// <returns>An immediate no-op or refusal report; successful transitions complete through their deferred response.</returns>
        internal static string EditorApplicationSetStateCommand(ConduitArgs args)
        {
            string action = args.GetTrimmedString("state").ToLowerInvariant();
            if (action == "play")
            {
                return SetPlayMode(true);
            }

            if (action == "stop")
            {
                return SetPlayMode(false);
            }

            if (action == "pause")
            {
                return SetPauseMode(true);
            }

            if (action == "resume" || action == "unpause")
            {
                return SetPauseMode(false);
            }

            return "Usage: editor-application-set-state <play|stop|pause|resume|unpause>";
        }

        /// <summary>
        /// Imports pending on-disk changes and then reloads the script domain exactly once (<c>domain-refresh</c>).
        /// </summary>
        /// <param name="args">Validated command arguments (none).</param>
        /// <returns>A deferred response placeholder, confirmation line, or Play Mode refusal.</returns>
        internal static string DomainRefreshCommand(ConduitArgs args)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return "Refusing to refresh the script domain while Play Mode is active or changing." + Environment.NewLine + FormatEditorStatus();
            }

            if (TryDeferDomainRefresh())
            {
                RequestFreshDomainReload();
                return string.Empty;
            }

            RequestFreshDomainReload();
            return "Requested Unity script domain refresh. Reconnect the MCP bridge after Unity finishes reloading if newly-added Conduit tools or serialized fields are still missing." + Environment.NewLine + FormatEditorStatus();
        }

        /// <summary>
        /// Refreshes the AssetDatabase so pending filesystem edits are imported, then reloads the script
        /// domain exactly once. A bare RequestScriptReload reloads the old assemblies and leaves edited
        /// files unimported, which the next focus-triggered auto-refresh then pays for with a second
        /// compile and reload. When the refresh queues a compile, isCompiling reads true synchronously and
        /// that compile's own reload already delivers the fresh domain, so no explicit request is added.
        /// </summary>
        private static void RequestFreshDomainReload()
        {
            AssetDatabase.Refresh();
            if (!EditorApplication.isCompiling)
            {
                EditorUtility.RequestScriptReload();
            }
        }

        /// <summary>
        /// Reports completion after <see cref="DomainRefreshCommand"/> survives the requested domain reload.
        /// </summary>
        /// <returns>A confirmation line and current editor state.</returns>
        internal static string DomainRefreshCompleteCommand()
        {
            return "Unity script domain refresh completed. Reconnect the MCP bridge if the client still has a stale tool or serialized-field cache." + Environment.NewLine + FormatEditorStatus();
        }

        #endregion

        #region Selection Commands

        /// <summary>
        /// Emits the active instance id, selected asset GUIDs, and per-object JSON for each entry in Selection.objects (<c>editor-selection-get</c>).
        /// </summary>
        /// <param name="args">Validated command arguments (none).</param>
        /// <returns>A compact JSON selection payload.</returns>
        internal static string EditorSelectionGetCommand(ConduitArgs args)
        {
            var builder = new StringBuilder();
            builder.Append("{\"activeInstanceID\":").Append(Selection.activeInstanceID)
                .Append(",\"assetGUIDs\":").Append(JsonStringArray(Selection.assetGUIDs ?? Array.Empty<string>()))
                .Append(",\"objects\":[");
            UnityEngine.Object[] objects = Selection.objects ?? Array.Empty<UnityEngine.Object>();
            for (int i = 0; i < objects.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(',');
                }

                if (objects[i] is GameObject gameObject)
                {
                    builder.Append(JsonGameObject(gameObject));
                }
                else if (objects[i] is Component component)
                {
                    builder.Append(JsonComponent(component));
                }
                else
                {
                    builder.Append(JsonObjectRef(objects[i]));
                }
            }

            builder.Append("]}");
            return builder.ToString();
        }

        /// <summary>
        /// Sets Unity's current selection to a scene object or asset (<c>editor-selection-set</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying required <c>target</c>.</param>
        /// <returns>A compact JSON selection payload after applying the selection, or a lookup error.</returns>
        internal static string EditorSelectionSetCommand(ConduitArgs args)
        {
            UnityEngine.Object unityObject;
            string error = TryFindAnyUnityObject(args.GetString("target"), out unityObject);
            if (error != null)
            {
                return error;
            }

            Selection.objects = new[] { unityObject };
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            return EditorSelectionGetCommand(ConduitArgs.Empty);
        }

        #endregion

        #region Tool Listing

        /// <summary>
        /// Lists the Conduit verbs available in this project from <see cref="ConduitVerbRegistry.EffectiveVerbs"/>,
        /// so discovery always matches the published MCP tool set (<c>unity-tool-list</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying optional case-insensitive <c>filter</c>.</param>
        /// <returns>A JSON array of command verbs and argument specs.</returns>
        internal static string UnityToolListCommand(ConduitArgs args)
        {
            string filter = args.GetTrimmedString("filter");
            // Match any whitespace/comma-separated term (OR), so a batch filter like
            // "create-usharp gameobject-tree save-assets" returns all of them, not nothing.
            string[] terms = string.IsNullOrEmpty(filter)
                ? null
                : filter.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            var builder = new StringBuilder();
            builder.Append('[');
            int count = 0;
            foreach (ConduitVerb entry in ConduitVerbRegistry.EffectiveVerbs())
            {
                string verb = entry.Name;
                if (terms != null)
                {
                    bool matched = false;
                    foreach (string term in terms)
                    {
                        if (verb.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            matched = true;
                            break;
                        }
                    }

                    if (!matched)
                    {
                        continue;
                    }
                }

                if (count > 0)
                {
                    builder.Append(',');
                }

                builder.Append("{\"verb\":").Append(JsonQuote(verb))
                    .Append(",\"args\":").Append(JsonQuote(entry.FormatArgsSpec()))
                    .Append('}');
                count++;
            }

            builder.Append(']');
            return builder.ToString();
        }

        #endregion
    }
}
