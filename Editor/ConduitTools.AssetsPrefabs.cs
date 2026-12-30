/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Prefab assets and Prefab Mode: create, open, save, close, unpack and instantiate.
    /// </summary>
    internal static partial class ConduitBridge
    {



        /// <summary>
        /// Closes the active prefab editing stage after explicitly saving or discarding its changes.
        /// </summary>
        /// <param name="args">Typed arguments carrying optional <c>save</c> flag (defaults to true when omitted).</param>
        /// <returns>A confirmation line, validation error, or save/discard failure.</returns>
        internal static string AssetsPrefabCloseCommand(ConduitArgs args)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage == null)
            {
                return "No prefab stage is currently open.";
            }

            bool save = true;
            var rawSave = args.GetTrimmedString("save");
            if (rawSave.Length > 0 && !TryParseBoolLoose(rawSave, out save))
            {
                return "Usage: assets-prefab-close [true|false]";
            }

            string error;
            if (save)
            {
                if (!TrySavePrefabStageWithoutDialog(stage, out error))
                {
                    return error;
                }
            }
            else if (!TryDiscardPrefabStageWithoutDialog(stage, out error))
            {
                return error;
            }

            string assetPath = stage.assetPath;
            StageUtility.GoBackToPreviousStage();
            return save
                ? "Saved and closed prefab " + assetPath + "."
                : "Discarded changes and closed prefab " + assetPath + ".";
        }

        /// <summary>
        /// Creates a prefab asset from a scene object.
        /// </summary>
        /// <param name="args">Typed arguments carrying GameObject <c>target</c> and prefab <c>assetPath</c>.</param>
        /// <returns>A confirmation line or a validation error.</returns>
        internal static string AssetsPrefabCreateCommand(ConduitArgs args)
        {
            if (!args.HasNonEmpty("target") || !args.HasNonEmpty("assetPath"))
            {
                return "Usage: assets-prefab-create <target> <assetPath>";
            }

            GameObject gameObject;
            var error = TryFindGameObject(args.GetString("target"), out gameObject);
            if (error != null)
            {
                return error;
            }

            var assetPath = NormalizeAssetPath(args.GetString("assetPath"));
            if (!assetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || !assetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                return "Prefab path must be an Assets/*.prefab path.";
            }

            EnsureAssetFolder(Path.GetDirectoryName(assetPath));
            PrefabUtility.SaveAsPrefabAssetAndConnect(gameObject, assetPath, InteractionMode.AutomatedAction);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            return "Created prefab " + assetPath + ".";
        }

        /// <summary>
        /// Unpacks a prefab instance in an open scene, replacing the link with plain GameObjects. Used when
        /// deriving a new variant from an existing prefab, so the restructure is direct editing rather than
        /// a pile of instance overrides.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c> and optional <c>mode</c> (<c>outermost</c> or <c>completely</c>).</param>
        /// <returns>A confirmation carrying the object, source prefab, mode and nested-instance count, or a refusal.</returns>
        internal static string AssetsPrefabUnpackCommand(ConduitArgs args)
        {
            var target = args.GetTrimmedString("target");
            if (target.Length == 0)
            {
                return "Usage: assets-prefab-unpack <target> [mode:outermost|completely]";
            }

            // Unpacking targets a prefab instance in a scene. Inside a stage you are editing the asset
            // itself, where the operation has no meaning, so refuse rather than do something surprising.
            if (PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                return "Refusing to unpack while Prefab Mode is open: unpacking applies to a prefab instance in a scene, not to the contents of a stage. Close the stage with assets-prefab-close first.";
            }

            var mode = PrefabUnpackMode.OutermostRoot;
            var requestedMode = args.GetTrimmedString("mode");
            if (requestedMode.Length > 0)
            {
                var requested = requestedMode.ToLowerInvariant();
                if (requested == "completely")
                {
                    mode = PrefabUnpackMode.Completely;
                }
                else if (requested != "outermost")
                {
                    return "Unknown unpack mode: " + requestedMode + ". Use 'outermost' (default) or 'completely'.";
                }
            }

            GameObject gameObject;
            var error = TryFindGameObject(target, out gameObject);
            if (error != null)
            {
                return error;
            }

            // Resolving to the instance root means passing a child of an instance still unpacks the right
            // object instead of erroring, which is the common case when targeting by name.
            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(gameObject);
            if (root == null)
            {
                return "Not part of a prefab instance: " + gameObject.name + " (#" + gameObject.GetInstanceID() + "). Nothing to unpack.";
            }

            var resolvedFromChild = root != gameObject;
            var sourcePath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root);
            var rootLabel = root.name + " (#" + root.GetInstanceID() + ")";

            PrefabUtility.UnpackPrefabInstance(root, mode, InteractionMode.UserAction);

            // Report what actually survived: OutermostRoot leaves nested instances linked, Completely does not,
            // and the caller needs to know which they got rather than assume.
            var remaining = 0;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (PrefabUtility.IsAnyPrefabInstanceRoot(child.gameObject))
                {
                    remaining++;
                }
            }

            return "Unpacked " + rootLabel + ", was an instance of " + sourcePath + ", mode " + mode + "."
                + (resolvedFromChild ? " Resolved up from the child that was passed." : string.Empty)
                + " Nested prefab instances still linked inside it: " + remaining + ".";
        }

        /// <summary>
        /// Instantiates a prefab into the scene named by the required scene argument, with an optional parent
        /// that must be in that same scene and an optional world position.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>scene</c>, <c>prefabPath</c>, and optional <c>parent</c> and world <c>position</c>.</param>
        /// <returns>A JSON GameObject reference for the new instance, or a validation error that created nothing.</returns>
        internal static string AssetsPrefabInstantiateCommand(ConduitArgs args)
        {
            UnityEngine.SceneManagement.Scene scene;
            var sceneError = TryResolveRequiredScene(args.GetString("scene"), out scene);
            if (sceneError != null)
            {
                return sceneError;
            }

            var rawPrefabPath = args.GetTrimmedString("prefabPath");
            if (rawPrefabPath.Length == 0)
            {
                return "Usage: assets-prefab-instantiate <scene> <prefabPath> [parent] [position]";
            }

            var prefabPath = NormalizeAssetPath(rawPrefabPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                return "Prefab not found: " + prefabPath;
            }

            GameObject parent = null;
            var rawParent = args.GetTrimmedString("parent");
            if (!IsRootTarget(rawParent))
            {
                var parentError = TryFindGameObject(rawParent, out parent);
                if (parentError == null)
                {
                    parentError = CheckParentInScene(parent, scene);
                }

                if (parentError != null)
                {
                    return parentError;
                }
            }

            var hasPosition = false;
            var position = Vector3.zero;
            var rawPosition = args.GetTrimmedString("position");
            if (rawPosition.Length > 0)
            {
                float px, py, pz;
                if (TryParseVector3(rawPosition, out position))
                {
                    hasPosition = true;
                }
                else if (rawPosition[0] == '{' &&
                    TryReadJsonFloat(rawPosition, "x", out px) &&
                    TryReadJsonFloat(rawPosition, "y", out py) &&
                    TryReadJsonFloat(rawPosition, "z", out pz))
                {
                    position = new Vector3(px, py, pz);
                    hasPosition = true;
                }
                else
                {
                    return "Invalid position '" + rawPosition +
                        "'. Expected three numbers 'x y z' or {\"x\":...,\"y\":...,\"z\":...} in world coordinates. Nothing was created.";
                }
            }

            var instanceObject = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject;
            if (instanceObject == null)
            {
                return "Failed to instantiate prefab: " + prefabPath;
            }

            if (parent != null)
            {
                instanceObject.transform.SetParent(parent.transform, false);
            }

            if (hasPosition)
            {
                instanceObject.transform.position = position;
            }

            RegisterCreatedUndo(instanceObject, "Instantiate Prefab");
            MarkGameObjectSceneDirty(instanceObject);
            return JsonGameObject(instanceObject);
        }

        /// <summary>
        /// Opens a prefab asset or the prefab source of a scene instance in prefab mode.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>targetOrPath</c> (prefab asset path or scene GameObject target).</param>
        /// <returns>A confirmation line with the opened prefab path.</returns>
        internal static string AssetsPrefabOpenCommand(ConduitArgs args)
        {
            var targetOrPath = args.GetTrimmedString("targetOrPath");
            if (targetOrPath.Length == 0)
            {
                return "Usage: assets-prefab-open <targetOrPath>";
            }

            var assetPath = NormalizeAssetPath(targetOrPath);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(assetPath) == null)
            {
                GameObject gameObject;
                var error = TryFindGameObject(targetOrPath, out gameObject);
                if (error != null)
                {
                    return error;
                }

                assetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(gameObject);
            }

            if (string.IsNullOrEmpty(assetPath))
            {
                return "Target is not a prefab asset or prefab instance.";
            }

            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefabAsset == null)
            {
                return "Prefab asset could not be loaded at " + assetPath + ".";
            }

            AssetDatabase.OpenAsset(prefabAsset);
            return "Opened prefab " + assetPath + ".";
        }

        /// <summary>
        /// Saves the current prefab editing stage.
        /// </summary>
        /// <param name="args">Typed command arguments (unused; <c>assets-prefab-save</c> takes no parameters).</param>
        /// <returns>A confirmation line or a missing-stage error.</returns>
        internal static string AssetsPrefabSaveCommand(ConduitArgs args)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage == null)
            {
                return "No prefab stage is currently open.";
            }

            string error;
            if (!TrySavePrefabStageWithoutDialog(stage, out error))
            {
                return error;
            }

            return "Saved prefab " + stage.assetPath + " and cleared its Prefab Mode dirty state.";
        }

        /// <summary>
        /// Saves a prefab through the PUBLIC out-bool asset API, then clears the stage dirtiness explicitly
        /// so a later automated close does not prompt. The internal PrefabStage.SavePrefab is deliberately
        /// NOT used: on failure it raises a modal that blocks the editor thread, so the caller never
        /// receives the error and simply times out with a dialog left on screen for a human to dismiss.
        /// The public API fails by returning false and logging the reason, which is why it is reachable at
        /// all - see the console diff appended to the error below.
        /// </summary>
        /// <param name="stage">Active prefab editing stage to save.</param>
        /// <param name="error">Actionable failure report when Unity could not save the stage.</param>
        /// <returns>True only when Unity reports that the prefab save succeeded.</returns>
        private static bool TrySavePrefabStageWithoutDialog(PrefabStage stage, out string error)
        {
            error = null;
            if (stage == null || stage.prefabContentsRoot == null || string.IsNullOrEmpty(stage.assetPath))
            {
                error = "The active prefab stage is invalid and cannot be saved.";
                return false;
            }

            int consoleEntriesBeforeSave = ReadConsoleEntries().Count;

            try
            {
                bool success;
                PrefabUtility.SaveAsPrefabAsset(stage.prefabContentsRoot, stage.assetPath, out success);
                if (!success)
                {
                    error = "Unity refused to save prefab " + stage.assetPath + "; the prefab stage remains open." + DescribeConsoleErrorsSince(consoleEntriesBeforeSave);
                    return false;
                }

                stage.ClearDirtiness();
                AssetDatabase.SaveAssets();
                return true;
            }
            catch (Exception ex)
            {
                error = "Failed to save prefab " + stage.assetPath + ": " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Discards prefab-stage changes through Unity's stage lifecycle so an explicit no-save close cannot
        /// raise a blocking confirmation dialog.
        /// </summary>
        /// <param name="stage">Active prefab editing stage whose changes should be discarded.</param>
        /// <param name="error">Actionable failure report when Unity could not discard the stage changes.</param>
        /// <returns>True when the stage is clean and safe to close without prompting.</returns>
        private static bool TryDiscardPrefabStageWithoutDialog(PrefabStage stage, out string error)
        {
            error = null;
            if (stage == null)
            {
                error = "No prefab stage is currently open.";
                return false;
            }

            try
            {
                MethodInfo discardChanges = typeof(PrefabStage).GetMethod(
                    "DiscardChanges",
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    Type.EmptyTypes,
                    null);

                if (discardChanges != null)
                {
                    discardChanges.Invoke(stage, null);
                }
                else
                {
                    stage.ClearDirtiness();
                }

                return true;
            }
            catch (TargetInvocationException ex)
            {
                Exception cause = ex.InnerException ?? ex;
                error = "Failed to discard prefab-stage changes: " + cause.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = "Failed to discard prefab-stage changes: " + ex.Message;
                return false;
            }
        }
    }
}
