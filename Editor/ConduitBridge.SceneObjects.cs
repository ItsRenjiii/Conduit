/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Scene object verbs: project status, scene/asset saving, hierarchy reads, creation, renaming,
    /// reparenting, sibling ordering, and local transform updates.
    /// </summary>
    internal static partial class ConduitBridge
    {
        #region Project and Save Commands

        /// <summary>
        /// Reports Unity project kind, active scene, build target, and editor status information.
        /// </summary>
        /// <param name="args">Typed arguments (unused; verb takes no parameters).</param>
        /// <returns>Text report for the current project and editor state.</returns>
        internal static string ProjectInfoCommand(ConduitArgs args)
        {
            return FormatProjectInfo();
        }

        /// <summary>
        /// Saves dirty assets through AssetDatabase and returns the editor state.
        /// </summary>
        /// <param name="args">Typed arguments (unused; verb takes no parameters).</param>
        /// <returns>A confirmation line and editor status.</returns>
        internal static string SaveAssetsCommand(ConduitArgs args)
        {
            return SaveAssets();
        }

        /// <summary>
        /// Saves the one scene named by the required <c>scene</c> argument and returns Unity's save result.
        /// No other open scene is touched, and a scene that has never been saved is refused because saving it
        /// would need a Save As dialog.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>scene</c>.</param>
        /// <returns>The save result and editor status, or a refusal that saved nothing.</returns>
        internal static string SaveScenesCommand(ConduitArgs args)
        {
            Scene scene;
            var sceneError = TryResolveRequiredScene(args.GetTrimmedString("scene"), out scene);
            if (sceneError != null)
            {
                return sceneError;
            }

            var path = scene.path;
            if (string.IsNullOrEmpty(path))
            {
                return "Scene " + scene.name + " has never been saved, so it has no asset path and saving it would need a Save As dialog. Nothing was saved.";
            }

            var saved = EditorSceneManager.SaveScene(scene);
            return (saved ? "Saved scene " : "Failed to save scene ") + path + ". SaveScene returned: " + saved + Environment.NewLine + FormatEditorStatus();
        }

        #endregion

        #region Scene Object Commands

        /// <summary>
        /// Formats one loaded scene's hierarchy as an indented text tree, or as a compact name-only tree when
        /// <c>names</c> is requested.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>scene</c>, optional <c>maxDepth</c> (default 12), and optional <c>names</c>.</param>
        /// <returns>Formatted hierarchy text, or a refusal when the scene or mode is invalid.</returns>
        internal static string SceneTreeCommand(ConduitArgs args)
        {
            Scene scene;
            var sceneError = TryResolveRequiredScene(args.GetTrimmedString("scene"), out scene);
            if (sceneError != null)
            {
                return sceneError;
            }

            bool namesOnly;
            string namesError;
            if (!TryResolveNamesTreeMode(args, out namesOnly, out namesError))
            {
                return namesError;
            }

            var maxDepth = args.GetPositiveInt("maxDepth", 12);
            return namesOnly ? FormatSceneNameTree(scene, maxDepth) : FormatSceneTree(scene, maxDepth);
        }

        /// <summary>
        /// Builds a text report for one resolved GameObject target, including the scene it lives in.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>nameOrPathOrId</c>.</param>
        /// <returns>Formatted GameObject details or a lookup error.</returns>
        internal static string FindObjectCommand(ConduitArgs args)
        {
            return FindObjectReport(args.GetString("nameOrPathOrId"));
        }

        /// <summary>
        /// Creates an empty GameObject in the scene named by the required <c>scene</c> argument. A root object
        /// lands in that scene; an optional <c>parent</c> must itself be in that scene, or nothing is created.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>scene</c>, <c>name</c>, and optional <c>parent</c>.</param>
        /// <returns>A confirmation line naming the scene-qualified path, or a validation error.</returns>
        internal static string CreateEmptyCommand(ConduitArgs args)
        {
            Scene scene;
            var sceneError = TryResolveRequiredScene(args.GetTrimmedString("scene"), out scene);
            if (sceneError != null)
            {
                return sceneError;
            }

            var name = args.GetString("name");
            if (string.IsNullOrWhiteSpace(name))
            {
                return "Missing object name. Usage: create-empty <scene> <name> [parent]";
            }

            Transform parent = null;
            var parentSpec = args.GetNonEmptyString("parent");
            if (!IsRootTarget(parentSpec))
            {
                GameObject parentObject;
                var error = TryFindGameObject(parentSpec, out parentObject);
                if (error != null)
                {
                    return error;
                }

                var scopeError = CheckParentInScene(parentObject, scene);
                if (scopeError != null)
                {
                    return scopeError;
                }

                parent = parentObject.transform;
            }

            var gameObject = new GameObject(name);
            if (parent == null)
            {
                PlaceRootInScene(gameObject, scene);
            }

            RegisterCreatedUndo(gameObject, "Conduit Create Empty");
            if (parent != null)
            {
                SetTransformParentUndo(gameObject.transform, parent, "Conduit Parent Empty");
            }

            Selection.activeGameObject = gameObject;
            MarkGameObjectSceneDirty(gameObject);
            return "Created GameObject: " + GetGameObjectScenePath(gameObject) + " [" + gameObject.GetInstanceID() + "]";
        }

        /// <summary>
        /// Renames a resolved GameObject through Unity Undo, preserving pipes, quotes, and backslashes in
        /// <c>newName</c> verbatim.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c> and <c>newName</c>.</param>
        /// <returns>The rename as old -> new with its instance id, a no-op note, or a lookup/validation error.</returns>
        internal static string RenameObjectCommand(ConduitArgs args)
        {
            var targetSpec = args.GetString("target");
            if (string.IsNullOrWhiteSpace(targetSpec))
            {
                return "Usage: rename-object <target> <newName>";
            }

            var newName = args.GetString("newName");
            if (string.IsNullOrWhiteSpace(newName))
            {
                return "New name is empty. Nothing was renamed.";
            }

            GameObject resolved;
            var error = TryFindGameObject(targetSpec, out resolved);
            if (error != null)
            {
                return error;
            }

            var oldPath = GetGameObjectPath(resolved);
            if (string.Equals(resolved.name, newName, StringComparison.Ordinal))
            {
                return "No change to " + oldPath + " [" + resolved.GetInstanceID() +
                    "]: name is already \"" + resolved.name + "\".";
            }

            RecordUndo(resolved, "Conduit Rename GameObject");
            resolved.name = newName;
            MarkGameObjectSceneDirty(resolved);
            return "Renamed: " + oldPath + " -> " + GetGameObjectPath(resolved) +
                " [" + resolved.GetInstanceID() + "]";
        }

        /// <summary>
        /// Moves a GameObject under another transform or back to the scene root.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c> and <c>parent</c>.</param>
        /// <returns>A confirmation line, a no-op note, or a validation error.</returns>
        internal static string ReparentObjectCommand(ConduitArgs args)
        {
            var targetSpec = args.GetString("target");
            if (string.IsNullOrWhiteSpace(targetSpec) || !args.Has("parent"))
            {
                return "Usage: reparent-object <target> <parent>";
            }

            GameObject child;
            var error = TryFindGameObject(targetSpec, out child);
            if (error != null)
            {
                return error;
            }

            var parentSpec = args.GetString("parent");
            Transform parent = null;
            if (!IsRootTarget(parentSpec))
            {
                GameObject parentObject;
                error = TryFindGameObject(parentSpec, out parentObject);
                if (error != null)
                {
                    return error;
                }

                if (parentObject == child || parentObject.transform.IsChildOf(child.transform))
                {
                    return "Cannot parent an object under itself or one of its children.";
                }

                parent = parentObject.transform;
            }

            var oldPath = GetGameObjectPath(child);
            if (child.transform.parent == parent)
            {
                return "No change to " + oldPath + ": parent is already " +
                    (parent == null ? "scene root" : GetGameObjectPath(parent.gameObject)) + ".";
            }

            SetTransformParentUndo(child.transform, parent, "Conduit Reparent GameObject");
            MarkGameObjectSceneDirty(child);
            return "Reparented: " + oldPath + " -> " + GetGameObjectPath(child);
        }

        /// <summary>
        /// Sets a GameObject transform's sibling index within its current parent.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c> and non-negative <c>index</c>.</param>
        /// <returns>A confirmation line, a no-op note, or a validation error.</returns>
        internal static string SetSiblingIndexCommand(ConduitArgs args)
        {
            var targetSpec = args.GetString("target");
            if (string.IsNullOrWhiteSpace(targetSpec) || !args.HasNonEmpty("index"))
            {
                return "Usage: set-sibling-index <target> <index>";
            }

            GameObject gameObject;
            var error = TryFindGameObject(targetSpec, out gameObject);
            if (error != null)
            {
                return error;
            }

            int index;
            try
            {
                if (!args.TryGetInt("index", out index) || index < 0)
                {
                    return "Sibling index must be a non-negative integer.";
                }
            }
            catch (InvalidOperationException)
            {
                return "Sibling index must be a non-negative integer.";
            }

            var before = gameObject.transform.GetSiblingIndex();
            RecordUndo(gameObject.transform, "Conduit Set Sibling Index");
            gameObject.transform.SetSiblingIndex(index);
            var after = gameObject.transform.GetSiblingIndex();
            var path = GetGameObjectPath(gameObject);
            if (after == before)
            {
                return "Sibling index of " + path + " is already " + after +
                    (after == index ? "." : "; asked for " + index + ", past the last sibling.") + " Nothing changed.";
            }

            MarkGameObjectSceneDirty(gameObject);
            return "Set sibling index: " + path + " " + before + " -> " + after +
                (after == index ? "." : " (asked for " + index + ", past the last sibling, so it went last).");
        }

        /// <summary>
        /// Sets a resolved GameObject's local position vector (<c>x</c>, <c>y</c>, <c>z</c>).
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c>, <c>x</c>, <c>y</c>, and <c>z</c>.</param>
        /// <returns>Before/after local and world coordinates, a no-op note, or a lookup error.</returns>
        internal static string SetPositionCommand(ConduitArgs args)
        {
            return SetTransformVector(args, TransformVectorKind.Position);
        }

        /// <summary>
        /// Sets a resolved GameObject's local Euler rotation vector (<c>x</c>, <c>y</c>, <c>z</c>).
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c>, <c>x</c>, <c>y</c>, and <c>z</c>.</param>
        /// <returns>Before/after local Euler angles, a no-op note, or a lookup error.</returns>
        internal static string SetRotationCommand(ConduitArgs args)
        {
            return SetTransformVector(args, TransformVectorKind.Rotation);
        }

        /// <summary>
        /// Sets a resolved GameObject's local scale vector (<c>x</c>, <c>y</c>, <c>z</c>). Refused in play mode.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c>, <c>x</c>, <c>y</c>, and <c>z</c>.</param>
        /// <returns>Before/after local scale, a no-op note, or a refusal.</returns>
        internal static string SetScaleCommand(ConduitArgs args)
        {
            return SetTransformVector(args, TransformVectorKind.Scale);
        }

        #endregion

        #region Scene Object Helpers

        /// <summary>Formats one scene's root hierarchy as an indented text tree.</summary>
        /// <param name="scene">The loaded scene to print.</param>
        /// <param name="maxDepth">Maximum child depth to include before truncating with an ellipsis.</param>
        /// <returns>Text report containing scene metadata and visible hierarchy rows.</returns>
        private static string FormatSceneTree(Scene scene, int maxDepth)
        {
            var roots = scene.GetRootGameObjects();
            var builder = new StringBuilder();
            builder.AppendLine("Scene: " + scene.name);
            builder.AppendLine("Path: " + scene.path);
            builder.AppendLine("Roots: " + roots.Length);
            builder.AppendLine("MaxDepth: " + maxDepth);
            builder.AppendLine();

            foreach (var root in roots)
            {
                AppendGameObjectTree(builder, root, 0, maxDepth);
            }

            return builder.ToString().TrimEnd();
        }

        /// <summary>Appends one GameObject and its children to a scene-tree report.</summary>
        /// <param name="builder">Report builder receiving the formatted hierarchy rows.</param>
        /// <param name="gameObject">GameObject to append.</param>
        /// <param name="depth">Current hierarchy depth.</param>
        /// <param name="maxDepth">Maximum child depth to include.</param>
        private static void AppendGameObjectTree(StringBuilder builder, GameObject gameObject, int depth, int maxDepth)
        {
            if (depth > maxDepth)
            {
                return;
            }

            builder.Append(new string(' ', depth * 2));
            builder.Append("- [").Append(gameObject.GetInstanceID()).Append("] ");
            builder.Append(GetGameObjectPath(gameObject));
            builder.Append(" active=").Append(gameObject.activeSelf);
            builder.Append(" pos=").Append(FormatVector3(gameObject.transform.localPosition));
            builder.Append(" rot=").Append(FormatVector3(gameObject.transform.localEulerAngles));
            builder.Append(" scale=").Append(FormatVector3(gameObject.transform.localScale));
            builder.Append(" comps=");
            var components = gameObject.GetComponents<Component>();
            for (var i = 0; i < components.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(",");
                }

                builder.Append(components[i] == null ? "<missing>" : components[i].GetType().Name);
            }

            builder.AppendLine();

            if (depth == maxDepth && gameObject.transform.childCount > 0)
            {
                builder.Append(new string(' ', (depth + 1) * 2));
                builder.AppendLine("...");
                return;
            }

            for (var i = 0; i < gameObject.transform.childCount; i++)
            {
                AppendGameObjectTree(builder, gameObject.transform.GetChild(i).gameObject, depth + 1, maxDepth);
            }
        }

        /// <summary>Builds a text report for one resolved GameObject target, including the scene it lives in.</summary>
        /// <param name="target">Path, name, scene-qualified path or name, or instance id to resolve.</param>
        /// <returns>Formatted GameObject details or a lookup error.</returns>
        private static string FindObjectReport(string target)
        {
            GameObject gameObject;
            var error = TryFindGameObject(target, out gameObject);
            if (error != null)
            {
                return error;
            }

            var builder = new StringBuilder();
            builder.AppendLine("id: " + gameObject.GetInstanceID());
            builder.AppendLine("name: " + gameObject.name);
            builder.AppendLine("path: " + GetGameObjectPath(gameObject));
            builder.AppendLine("scene: " + gameObject.scene.name);
            builder.AppendLine("activeSelf: " + gameObject.activeSelf);
            builder.AppendLine("activeInHierarchy: " + gameObject.activeInHierarchy);
            builder.AppendLine("localPosition: " + FormatVector3(gameObject.transform.localPosition));
            builder.AppendLine("localEulerAngles: " + FormatVector3(gameObject.transform.localEulerAngles));
            builder.AppendLine("localScale: " + FormatVector3(gameObject.transform.localScale));
            return builder.ToString().TrimEnd();
        }

        /// <summary>
        /// Sets a local transform position, rotation, or scale vector on a resolved GameObject and reports the local
        /// value as it was and as it reads back. Position and rotation also work in play mode, where they move the
        /// live object and are discarded when play ends, so the scene is only marked dirty in edit mode; scale is
        /// refused in play mode before anything is written.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c>, <c>x</c>, <c>y</c>, and <c>z</c>.</param>
        /// <param name="kind">Transform vector to update.</param>
        /// <returns>A confirmation line, a no-op note, or a validation error.</returns>
        private static string SetTransformVector(ConduitArgs args, TransformVectorKind kind)
        {
            var targetSpec = args.GetString("target");
            if (string.IsNullOrWhiteSpace(targetSpec))
            {
                return "Usage: set-" + kind.ToString().ToLowerInvariant() + " <target> <x> <y> <z>";
            }

            GameObject gameObject;
            var error = TryFindGameObject(targetSpec, out gameObject);
            if (error != null)
            {
                return error;
            }

            var value = new Vector3(
                args.GetRequiredFloat("x"),
                args.GetRequiredFloat("y"),
                args.GetRequiredFloat("z"));

            var isPlaying = EditorApplication.isPlaying;
            if (isPlaying && kind == TransformVectorKind.Scale)
            {
                return "set-scale is refused in play mode; only set-position and set-rotation move a live object. Nothing was changed.";
            }

            var transform = gameObject.transform;
            var before = ReadLocalTransformVector(transform, kind);
            RecordUndo(transform, "Conduit Set " + kind);
            if (kind == TransformVectorKind.Position)
            {
                transform.localPosition = value;
            }
            else if (kind == TransformVectorKind.Rotation)
            {
                transform.localEulerAngles = value;
            }
            else
            {
                transform.localScale = value;
            }

            var beforeText = FormatExactVector3(before);
            var afterText = FormatExactVector3(ReadLocalTransformVector(transform, kind));
            var path = GetGameObjectPath(gameObject);
            var playNote = isPlaying ? " (play mode: discarded when play ends)" : string.Empty;
            if (beforeText == afterText)
            {
                return "No change to " + kind + " of " + path + ": local already " + afterText + "." + playNote;
            }

            if (!isPlaying)
            {
                EditorSceneManager.MarkSceneDirty(gameObject.scene);
            }

            return "Updated " + kind + ": " + path + " local " + beforeText + " -> " + afterText +
                (kind == TransformVectorKind.Position ? ", world now " + FormatExactVector3(transform.position) : string.Empty) +
                playNote;
        }

        /// <summary>Reads the local transform vector one of the transform verbs writes.</summary>
        /// <param name="transform">Transform to read.</param>
        /// <param name="kind">Which vector.</param>
        /// <returns>localPosition, localEulerAngles or localScale.</returns>
        private static Vector3 ReadLocalTransformVector(Transform transform, TransformVectorKind kind)
        {
            if (kind == TransformVectorKind.Position) return transform.localPosition;
            if (kind == TransformVectorKind.Rotation) return transform.localEulerAngles;
            return transform.localScale;
        }

        /// <summary>Formats Unity project, active scene, build target, and editor status information.</summary>
        /// <returns>Text report for the current project and editor state.</returns>
        private static string FormatProjectInfo()
        {
            var activeScene = SceneManager.GetActiveScene();
            var builder = new StringBuilder();
            builder.AppendLine("unityVersion: " + Application.unityVersion);
            builder.AppendLine("projectKind: " + ProjectKindLabel());
            builder.AppendLine("isVrchatProject: " + IsVrchatProject);
            builder.AppendLine("isWorldsProject: " + IsWorldsProject);
            builder.AppendLine("isAvatarsProject: " + IsAvatarsProject);
            builder.AppendLine("projectPath: " + Directory.GetCurrentDirectory());
            builder.AppendLine("dataPath: " + Application.dataPath);
            builder.AppendLine("activeSceneName: " + activeScene.name);
            builder.AppendLine("activeScenePath: " + activeScene.path);
            builder.AppendLine("activeSceneDirty: " + activeScene.isDirty);
            builder.AppendLine("buildTarget: " + EditorUserBuildSettings.activeBuildTarget);
            builder.AppendLine("buildTargetGroup: " + EditorUserBuildSettings.selectedBuildTargetGroup);
            builder.AppendLine("applicationPlatform: " + Application.platform);
            builder.AppendLine(FormatEditorStatus());
            return builder.ToString().TrimEnd();
        }

        /// <summary>Saves dirty assets through AssetDatabase and returns the editor state.</summary>
        /// <returns>A confirmation line and editor status.</returns>
        private static string SaveAssets()
        {
            AssetDatabase.SaveAssets();
            return "Saved assets." + Environment.NewLine + FormatEditorStatus();
        }

        #endregion
    }
}
