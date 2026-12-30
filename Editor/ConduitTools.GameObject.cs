/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// GameObject and generic Unity object commands that mirror Unity-MCP's 2022 editor API surface.
    /// </summary>
    internal static partial class ConduitBridge
    {
        #region Constants

        /// <summary>
        /// Most copies one call will make. The cap exists so a mistyped amount cannot fill a scene with
        /// thousands of objects faster than anyone can notice and undo it.
        /// </summary>
        private const int DUPLICATE_MULTI_LIMIT = 512;

        #endregion

        #region GameObject Commands

        /// <summary>
        /// Creates an empty or primitive GameObject in the scene named by the required <c>scene</c> argument,
        /// with an optional <c>parent</c> that must live in that same scene. Named fields allow <c>primitive</c>
        /// to be omitted while <c>parent</c> is supplied, and preserve pipes, quotes, and backslashes in
        /// <c>name</c> verbatim.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>scene</c>, <c>name</c>, optional <c>primitive</c>, and optional <c>parent</c>.</param>
        /// <returns>A JSON GameObject reference for the new object, or a validation error that created nothing.</returns>
        internal static string GameObjectCreateCommand(ConduitArgs args)
        {
            UnityEngine.SceneManagement.Scene scene;
            var sceneError = TryResolveRequiredScene(args.GetTrimmedString("scene"), out scene);
            if (sceneError != null)
            {
                return sceneError;
            }

            var name = args.GetString("name");
            if (string.IsNullOrWhiteSpace(name))
            {
                return "Usage: gameobject-create <scene> <name> [primitive] [parent]";
            }

            var hasPrimitive = false;
            var primitiveType = PrimitiveType.Cube;
            var primitiveSpec = args.GetNonEmptyString("primitive").Trim();
            if (primitiveSpec.Length > 0 &&
                !primitiveSpec.Equals("none", StringComparison.OrdinalIgnoreCase) &&
                !primitiveSpec.Equals("empty", StringComparison.OrdinalIgnoreCase))
            {
                int numericPrimitive;
                if (int.TryParse(primitiveSpec, NumberStyles.Integer, CultureInfo.InvariantCulture, out numericPrimitive) ||
                    !Enum.TryParse(primitiveSpec, true, out primitiveType) ||
                    !Enum.IsDefined(typeof(PrimitiveType), primitiveType))
                {
                    return "Unknown primitive type '" + primitiveSpec + "'. Valid primitives: " +
                        string.Join(", ", Enum.GetNames(typeof(PrimitiveType))) +
                        ". Omit primitive to create an empty GameObject.";
                }

                hasPrimitive = true;
            }

            GameObject parent = null;
            var parentSpec = args.GetNonEmptyString("parent");
            if (!IsRootTarget(parentSpec))
            {
                var parentError = TryFindGameObject(parentSpec, out parent);
                if (parentError == null)
                {
                    parentError = CheckParentInScene(parent, scene);
                }

                if (parentError != null)
                {
                    return parentError;
                }
            }

            GameObject gameObject;
            if (hasPrimitive)
            {
                gameObject = GameObject.CreatePrimitive(primitiveType);
                gameObject.name = name;
            }
            else
            {
                gameObject = new GameObject(name);
            }

            if (parent != null)
            {
                // Parent without preserving the world pose, so no compensating local scale, rotation or
                // position is ever written - a child of a 0.001 world-space canvas would otherwise come back
                // at local scale 1000 and have to be repaired by hand.
                gameObject.transform.SetParent(parent.transform, false);

                // Inherit the parent's layer. A new object defaults to layer 0, and a UI object left on 0
                // under a canvas on the UI layer renders and raycasts wrongly for reasons that look nothing
                // like a layer problem when you hit them.
                gameObject.layer = parent.layer;
            }
            else
            {
                PlaceRootInScene(gameObject, scene);
            }

            RegisterCreatedUndo(gameObject, "Create GameObject");
            MarkGameObjectSceneDirty(gameObject);
            return JsonGameObject(gameObject);
        }

        /// <summary>
        /// Destroys a resolved GameObject through Undo so the editor can recover it.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c>.</param>
        /// <returns>A confirmation naming the destroyed object, or a lookup error that changed nothing.</returns>
        internal static string GameObjectDestroyCommand(ConduitArgs args)
        {
            var targetSpec = args.GetString("target");
            if (string.IsNullOrWhiteSpace(targetSpec))
            {
                return "Usage: gameobject-destroy <target>";
            }

            GameObject target;
            var error = TryFindGameObject(targetSpec, out target);
            if (error != null)
            {
                return error;
            }

            // Path and id are read before the destroy, because a destroyed object cannot report either.
            var evidence = GetGameObjectPath(target) + " (#" + target.GetInstanceID() + ")";
            DestroyWithUndo(target, "Destroy GameObject");
            return "Destroyed 1 GameObject(s): " + evidence + ".";
        }

        /// <summary>
        /// Duplicates a GameObject using Unity's editor duplicate command path.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c>.</param>
        /// <returns>A JSON array of the duplicated selection, or a lookup error.</returns>
        internal static string GameObjectDuplicateCommand(ConduitArgs args)
        {
            GameObject gameObject;
            var error = TryFindGameObject(args.GetString("target"), out gameObject);
            if (error != null)
            {
                return error;
            }

            Selection.instanceIDs = new[] { gameObject.GetInstanceID() };
            Unsupported.DuplicateGameObjectsUsingPasteboard();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            var builder = new StringBuilder();
            builder.Append('[');
            for (var i = 0; i < Selection.gameObjects.Length; i++)
            {
                if (i > 0)
                {
                    builder.Append(',');
                }

                builder.Append(JsonGameObject(Selection.gameObjects[i]));
                MarkGameObjectSceneDirty(Selection.gameObjects[i]);
            }

            builder.Append(']');
            return builder.ToString();
        }

        /// <summary>
        /// Duplicates a GameObject N times through the same editor path as a manual Ctrl+D, so prefab links,
        /// components, overrides and references survive exactly as they do for the single duplicate.
        /// </summary>
        /// <remarks>
        /// Every copy is taken from the original rather than from the previous copy, so nothing compounds
        /// down the run and all N are identical siblings. The response carries every new object with its
        /// instance id so follow-up array wiring needs no second lookup pass.
        /// </remarks>
        /// <param name="args">Typed arguments carrying <c>target</c> and <c>amount</c>.</param>
        /// <returns>A JSON array of the created GameObjects, or an error.</returns>
        internal static string GameObjectDuplicateMultiCommand(ConduitArgs args)
        {
            var targetSpec = args.GetString("target");
            if (string.IsNullOrWhiteSpace(targetSpec) || !args.HasNonEmpty("amount"))
            {
                return "Usage: gameobject-duplicate-multi <target> <amount>";
            }

            int amount;
            try
            {
                if (!args.TryGetInt("amount", out amount))
                {
                    return "Amount must be a whole number. Nothing was created.";
                }
            }
            catch (InvalidOperationException)
            {
                return "Amount must be a whole number, got '" + args.GetString("amount").Trim() + "'. Nothing was created.";
            }

            if (amount < 1 || amount > DUPLICATE_MULTI_LIMIT)
            {
                return "Amount must be between 1 and " + DUPLICATE_MULTI_LIMIT + ", got " + amount +
                    ". Nothing was created.";
            }

            GameObject gameObject;
            var error = TryFindGameObject(targetSpec, out gameObject);
            if (error != null)
            {
                return error;
            }

            var originalId = gameObject.GetInstanceID();
            var created = new List<GameObject>();
            for (var i = 0; i < amount; i++)
            {
                Selection.instanceIDs = new[] { originalId };
                Unsupported.DuplicateGameObjectsUsingPasteboard();
                foreach (var duplicate in Selection.gameObjects)
                {
                    created.Add(duplicate);
                    MarkGameObjectSceneDirty(duplicate);
                }
            }

            // Leave the whole new set selected rather than just the last copy: making N of something is
            // nearly always followed by acting on all N at once.
            var createdIds = new int[created.Count];
            for (var i = 0; i < created.Count; i++)
            {
                createdIds[i] = created[i].GetInstanceID();
            }

            Selection.instanceIDs = createdIds;
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();

            var report = new StringBuilder();
            report.Append('[');
            for (var i = 0; i < created.Count; i++)
            {
                if (i > 0)
                {
                    report.Append(',');
                }

                report.Append(JsonGameObject(created[i]));
            }

            report.Append(']');
            return report.ToString();
        }

        /// <summary>
        /// Finds a GameObject using Conduit's Unity 2022 instance ID, path, or name resolver.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c>.</param>
        /// <returns>A compact JSON GameObject reference, or a lookup error.</returns>
        internal static string GameObjectFindCommand(ConduitArgs args)
        {
            GameObject gameObject;
            var error = TryFindGameObject(args.GetString("target"), out gameObject);
            return error ?? JsonGameObject(gameObject);
        }

        /// <summary>
        /// Finds every GameObject in the scene named by the required <c>scene</c> argument (or in the open
        /// prefab stage when one is open, which takes precedence and is noted in the reply), including inactive
        /// ones, that has a component of the given type.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>scene</c> and <c>componentType</c>.</param>
        /// <returns>A JSON array of matching GameObject references, or a message when there are none.</returns>
        internal static string FindByComponentCommand(ConduitArgs args)
        {
            UnityEngine.SceneManagement.Scene scene;
            var sceneError = TryResolveRequiredScene(args.GetTrimmedString("scene"), out scene);
            if (sceneError != null)
            {
                return sceneError;
            }

            var typeName = args.GetTrimmedString("componentType");
            if (string.IsNullOrEmpty(typeName))
            {
                return "Usage: find-by-component <scene> <componentType>";
            }

            var type = FindTypeLoose(typeName);
            if (type == null || !typeof(Component).IsAssignableFrom(type))
            {
                return "Component type not found (or not a Component): " + typeName;
            }

            var builder = new StringBuilder();
            builder.Append('[');
            var count = 0;
            var truncated = false;
            foreach (var gameObject in EnumerateContextGameObjects(scene))
            {
                if (gameObject.GetComponent(type) == null)
                {
                    continue;
                }

                if (count >= DefaultJsonResultLimit)
                {
                    truncated = true;
                    break;
                }

                if (count > 0)
                {
                    builder.Append(',');
                }

                builder.Append(JsonGameObject(gameObject));
                count++;
            }

            builder.Append(']');

            if (count == 0)
            {
                return "No GameObject in the " + DescribeContext(scene) + " has a " + type.FullName + " component.";
            }

            var stageNote = CurrentContextLabel() == "prefabStage"
                ? Environment.NewLine + "(searched the open prefab stage, which takes precedence over scene " + scene.name + ")"
                : string.Empty;
            return truncated
                ? builder.ToString() + Environment.NewLine + "(truncated at " + DefaultJsonResultLimit + " matches; narrow the type or use scene-tree)" + stageNote
                : builder.ToString() + stageNote;
        }

        /// <summary>
        /// Modifies one simple GameObject property through an explicit property/value pair and reports it as it
        /// was and as it reads back afterwards. Position and rotation also work in play mode, where they move the
        /// live object and are discarded when play ends; every other property is refused in play mode before
        /// anything is written. Every value is checked before the write, so a bad one changes nothing.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c>, <c>property</c>, and <c>value</c>.</param>
        /// <returns>The property before and after, or a validation error.</returns>
        internal static string GameObjectModifyCommand(ConduitArgs args)
        {
            var targetSpec = args.GetString("target");
            var property = args.GetTrimmedString("property").ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(targetSpec) || property.Length == 0 || !args.Has("value"))
            {
                return "Usage: gameobject-modify <target> <name|tag|layer|active|position|rotation|scale> <value>";
            }

            GameObject gameObject;
            var error = TryFindGameObject(targetSpec, out gameObject);
            if (error != null)
            {
                return error;
            }

            var rawValue = args.GetString("value");
            var trimmedValue = rawValue.Trim();
            var isPlaying = EditorApplication.isPlaying;
            if (isPlaying && property != "position" && property != "rotation")
            {
                return "gameobject-modify " + property + " is refused in play mode; only position and rotation move a live object. Nothing was changed.";
            }

            var layer = 0;
            var active = false;
            var vector = Vector3.zero;
            if (property == "layer")
            {
                if (!int.TryParse(trimmedValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out layer))
                {
                    layer = LayerMask.NameToLayer(trimmedValue);
                }

                if (layer < 0 || layer > 31)
                {
                    return "Invalid layer: " + trimmedValue + ". Nothing was changed.";
                }
            }
            else if (property == "active")
            {
                if (!TryParseBoolLoose(trimmedValue, out active))
                {
                    return "Invalid active value: " + trimmedValue + ". Nothing was changed.";
                }
            }
            else if (property == "position" || property == "rotation" || property == "scale")
            {
                if (!TryParseVector3(trimmedValue, out vector))
                {
                    return "Expected three numeric values for " + property + ". Nothing was changed.";
                }
            }
            else if (property == "tag")
            {
                // Setting an undefined tag throws, so it is refused before the undo record and the write.
                if (Array.IndexOf(UnityEditorInternal.InternalEditorUtility.tags, trimmedValue) < 0)
                {
                    return "Tag '" + trimmedValue + "' is not defined in this project; editor-tag-add defines one. Nothing was changed.";
                }
            }
            else if (property == "name")
            {
                if (string.IsNullOrWhiteSpace(rawValue))
                {
                    return "New name cannot be empty. Nothing was changed.";
                }
            }
            else
            {
                return "Unsupported GameObject property: " + property;
            }

            var pathBefore = GetGameObjectPath(gameObject);
            var before = DescribeGameObjectProperty(gameObject, property);
            RecordCompleteUndo(gameObject, "Modify GameObject");
            if (property == "name") gameObject.name = rawValue;
            else if (property == "tag") gameObject.tag = trimmedValue;
            else if (property == "layer") gameObject.layer = layer;
            else if (property == "active") gameObject.SetActive(active);
            else if (property == "position") gameObject.transform.position = vector;
            else if (property == "rotation") gameObject.transform.rotation = Quaternion.Euler(vector);
            else gameObject.transform.localScale = vector;

            var after = DescribeGameObjectProperty(gameObject, property);
            var playNote = isPlaying ? " Play mode: discarded when play ends." : string.Empty;
            if (before == after)
            {
                return "No change to " + pathBefore + ": " + property + " already " + after + "." + playNote;
            }

            if (!isPlaying)
            {
                EditorUtility.SetDirty(gameObject);
                MarkGameObjectSceneDirty(gameObject);
            }

            return "Modified GameObject " + pathBefore +
                (property == "name" ? " (now " + GetGameObjectPath(gameObject) + ")" : string.Empty) +
                ": " + property + " " + before + " -> " + after + "." + playNote;
        }

        /// <summary>
        /// Reparents a GameObject under another scene object or the scene root.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c> and <c>parent</c>.</param>
        /// <returns>A confirmation line, a no-op note, or a validation error.</returns>
        internal static string GameObjectSetParentCommand(ConduitArgs args)
        {
            return ReparentObjectCommand(args);
        }

        /// <summary>
        /// Returns one GameObject and its descendants, as a recursive JSON tree by default or as an indented
        /// name-only tree when the caller passes <c>names</c>.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c>, optional <c>maxDepth</c> (default 16), and optional <c>names</c>.</param>
        /// <returns>A JSON tree, a name tree, or a lookup/validation error.</returns>
        internal static string GameObjectTreeCommand(ConduitArgs args)
        {
            var targetSpec = args.GetString("target");
            if (string.IsNullOrWhiteSpace(targetSpec))
            {
                return "Usage: gameobject-tree <target> [maxDepth] [names]";
            }

            GameObject gameObject;
            var error = TryFindGameObject(targetSpec, out gameObject);
            if (error != null)
            {
                return error;
            }

            bool namesOnly;
            string namesError;
            if (!TryResolveNamesTreeMode(args, out namesOnly, out namesError))
            {
                return namesError;
            }

            var maxDepth = args.GetPositiveInt("maxDepth", 16);
            var builder = new StringBuilder();
            if (namesOnly)
            {
                AppendGameObjectNameTree(builder, gameObject, 0, maxDepth);
                return builder.ToString().TrimEnd();
            }

            AppendGameObjectTreeJson(builder, gameObject, 0, maxDepth);
            return builder.ToString();
        }

        #endregion

        #region Generic Object Commands

        /// <summary>
        /// Reads a generic Unity object reference and corrected editor JSON where supported.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c> (scene object or asset path/GUID/instance ID).</param>
        /// <returns>A compact JSON object payload, or a lookup error.</returns>
        internal static string ObjectGetDataCommand(ConduitArgs args)
        {
            UnityEngine.Object unityObject;
            var error = TryFindAnyUnityObject(args.GetString("target"), out unityObject);
            if (error != null)
            {
                return error;
            }

            var editorJson = EditorJsonUtility.ToJson(unityObject, false);
            return "{\"object\":" + JsonObjectRef(unityObject) +
                ",\"serialized\":" + JsonQuote(CorrectEditorJsonObjectReferences(unityObject, editorJson)) +
                (unityObject is Component ? ",\"unityEvents\":" + JsonUnityEvents(unityObject) : string.Empty) + "}";
        }

        /// <summary>
        /// Writes named fields on any Unity object - a component, a GameObject, or an asset - field by field
        /// through <see cref="ModifySerializedFields"/>, so each field is reported as it was and as Unity reads
        /// it back.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>target</c> and <c>json</c>.</param>
        /// <returns>The per-field evidence report, or an error having applied nothing.</returns>
        internal static string ObjectModifyCommand(ConduitArgs args)
        {
            var targetSpec = args.GetString("target");
            if (string.IsNullOrWhiteSpace(targetSpec) || !args.HasNonEmpty("json"))
            {
                return "Usage: object-modify <target> <json>";
            }

            UnityEngine.Object unityObject;
            var error = TryFindAnyUnityObject(targetSpec, out unityObject);
            if (error != null)
            {
                return error;
            }

            return ModifySerializedFields(unityObject, args.GetString("json"), "Modify Object");
        }

        #endregion

        #region GameObject Helpers

        /// <summary>Reads one gameobject-modify property exactly as it stands, for the before and after evidence.</summary>
        /// <param name="gameObject">Object to read.</param>
        /// <param name="property">Lowercased property name, already validated.</param>
        /// <returns>The value; vectors are given in world and local space where both exist.</returns>
        private static string DescribeGameObjectProperty(GameObject gameObject, string property)
        {
            var transform = gameObject.transform;
            switch (property)
            {
                case "name":
                    return "\"" + gameObject.name + "\"";
                case "tag":
                    return "\"" + gameObject.tag + "\"";
                case "layer":
                    var layerName = LayerMask.LayerToName(gameObject.layer);
                    return gameObject.layer.ToString(CultureInfo.InvariantCulture) +
                        (string.IsNullOrEmpty(layerName) ? " (unnamed)" : " (" + layerName + ")");
                case "active":
                    return (gameObject.activeSelf ? "true" : "false") +
                        " (active in hierarchy " + (gameObject.activeInHierarchy ? "true" : "false") + ")";
                case "position":
                    return "world " + FormatExactVector3(transform.position) + ", local " + FormatExactVector3(transform.localPosition);
                case "rotation":
                    return "world " + FormatExactVector3(transform.eulerAngles) + ", local " + FormatExactVector3(transform.localEulerAngles);
                default:
                    return "local " + FormatExactVector3(transform.localScale);
            }
        }

        #endregion
    }
}
