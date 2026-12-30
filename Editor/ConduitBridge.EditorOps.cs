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
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;


namespace ItsRenji.Conduit
{
    /// <summary>
    /// Editor operations: menu execution, selection, and scene and game view capture.
    /// </summary>
    internal static partial class ConduitBridge
    {
        /// <summary>Executes a Unity Editor menu item by path.</summary>
        /// <param name="args">Validated command arguments carrying menuPath.</param>
        /// <returns>A confirmation line or validation error.</returns>
        internal static string MenuCommand(ConduitArgs args)
        {
            string menuPath = args.GetTrimmedString("menuPath").Trim('"');
            if (string.IsNullOrWhiteSpace(menuPath))
            {
                return "Missing menu path. Usage: menu <menuPath>";
            }

            var executed = EditorApplication.ExecuteMenuItem(menuPath);
            var status = "ExecuteMenuItem('" + menuPath + "') returned: " + executed;

            // A menu item is free to start a compile, and the reload that follows destroys the channel this
            // answer would have travelled on - which is how a menu call that succeeded came back as
            // outcome_unknown. Deferring hands the caller the post-compile report instead, exactly as every
            // other compile-triggering verb answers.
            //
            // Unlike reimport this cannot defer before the call: there is no way to know in advance whether a
            // given item compiles anything, and deferring every menu call would leave the ordinary ones
            // waiting on a reload that is never coming. Checking afterwards is safe because a compile has to
            // finish before its reload begins, so there is time to persist the deferral.
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                if (TryDeferWithReloadNote(status))
                {
                    return string.Empty;
                }
            }

            return status + Environment.NewLine + FormatEditorStatus();
        }

        /// <summary>Selects and pings an asset in the Unity editor.</summary>
        /// <param name="args">Validated command arguments carrying assetPath.</param>
        /// <returns>A confirmation line or validation error.</returns>
        internal static string SelectCommand(ConduitArgs args)
        {
            string assetPath = NormalizeAssetPath(args.GetString("assetPath"));
            if (string.IsNullOrEmpty(assetPath))
            {
                return "Missing asset path. Usage: select <assetPath>";
            }

            var asset = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (asset == null)
            {
                return "AssetDatabase could not find asset: " + assetPath;
            }

            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
            return "Selected asset: " + assetPath;
        }

        /// <summary>Captures the active SceneView camera to a PNG file.</summary>
        /// <param name="args">Validated command arguments carrying optional path, width, and height.</param>
        /// <returns>A confirmation line or validation error.</returns>
        internal static string ScreenshotSceneCommand(ConduitArgs args)
        {
            var path = NormalizeProjectRelativePath(args.GetNonEmptyString("path", "Temp/ConduitUnitySceneView.png"));
            if (string.IsNullOrEmpty(path))
            {
                return "Invalid screenshot path.";
            }

            var width = args.GetPositiveInt("width", 1280, 7680);
            var height = args.GetPositiveInt("height", 720, 7680);

            var sceneView = SceneView.lastActiveSceneView;
            if (sceneView == null && SceneView.sceneViews.Count > 0)
            {
                sceneView = SceneView.sceneViews[0] as SceneView;
            }

            if (sceneView == null || sceneView.camera == null)
            {
                return "No SceneView camera is available to capture.";
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");

            var camera = sceneView.camera;
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var renderTexture = new RenderTexture(width, height, 24);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);

            try
            {
                camera.targetTexture = renderTexture;
                camera.Render();
                RenderTexture.active = renderTexture;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                UnityEngine.Object.DestroyImmediate(texture);
                renderTexture.Release();
                UnityEngine.Object.DestroyImmediate(renderTexture);
            }

            return "SceneView screenshot written: " + path;
        }

        /// <summary>Captures the MainCamera, or else the first enabled camera, of one scene to a PNG file.</summary>
        /// <param name="args">Validated command arguments carrying scene and optional path, width, and height.</param>
        /// <returns>A confirmation line naming the camera used, or a validation error.</returns>
        internal static string ScreenshotGameCommand(ConduitArgs args)
        {
            UnityEngine.SceneManagement.Scene scene;
            var sceneError = TryResolveRequiredScene(args.GetString("scene"), out scene);
            if (sceneError != null)
            {
                return sceneError;
            }

            var path = NormalizeProjectRelativePath(args.GetNonEmptyString("path", "Temp/ConduitUnityGameView.png"));
            if (string.IsNullOrEmpty(path))
            {
                return "Invalid screenshot path.";
            }

            var width = args.GetPositiveInt("width", 1280, 7680);
            var height = args.GetPositiveInt("height", 720, 7680);

            Camera camera = null;
            Camera firstEnabled = null;
            foreach (var candidate in Resources.FindObjectsOfTypeAll<Camera>())
            {
                if (candidate == null || !candidate.enabled || candidate.gameObject.scene != scene) continue;

                if (candidate.CompareTag("MainCamera"))
                {
                    camera = candidate;
                    break;
                }

                if (firstEnabled == null) firstEnabled = candidate;
            }

            if (camera == null) camera = firstEnabled;
            if (camera == null)
            {
                return "No enabled camera in scene " + scene.name + " to capture.";
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");

            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var renderTexture = new RenderTexture(width, height, 24);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);

            try
            {
                camera.targetTexture = renderTexture;
                camera.Render();
                RenderTexture.active = renderTexture;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                UnityEngine.Object.DestroyImmediate(texture);
                renderTexture.Release();
                UnityEngine.Object.DestroyImmediate(renderTexture);
            }

            return "Game screenshot written: " + path + Environment.NewLine +
                "camera: " + GetGameObjectScenePath(camera.gameObject);
        }

        /// <summary>Focuses and repaints the Unity Game View window.</summary>
        /// <param name="args">Validated command arguments (unused).</param>
        /// <returns>A confirmation line or a missing-GameView error.</returns>
        internal static string GameViewFocusCommand(ConduitArgs args)
        {
            var gameView = GetGameView();
            if (gameView == null)
            {
                return "UnityEditor.GameView type is not available.";
            }

            gameView.Focus();
            gameView.Repaint();
            return "Game View focused.";
        }

        /// <summary>Sends a mouse move, down, and up event to the Game View at a pixel position.</summary>
        /// <param name="args">Validated command arguments carrying x and y Game View coordinates.</param>
        /// <returns>A confirmation line or validation error.</returns>
        internal static string GameViewClickCommand(ConduitArgs args)
        {
            float x;
            float y;
            if (!args.TryGetFloat("x", out x) || !args.TryGetFloat("y", out y))
            {
                return "Usage: game-view-click <x> <y>";
            }

            var gameView = GetGameView();
            if (gameView == null)
            {
                return "UnityEditor.GameView type is not available.";
            }

            gameView.Focus();
            var position = new Vector2(x, y);
            gameView.SendEvent(new Event { type = EventType.MouseMove, mousePosition = position });
            gameView.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = position, clickCount = 1 });
            gameView.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = position, clickCount = 1 });
            gameView.Repaint();
            return "Sent Game View click at " + x.ToString("0.###", CultureInfo.InvariantCulture) + ", " +
                y.ToString("0.###", CultureInfo.InvariantCulture) + ".";
        }

        /// <summary>Finds or opens Unity's internal Game View editor window.</summary>
        /// <returns>The Game View window, or null when the internal type is unavailable.</returns>
        private static EditorWindow GetGameView()
        {
            var gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (gameViewType == null)
            {
                return null;
            }

            return EditorWindow.GetWindow(gameViewType);
        }

        /// <summary>Highest pixel dimension a screenshot renders, kept well inside the texture limit.</summary>
        private const int MAX_SCREENSHOT_DIMENSION = 8192;
    }
}
