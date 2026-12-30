/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using Newtonsoft.Json.Linq;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Typed O(1) verb dispatch: routes one canonical verb and structured JSON arguments object
    /// directly to its compiled <see cref="ConduitVerbRegistry"/> handler delegate.
    /// </summary>
    internal static partial class ConduitBridge
    {
        #region Top-Level Built-In Handlers

        /// <summary>Answers the diagnostic liveness check.</summary>
        /// <param name="args">Unused empty argument set.</param>
        /// <returns><c>"pong"</c>.</returns>
        internal static string PingCommand(ConduitArgs args)
        {
            return "pong";
        }

        /// <summary>Renders human-readable command discovery output.</summary>
        /// <param name="args">Unused empty argument set.</param>
        /// <returns>Formatted command list and notes.</returns>
        internal static string HelpCommand(ConduitArgs args)
        {
            return RenderHelp();
        }

        /// <summary>Renders machine-readable JSON command discovery output.</summary>
        /// <param name="args">Unused empty argument set.</param>
        /// <returns>JSON array of verbs, signatures, and notes.</returns>
        internal static string CommandsCommand(ConduitArgs args)
        {
            return RenderCommandsJson();
        }

        /// <summary>Bumps the tools-epoch sentinel and pushes tool-list change notices to attached streams.</summary>
        /// <param name="args">Unused empty argument set.</param>
        /// <returns>Stream delivery count and sentinel confirmation.</returns>
        internal static string McpRefreshToolsCommand(ConduitArgs args)
        {
            return AnnounceToolsOnDemand();
        }

        #endregion

        #region Typed Verb Dispatch

        /// <summary>
        /// Executes a canonical bridge verb directly from its validated structured JSON arguments.
        /// Enforces project-scope SDK checks before invoking the verb's compiled C# delegate.
        /// </summary>
        /// <param name="verbName">Canonical hyphenated verb name.</param>
        /// <param name="arguments">Validated JSON arguments object, or null for an empty argument set.</param>
        /// <returns>The handler's result text or refusal.</returns>
        private static string ExecuteVerb(string verbName, JObject arguments)
        {
            if (string.IsNullOrWhiteSpace(verbName))
            {
                return "No command.";
            }

            ConduitVerb verb;
            if (!ConduitVerbRegistry.TryGetVerb(verbName, out verb))
            {
                return "Unknown command '" + verbName + "'. Try: help";
            }

            string scopeRefusal = verb.ProjectScopeRefusalOrNull();
            if (scopeRefusal != null)
            {
                return scopeRefusal;
            }

            return verb.Handler(new ConduitArgs(arguments));
        }

        /// <summary>
        /// Executes a <see cref="ConduitTier.ThreadFree"/> verb directly on the HTTP listener thread
        /// without waiting for Unity's main thread.
        /// </summary>
        /// <param name="verbName">Canonical verb name.</param>
        /// <param name="arguments">Validated JSON arguments object, or null.</param>
        /// <param name="result">Receives the handler's response when the verb is thread-free.</param>
        /// <returns>True when the verb is registered as <see cref="ConduitTier.ThreadFree"/> and was executed.</returns>
        internal static bool TryExecuteThreadFreeVerb(string verbName, JObject arguments, out string result)
        {
            result = null;
            ConduitVerb verb;
            if (!ConduitVerbRegistry.TryGetVerb(verbName, out verb) || verb.Tier != ConduitTier.ThreadFree)
            {
                return false;
            }

            string scopeRefusal = verb.ProjectScopeRefusalOrNull();
            if (scopeRefusal != null)
            {
                result = scopeRefusal;
                return true;
            }

            using (ConduitProfiling.Command(verb.Name).Auto())
            {
                result = verb.Handler(new ConduitArgs(arguments));
                return true;
            }
        }

        #endregion
    }
}
