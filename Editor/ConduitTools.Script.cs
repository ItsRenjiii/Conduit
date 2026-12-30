/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Script-file commands that use AssetDatabase refresh/import without adding a Roslyn execution surface.
    /// </summary>
    internal static partial class ConduitBridge
    {
        #region Script Commands

        /// <summary>
        /// Creates or overwrites a C# script asset (<c>script-update-or-create</c>), retaining an existing file's
        /// exact pre-image on a best-effort basis outside Assets before writing, then capturing the completed
        /// version as well. Byte-identical requests return without writing or compiling. Requests a synchronous
        /// import and withholds the response until the resulting compile and domain reload settle.
        /// </summary>
        /// <param name="args">Validated command arguments carrying required <c>assetPath</c> and verbatim <c>content</c>.</param>
        /// <returns>A confirmation line with post-compile report, or a validation/Play Mode refusal.</returns>
        internal static string ScriptUpdateOrCreateCommand(ConduitArgs args)
        {
            string playModeRefusal = ScriptWriteRefusedInPlayMode("script-update-or-create");
            if (playModeRefusal != null) return playModeRefusal;

            string assetPath = NormalizeAssetPath(args.GetString("assetPath"));
            string content = args.GetString("content");
            if (string.IsNullOrEmpty(assetPath) || string.IsNullOrWhiteSpace(content))
            {
                return "Usage: script-update-or-create <assetPath> <content>";
            }

            if (IsShaderSourceFile(assetPath))
            {
                return "Refused: shader sources are written with shader-update-or-create, which returns the shader compiler's verdict and works in Play Mode. Got '"
                    + assetPath + "'. Nothing was written.";
            }

            if (!assetPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                return "Script path must end in .cs: " + assetPath;
            }

            string pathError;
            if (!TryValidateWritableScriptAssetPath(assetPath, out pathError))
            {
                return pathError;
            }

            // A brand-new UdonSharp behaviour must be made via create-usharp (which writes the .cs AND links
            // the UdonSharpProgramAsset). Writing it directly leaves it unlinked, and Udon will later stub
            // over the file - wiping the content. Editing an existing script is always fine.
            var isNewFile = !File.Exists(assetPath);
            if (IsWorldsProject && isNewFile && DeclaresUdonSharpBehaviour(content))
            {
                return "Refused: '" + assetPath + "' declares a new UdonSharpBehaviour. Run 'create-usharp " + assetPath +
                    "' first (writes the script and links its UdonSharpProgramAsset), then re-run script-update-or-create to set the content. " +
                    "Writing a U# behaviour directly leaves it unlinked and Udon will overwrite it with a stub.";
            }

            string directory = Path.GetDirectoryName(assetPath);
            if (assetPath.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            }
            else
            {
                EnsureAssetFolder(directory);
            }

            // Encoding.UTF8 emits a byte order mark, which is why every file this verb produced began EF BB
            // BF while the hand-authored ones begin at their first character. An overwrite keeps whatever mark
            // the file already carries, matching udon-batch-edit, so writing a file never changes its leading
            // bytes as a side effect; a new file gets none, which is what the rest of these sources have.
            bool hadBom = false;
            byte[] originalBytes = null;
            if (!isNewFile)
            {
                try
                {
                    originalBytes = File.ReadAllBytes(assetPath);
                    hadBom = originalBytes.Length >= 3
                        && originalBytes[0] == 0xEF
                        && originalBytes[1] == 0xBB
                        && originalBytes[2] == 0xBF;
                }
                catch (Exception)
                {
                    // Unreadable here means the write below reports the real failure, so assume no mark.
                    hadBom = false;
                }
            }

            if (FileHistoryUtf8Matches(originalBytes, content, hadBom))
                return "No change: " + assetPath + " already contains these exact bytes. No write, history capture or import occurred.";
            if (isNewFile) return WriteScriptContent(assetPath, content, hadBom, true, "History: new file; no prior version exists.");
            return WithFileHistory(new System.Collections.Generic.Dictionary<string, byte[]> { [assetPath] = originalBytes },
                "script-update-or-create", history =>
                {
                    if (!FileHistoryCurrentMatches(assetPath, originalBytes))
                        return "Refused: target changed during history preparation. Nothing was written.\n" + history;
                    return WriteScriptContent(assetPath, content, hadBom, false, history);
                });
        }

        /// <summary>Writes validated source and preserves the write's evidence through its import and compile.</summary>
        /// <param name="assetPath">Validated writable source path.</param>
        /// <param name="content">Requested source text.</param>
        /// <param name="hadBom">Whether to preserve a UTF-8 byte order mark.</param>
        /// <param name="isNewFile">Whether this creates rather than replaces a script.</param>
        /// <param name="history">Pre-write history evidence or warning.</param>
        /// <returns>The write result or its withheld compile response.</returns>
        private static string WriteScriptContent(string assetPath, string content, bool hadBom, bool isNewFile, string history)
        {
            Action releaseHistoryWrite = HoldFileHistoryWrite();
            try
            {
                File.WriteAllText(assetPath, content, new UTF8Encoding(hadBom));
                var completed = new System.Collections.Generic.Dictionary<string, byte[]>
                    { [assetPath] = FileHistoryWrittenBytes(content, hadBom) };
                return WithFileHistory(completed, "script-update-or-create", after =>
                    ImportScriptContent(assetPath, content, isNewFile, history + Environment.NewLine + after),
                    "after-write", releaseHistoryWrite);
            }
            catch
            {
                releaseHistoryWrite();
                throw;
            }
        }

        /// <summary>Imports source after its completed version has been captured or a history warning recorded.</summary>
        /// <param name="assetPath">Successfully written script.</param>
        /// <param name="content">Written source used for runtime compatibility guidance.</param>
        /// <param name="isNewFile">Whether the operation created a script.</param>
        /// <param name="history">Before and after version evidence.</param>
        /// <returns>The withheld compile response or immediate status when no durable owner exists.</returns>
        private static string ImportScriptContent(string assetPath, string content, bool isNewFile, string history)
        {
            // A caller that just wrote the whole file knows its content as surely as one that just read
            // it, so the write satisfies udon-batch-edit's read-before-edit gate for follow-up edits.
            RecordScriptReadHash(assetPath);

            // The "won't ship" caveat is narrow: it applies only to a NEW plain-C# runtime MonoBehaviour,
            // which VRChat strips from world uploads (only Udon runs at runtime). UdonSharp behaviours DO
            // ship, editor scripts are editor-only by design, and editing an existing file is not a new ship
            // surface - flagging any of those (as this once did on every write) only misleads the caller.
            bool shipsAsUdon = DeclaresUdonSharpBehaviour(content);
            bool isEditorScript = assetPath.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0;
            bool flagStripping = IsVrchatProject && isNewFile && !shipsAsUdon && !isEditorScript;
            string strippedNote = flagStripping
                ? " Note: this is a new plain-C# script (not a UdonSharpBehaviour) - it runs in the editor but is stripped from VRChat world uploads, so it won't ship at runtime. Use create-usharp for runtime logic."
                : string.Empty;
            // A deferred note may span several lines. It rides across the reload inside the ledger's JSON
            // recipe, which escapes newlines like any other character, so nothing is lost. The older file
            // channel that truncated at the first newline no longer exists: without a durable job there is
            // now no response channel to withhold at all, so every deferral goes through the ledger.
            // Measured by sending two extra lines through and reading both back.
            string summary = "Wrote script " + assetPath + " and imported it. The post-compile report below IS"
                + " this write's verdict, so nothing needs to follow this call - do not reimport it, and do not"
                + " read the console for it." + strippedNote + Environment.NewLine + history;

            // Importing a script compiles it, so the response is withheld until that compile and its domain
            // reload settle and the summary rides across with them. Returning early left the caller no verdict
            // at all, and the obvious next call - a console read - either queued behind the very compile it was
            // waiting on, or answered from before it and reported a failed build as a clean one.
            if (TryDeferWithReloadNote(summary))
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                return string.Empty;
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            return summary + Environment.NewLine + FormatEditorStatus();
        }

        /// <summary>One validated file plan for <c>script-update-or-create-batch</c>.</summary>
        private sealed class BatchScriptWritePlan
        {
            /// <summary>One-based position in the caller's files array.</summary>
            public int Index;

            /// <summary>Normalized writable project path ending in .cs.</summary>
            public string AssetPath;

            /// <summary>Complete C# source text to write verbatim.</summary>
            public string Content;

            /// <summary>True when the target file did not exist before the batch.</summary>
            public bool IsNewFile;

            /// <summary>True when an existing file starts with a UTF-8 byte order mark.</summary>
            public bool HadBom;

            /// <summary>Existing file bytes read during validation, or null for a new file.</summary>
            public byte[] OriginalBytes;

            /// <summary>True when an existing file already holds the exact requested bytes.</summary>
            public bool Unchanged;
        }

        /// <summary>
        /// Creates or overwrites N C# script assets atomically in one call (<c>script-update-or-create-batch</c>),
        /// capturing pre-write and after-write versions in <c>.conduit/history</c>, suppressing UdonSharp's
        /// auto-compile watcher across the writes, importing inside one <see cref="AssetDatabase"/> batch scope,
        /// and requesting a single script compile.
        /// </summary>
        /// <param name="args">Validated command arguments carrying required <c>files</c> and optional <c>report</c> (<c>full</c> or <c>summary</c>).</param>
        /// <returns>Per-file evidence and the post-compile report, or an all-or-nothing refusal.</returns>
        internal static string ScriptUpdateOrCreateBatchCommand(ConduitArgs args)
        {
            return RunScriptUpdateOrCreateBatch(
                args.GetToken("files"),
                args.GetNonEmptyString("report", BATCH_REPORT_FULL));
        }

        /// <summary>
        /// Executes <c>script-update-or-create-batch</c> from a parsed JSON array or project <c>.json</c> path token.
        /// </summary>
        /// <param name="filesToken">JSON array of <c>{assetPath, content}</c> objects or string path to a project <c>.json</c> file.</param>
        /// <param name="report">Report verbosity (<c>"full"</c> or <c>"summary"</c>).</param>
        /// <returns>Per-file evidence and the post-compile report, or an all-or-nothing refusal.</returns>
        private static string RunScriptUpdateOrCreateBatch(JToken filesToken, string report)
        {
            string playModeRefusal = ScriptWriteRefusedInPlayMode("script-update-or-create-batch");
            if (playModeRefusal != null) return playModeRefusal;

            if (string.IsNullOrEmpty(report))
            {
                report = BATCH_REPORT_FULL;
            }
            else if (report != BATCH_REPORT_FULL && report != BATCH_REPORT_SUMMARY)
            {
                return "Unknown report '" + report + "': use full or summary. Nothing was written.";
            }

            List<BatchScriptWritePlan> plans;
            try
            {
                JArray array;
                if (filesToken is JArray directArray)
                {
                    array = directArray;
                }
                else if (filesToken != null && filesToken.Type == JTokenType.String)
                {
                    array = JArray.Parse(ReadBatchEditPayload((string)filesToken));
                }
                else
                {
                    return "Invalid files: expected a non-empty array of {assetPath, content} objects or a project .json file path. Nothing was written.";
                }

                plans = ParseBatchScriptWritePayload(array);
            }
            catch (Exception ex)
            {
                return "Invalid files: " + ex.Message + " Nothing was written.";
            }

            var dirtyPlans = new List<BatchScriptWritePlan>(plans.Count);
            var existingOriginals = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (BatchScriptWritePlan plan in plans)
            {
                if (plan.Unchanged)
                {
                    RecordScriptReadHash(plan.AssetPath);
                    continue;
                }

                dirtyPlans.Add(plan);
                if (!plan.IsNewFile && plan.OriginalBytes != null)
                {
                    existingOriginals[plan.AssetPath] = plan.OriginalBytes;
                }
            }

            if (dirtyPlans.Count == 0)
            {
                return "No change: all " + plans.Count + " file(s) already contain these exact bytes. No write, history capture or compile occurred.";
            }

            if (existingOriginals.Count == 0)
            {
                return ApplyBatchScriptWritePlans(plans, dirtyPlans, report, "History: all written file(s) are new; no prior versions existed.");
            }

            return WithFileHistory(existingOriginals, "script-update-or-create-batch", history =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    return "Refused: editor entered Play Mode during history preparation. Nothing was written." + Environment.NewLine + history;
                }

                foreach (BatchScriptWritePlan plan in dirtyPlans)
                {
                    if (!plan.IsNewFile && !FileHistoryCurrentMatches(plan.AssetPath, plan.OriginalBytes))
                    {
                        return "Refused: " + plan.AssetPath + " changed during history preparation. Nothing was written." + Environment.NewLine + history;
                    }
                }

                return ApplyBatchScriptWritePlans(plans, dirtyPlans, report, history);
            });
        }

        /// <summary>
        /// Parses and strictly validates every item of a <c>script-update-or-create-batch</c> payload before touching disk.
        /// </summary>
        /// <param name="array">Parsed array of <c>{assetPath, content}</c> entries.</param>
        /// <returns>Validated file plans in payload order.</returns>
        private static List<BatchScriptWritePlan> ParseBatchScriptWritePayload(JArray array)
        {
            if (array == null || array.Count == 0)
            {
                throw new InvalidOperationException("the files array is empty.");
            }

            var plans = new List<BatchScriptWritePlan>(array.Count);
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < array.Count; i++)
            {
                int index = i + 1;
                if (!(array[i] is JObject item))
                {
                    throw new InvalidOperationException("file " + index + " is not an object.");
                }

                foreach (JProperty property in item.Properties())
                {
                    if (property.Name != "assetPath" && property.Name != "content")
                    {
                        throw new InvalidOperationException(
                            "file " + index + " has unknown key '" + property.Name + "'. Allowed keys: assetPath, content.");
                    }
                }

                JToken pathToken = item["assetPath"];
                string rawPath = pathToken != null && pathToken.Type == JTokenType.String ? (string)pathToken : null;
                if (string.IsNullOrWhiteSpace(rawPath))
                {
                    throw new InvalidOperationException("file " + index + " is missing non-empty string 'assetPath'.");
                }

                string assetPath = NormalizeAssetPath(rawPath);
                if (IsShaderSourceFile(assetPath))
                {
                    throw new InvalidOperationException(
                        "file " + index + ": shader sources are written with shader-update-or-create, which returns the shader compiler's verdict and works in Play Mode. Got '" + assetPath + "'.");
                }

                if (!assetPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("file " + index + ": script path must end in .cs. Got '" + assetPath + "'.");
                }

                string pathError;
                if (!TryValidateWritableScriptAssetPath(assetPath, out pathError))
                {
                    throw new InvalidOperationException("file " + index + ": " + pathError + " Got '" + assetPath + "'.");
                }

                if (!seenPaths.Add(assetPath))
                {
                    throw new InvalidOperationException("file " + index + ": duplicate assetPath '" + assetPath + "' in the same batch.");
                }

                JToken contentToken = item["content"];
                string content = contentToken != null && contentToken.Type == JTokenType.String ? (string)contentToken : null;
                if (string.IsNullOrEmpty(content) || content.Trim().Length == 0)
                {
                    throw new InvalidOperationException("file " + index + " ('" + assetPath + "') has empty 'content'.");
                }

                bool isNewFile = !File.Exists(assetPath);
                if (IsWorldsProject && isNewFile && DeclaresUdonSharpBehaviour(content))
                {
                    throw new InvalidOperationException(
                        "file " + index + " ('" + assetPath + "') declares a new UdonSharpBehaviour. Run create-usharp-batch (or create-usharp) first to create and link its UdonSharpProgramAsset, then overwrite its body.");
                }

                bool hadBom = false;
                byte[] originalBytes = null;
                if (!isNewFile)
                {
                    originalBytes = File.ReadAllBytes(assetPath);
                    hadBom = originalBytes.Length >= 3
                        && originalBytes[0] == 0xEF
                        && originalBytes[1] == 0xBB
                        && originalBytes[2] == 0xBF;
                }

                bool unchanged = !isNewFile && FileHistoryUtf8Matches(originalBytes, content, hadBom);
                plans.Add(new BatchScriptWritePlan
                {
                    Index = index,
                    AssetPath = assetPath,
                    Content = content,
                    IsNewFile = isNewFile,
                    HadBom = hadBom,
                    OriginalBytes = originalBytes,
                    Unchanged = unchanged,
                });
            }

            return plans;
        }

        /// <summary>
        /// Writes all dirty files for <c>script-update-or-create-batch</c> with UdonSharp auto-compile suppressed,
        /// rolls back on any I/O failure, records post-write <c>.conduit/history</c> snapshots, and imports once.
        /// </summary>
        /// <param name="allPlans">Every plan in payload order, including unchanged entries.</param>
        /// <param name="dirtyPlans">Subset of plans whose bytes differ from disk.</param>
        /// <param name="report">Report verbosity (<c>"full"</c> or <c>"summary"</c>).</param>
        /// <param name="history">Pre-write history capture evidence.</param>
        /// <returns>Batch result or withheld post-compile response.</returns>
        private static string ApplyBatchScriptWritePlans(
            List<BatchScriptWritePlan> allPlans,
            List<BatchScriptWritePlan> dirtyPlans,
            string report,
            string history)
        {
            bool suppressed = SuppressAutoCompileForBatch();
            var written = new List<BatchScriptWritePlan>(dirtyPlans.Count);
            Action releaseHistoryWrite = HoldFileHistoryWrite();

            try
            {
                foreach (BatchScriptWritePlan plan in dirtyPlans)
                {
                    try
                    {
                        string directory = Path.GetDirectoryName(plan.AssetPath);
                        if (plan.AssetPath.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                        }
                        else
                        {
                            EnsureAssetFolder(directory);
                        }

                        File.WriteAllText(plan.AssetPath, plan.Content, new UTF8Encoding(plan.HadBom));
                        written.Add(plan);
                    }
                    catch (Exception ex)
                    {
                        string rollback = RollBackBatchScriptWrites(written);
                        if (suppressed)
                        {
                            RestoreAutoCompileFromStash("batch script write failure");
                        }

                        releaseHistoryWrite();
                        return "I/O failure writing " + plan.AssetPath + ": " + ex.Message + ". " + rollback + Environment.NewLine + history;
                    }
                }

                var completed = new Dictionary<string, byte[]>(written.Count, StringComparer.OrdinalIgnoreCase);
                foreach (BatchScriptWritePlan plan in written)
                {
                    completed[plan.AssetPath] = FileHistoryWrittenBytes(plan.Content, plan.HadBom);
                }

                return WithFileHistory(completed, "script-update-or-create-batch", after =>
                    ImportBatchScriptWritePlans(allPlans, written, report, history + Environment.NewLine + after, suppressed),
                    "after-write", releaseHistoryWrite);
            }
            catch
            {
                releaseHistoryWrite();
                if (suppressed) RestoreAutoCompileFromStash("batch script post-write preparation failed");
                throw;
            }
        }

        /// <summary>
        /// Defer-arms the job ledger first, then imports all written scripts and requests a single compile,
        /// matching <c>udon-batch-edit</c>'s exact proven reload-deferral sequence.
        /// </summary>
        /// <param name="allPlans">All requested plans in payload order.</param>
        /// <param name="written">Plans written to disk.</param>
        /// <param name="report">Report mode (<c>"full"</c> or <c>"summary"</c>).</param>
        /// <param name="history">Combined pre-write and after-write history evidence.</param>
        /// <param name="suppressed">Whether UdonSharp auto-compile suppression must arm its restore fallback.</param>
        /// <returns>Batch summary or withheld post-compile response.</returns>
        private static string ImportBatchScriptWritePlans(
            List<BatchScriptWritePlan> allPlans,
            List<BatchScriptWritePlan> written,
            string report,
            string history,
            bool suppressed)
        {
            int createdCount = 0;
            int updatedCount = 0;
            int unchangedCount = allPlans.Count - written.Count;
            var strippedPaths = new List<string>();
            foreach (BatchScriptWritePlan plan in written)
            {
                RecordScriptReadHash(plan.AssetPath);
                if (plan.IsNewFile)
                {
                    createdCount++;
                    bool shipsAsUdon = DeclaresUdonSharpBehaviour(plan.Content);
                    bool isEditorScript = plan.AssetPath.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (IsVrchatProject && !shipsAsUdon && !isEditorScript)
                    {
                        strippedPaths.Add(plan.AssetPath);
                    }
                }
                else
                {
                    updatedCount++;
                }
            }

            string suppressionNote = suppressed
                ? " UdonSharp auto-compile was suppressed for the batch and restores after the reload."
                : string.Empty;
            string strippedNote = strippedPaths.Count > 0
                ? " Note: new plain-C# runtime script(s) (" + string.Join(", ", strippedPaths) + ") run in the editor but are stripped from VRChat world uploads - use create-usharp-batch for runtime Udon logic."
                : string.Empty;

            var summaryBuilder = new StringBuilder();
            summaryBuilder.Append("Batch-wrote ").Append(written.Count).Append(" script(s) (")
                .Append(createdCount).Append(" created, ").Append(updatedCount).Append(" overwritten");
            if (unchangedCount > 0)
            {
                summaryBuilder.Append(", ").Append(unchangedCount).Append(" unchanged");
            }

            summaryBuilder.Append(") and requested one compile. The post-compile report below IS this batch's verdict - do not reimport and do not poll status.")
                .Append(suppressionNote)
                .Append(strippedNote);

            if (report == BATCH_REPORT_FULL)
            {
                foreach (BatchScriptWritePlan plan in allPlans)
                {
                    int lineCount = CountBatchChar(plan.Content, '\n') + 1;
                    string statusLabel = plan.Unchanged ? "unchanged" : (plan.IsNewFile ? "created" : "overwritten");
                    summaryBuilder.Append(Environment.NewLine)
                        .Append("file ").Append(plan.Index).Append(": ").Append(plan.AssetPath)
                        .Append(" (").Append(statusLabel).Append(", ").Append(lineCount).Append(" lines)");
                }
            }

            summaryBuilder.Append(Environment.NewLine).Append(history);
            string summary = summaryBuilder.ToString();

            if (suppressed)
            {
                ArmAutoCompileRestoreFallback();
            }

            bool deferred = TryDeferWithReloadNote(summary);
            foreach (BatchScriptWritePlan plan in written)
            {
                AssetDatabase.ImportAsset(plan.AssetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            }

            CompilationPipeline.RequestScriptCompilation();
            return deferred
                ? string.Empty
                : summary + Environment.NewLine + FormatEditorStatus();
        }

        /// <summary>
        /// Restores or deletes every file already written during a mid-batch I/O failure so the project stays clean.
        /// </summary>
        /// <param name="written">Plans written before the failure occurred.</param>
        /// <returns>Truthful rollback outcome description.</returns>
        private static string RollBackBatchScriptWrites(List<BatchScriptWritePlan> written)
        {
            if (written == null || written.Count == 0)
            {
                return "Nothing had been written yet, so no rollback was needed.";
            }

            var failures = new List<string>();
            foreach (BatchScriptWritePlan plan in written)
            {
                try
                {
                    if (plan.IsNewFile)
                    {
                        if (File.Exists(plan.AssetPath)) File.Delete(plan.AssetPath);
                    }
                    else if (plan.OriginalBytes != null)
                    {
                        File.WriteAllBytes(plan.AssetPath, plan.OriginalBytes);
                    }
                }
                catch (Exception ex)
                {
                    failures.Add(plan.AssetPath + " (" + ex.Message + ")");
                }
            }

            return failures.Count == 0
                ? "Rolled back " + written.Count + " already-written file(s)."
                : "Rollback incomplete - could not restore: " + string.Join(", ", failures) + ". Inspect file-history and restore affected pre-batch revisions.";
        }

        /// <summary>
        /// Matches a real class declaration inheriting <c>UdonSharpBehaviour</c>, allowing a generic parameter
        /// list and other base types in the list. Anchored on <c>class</c> so the name alone never matches.
        /// </summary>
        private static readonly Regex UdonSharpDeclarationPattern = new Regex(
            @"\bclass\s+[A-Za-z_]\w*\s*(?:<[^>]*>)?\s*:\s*[^{;]*\bUdonSharpBehaviour\b",
            RegexOptions.Compiled);

        /// <summary>
        /// True when the script content DECLARES a class inheriting <c>UdonSharpBehaviour</c>. Used to gate
        /// direct writes of new U# behaviours toward the create-usharp workflow.
        /// </summary>
        /// <remarks>
        /// Comments and string literals are removed before matching. Testing the raw text for the substring
        /// fired on the type NAME appearing anywhere at all - a doc comment, an explanatory line, a generator
        /// emitting U# source - and refused the write while confidently describing a declaration the file did
        /// not contain. The guard itself is worth keeping; only the test was too broad.
        /// </remarks>
        /// <param name="content">The C# source about to be written.</param>
        /// <returns><c>true</c> if the source declares a class inheriting UdonSharpBehaviour.</returns>
        private static bool DeclaresUdonSharpBehaviour(string content)
        {
            if (string.IsNullOrEmpty(content))
            {
                return false;
            }

            return UdonSharpDeclarationPattern.IsMatch(StripCommentsAndStringLiterals(content));
        }

        /// <summary>
        /// Returns the source with comments and string literals removed, so a textual search sees CODE only.
        /// </summary>
        /// <remarks>
        /// Single pass, left to right, because the constructs nest in one direction: a quote inside a comment
        /// is comment text and a slash pair inside a string is string text, and whichever opens first wins.
        /// Layout is otherwise preserved so line-based reporting still lines up.
        /// </remarks>
        /// <param name="source">C# source text.</param>
        /// <returns>The source with comment and literal spans dropped.</returns>
        private static string StripCommentsAndStringLiterals(string source)
        {
            var builder = new StringBuilder(source.Length);
            var index = 0;

            while (index < source.Length)
            {
                var current = source[index];
                var next = index + 1 < source.Length ? source[index + 1] : '\0';

                if (current == '/' && next == '/')
                {
                    while (index < source.Length && source[index] != '\n') index++;
                    continue;
                }

                if (current == '/' && next == '*')
                {
                    index += 2;
                    while (index + 1 < source.Length && !(source[index] == '*' && source[index + 1] == '/')) index++;
                    index = System.Math.Min(index + 2, source.Length);
                    continue;
                }

                if (current == '@' && next == '"')
                {
                    // Verbatim string: a doubled quote is an escaped quote, not the end.
                    index += 2;
                    while (index < source.Length)
                    {
                        if (source[index] != '"') { index++; continue; }
                        if (index + 1 < source.Length && source[index + 1] == '"') { index += 2; continue; }
                        index++;
                        break;
                    }

                    continue;
                }

                if (current == '"' || current == '\'')
                {
                    var quote = current;
                    index++;
                    while (index < source.Length)
                    {
                        if (source[index] == '\\') { index += 2; continue; }
                        if (source[index] == quote) { index++; break; }
                        index++;
                    }

                    continue;
                }

                builder.Append(current);
                index++;
            }

            return builder.ToString();
        }

        /// <summary>
        /// Reads a script or shader file in full, or a one-based line-numbered slice from it (<c>script-read</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying required <c>assetPath</c> and optional <c>startLine</c> and <c>count</c>.</param>
        /// <returns>The requested file text or line-numbered slice, or a not-found/usage error.</returns>
        internal static string ScriptReadCommand(ConduitArgs args)
        {
            string assetPath = NormalizeAssetPath(args.GetString("assetPath"));
            if (string.IsNullOrEmpty(assetPath))
            {
                return "Usage: script-read <assetPath> [startLine] [count]";
            }

            if (!File.Exists(assetPath))
            {
                return "Script not found: " + assetPath;
            }

            // Record the file's current hash so udon-batch-edit and shader-batch-edit can enforce read-before-edit:
            // an edit is only accepted while the file still matches what the caller last saw through the bridge.
            // A line-slice read still records the full file's hash, because the gate is per-file.
            RecordScriptReadHash(assetPath);

            string[] lines = File.ReadAllLines(assetPath, Encoding.UTF8);
            if (!args.HasNonEmpty("startLine") && !args.HasNonEmpty("count"))
            {
                return string.Join(Environment.NewLine, lines);
            }

            // The start line takes no ceiling: it is an offset into the file, not a quantity.
            int start = args.GetPositiveInt("startLine", 1);
            int count = args.GetPositiveInt("count", 80, MAX_SCRIPT_READ_LINES);
            var builder = new StringBuilder();
            for (int i = start - 1; i < lines.Length && i < start - 1 + count; i++)
            {
                builder.Append(i + 1).Append(": ").AppendLine(lines[i]);
            }

            return builder.ToString().TrimEnd();
        }

        /// <summary>
        /// Deletes a C# script asset through AssetDatabase and waits for the resulting compile (<c>script-delete</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying required <c>assetPath</c>.</param>
        /// <returns>A confirmation line with post-compile report, or a validation/Play Mode refusal.</returns>
        internal static string ScriptDeleteCommand(ConduitArgs args)
        {
            string playModeRefusal = ScriptWriteRefusedInPlayMode("script-delete");
            if (playModeRefusal != null) return playModeRefusal;

            string assetPath = NormalizeAssetPath(args.GetString("assetPath"));
            if (string.IsNullOrEmpty(assetPath) || !assetPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                return "Usage: script-delete <Assets/path.cs | Packages/embedded.id/path.cs>";
            }

            string pathError;
            if (!TryValidateWritableScriptAssetPath(assetPath, out pathError))
            {
                return pathError;
            }

            if (!AssetDatabase.DeleteAsset(assetPath))
            {
                return "Failed to delete script: " + assetPath;
            }

            // The guard above admits only a .cs, so removing it always rebuilds the script assemblies and
            // UdonSharp rebuilds every U# program with them. Arm the deferral before the import so the
            // caller receives the post-compile report rather than a reply the editor cannot follow.
            string deletedSummary = "Deleted script " + assetPath + ".";
            if (TryDeferWithReloadNote(deletedSummary))
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                return string.Empty;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return deletedSummary;
        }

        /// <summary>
        /// The refusal every verb that writes, creates, deletes or restores a script returns while Play Mode is active
        /// or changing, or null when the write may go ahead. A script changed in Play Mode starts a compile that Play
        /// Mode holds back, and the bridge then waits on that compile until Play Mode ends, so the refusal comes before
        /// anything is touched and says so, with the editor state it read.
        /// </summary>
        /// <param name="verb">The verb being refused, named in the reply.</param>
        /// <returns>The refusal, or null when Play Mode is off.</returns>
        private static string ScriptWriteRefusedInPlayMode(string verb)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) return null;

            return verb + " refused: Play Mode is active or changing, and a script changed now starts a compile that Play Mode "
                + "holds back until it ends. Nothing was written, created, deleted or restored. Exit Play Mode, then run it again."
                + Environment.NewLine + FormatEditorStatus();
        }

        #endregion

    }
}
