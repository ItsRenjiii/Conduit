/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Non-blocking branded utility window that notifies the user when a newer
    /// Conduit package version is published on the ItsRenji VPM listing.
    /// </summary>
    internal sealed class ConduitUpdateWindow : EditorWindow
    {
        #region Constants

        private const string LOG_PREFIX = "[Conduit]";
        private const string STYLE_GUID = "ec6c280f91140af4c9415d258367972f";
        private const string STYLE_NAME = "ConduitWindow";
        private const string LOGO_GUID = "4abc445bff2f9fa4198cabbf5b8eaa14";
        private const string LOGO_NAME = "ConduitLogo";
        private const string WINDOW_TITLE = "ItsRenji Conduit";
        private const float WINDOW_WIDTH = 440f;
        private const float WINDOW_HEIGHT = 432f;

        #endregion

        #region Private State

        /// <summary>Cached stylesheet resolved once by GUID with name fallback.</summary>
        private static StyleSheet _styleSheet;

        /// <summary>Cached brand mark resolved once by GUID with name fallback.</summary>
        private static Texture2D _logo;

        /// <summary>Installed package version displayed in the release card.</summary>
        private string _installedVersion = string.Empty;

        /// <summary>Latest published package version displayed in the release card.</summary>
        private string _latestVersion = string.Empty;

        #endregion

        #region Public API

        /// <summary>
        /// Opens or focuses the update notification utility window with the supplied versions.
        /// </summary>
        /// <param name="installedVersion">Currently installed Conduit version.</param>
        /// <param name="latestVersion">Latest published Conduit version.</param>
        internal static void ShowPopup(string installedVersion, string latestVersion)
        {
            ConduitUpdateWindow window = GetWindow<ConduitUpdateWindow>(true, WINDOW_TITLE, true);
            window._installedVersion = installedVersion;
            window._latestVersion = latestVersion;

            Vector2 size = new Vector2(WINDOW_WIDTH, WINDOW_HEIGHT);
            window.minSize = size;
            window.maxSize = size;
            window.RebuildUI();
            window.ShowUtility();
            window.Focus();
        }

        #endregion

        #region Unity Lifecycle

        /// <summary>
        /// Builds the UI Toolkit tree when the window is created or reloaded.
        /// </summary>
        private void CreateGUI()
        {
            RebuildUI();
        }

        #endregion

        #region UI Construction

        /// <summary>
        /// Rebuilds the window contents using Conduit's own stylesheet, starfield, brand mark,
        /// and card-on-night visual language.
        /// </summary>
        private void RebuildUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.AddToClassList("cw-root");
            root.style.flexGrow = 1f;

            StyleSheet sheet = LoadStyleSheet();
            if (sheet != null)
            {
                if (!root.styleSheets.Contains(sheet))
                {
                    root.styleSheets.Add(sheet);
                }
            }
            else
            {
                Debug.LogError($"{LOG_PREFIX} Could not locate ConduitWindow.uss by GUID or name.");
            }

            root.style.backgroundImage = new StyleBackground(ConduitWindowStarfield.Tile);

            // ── Header (brand mark + title + subtitle on the night) ──
            VisualElement header = new VisualElement();
            header.AddToClassList("cw-header");
            root.Add(header);

            Texture2D logo = LoadLogo();
            if (logo != null)
            {
                Image mark = new Image { image = logo, scaleMode = ScaleMode.ScaleToFit };
                mark.AddToClassList("cw-header__logo");
                header.Add(mark);
            }

            Label title = new Label("ItsRenji Conduit");
            title.AddToClassList("cw-header__title");
            header.Add(title);

            Label subtitle = new Label("Update available on ItsRenji VPM");
            subtitle.AddToClassList("cw-header__subtitle");
            header.Add(subtitle);

            // ── Release details card (all controls sit on lit bone cards) ──
            VisualElement card = new VisualElement();
            card.AddToClassList("cw-card");
            root.Add(card);

            VisualElement cardHead = new VisualElement();
            cardHead.AddToClassList("cw-card__head");
            card.Add(cardHead);

            Label heading = new Label("Package release");
            heading.AddToClassList("cw-card__heading");
            cardHead.Add(heading);

            Label chip = new Label($"v{_latestVersion}");
            chip.AddToClassList("cw-chip");
            chip.AddToClassList("cw-chip--warn");
            cardHead.Add(chip);

            List<ConduitUpdateChecker.InstalledVpmApp> installedApps =
                ConduitUpdateChecker.DetectInstalledVpmApps();

            AddRow(card, "Installed", $"v{_installedVersion}");
            AddRow(card, "Latest", $"v{_latestVersion}");
            AddRow(card, "Update via", BuildUpdateViaLabel(installedApps));

            Label note = new Label("Update Conduit in your VPM app to pull the latest bridge fixes, skills, and hooks. Unity reloads automatically.");
            note.AddToClassList("cw-note");
            note.AddToClassList("cw-note--tight");
            card.Add(note);

            VisualElement primaryActions = new VisualElement();
            primaryActions.AddToClassList("cw-actions");
            card.Add(primaryActions);

            for (int i = 0; i < installedApps.Count; i++)
            {
                ConduitUpdateChecker.InstalledVpmApp app = installedApps[i];
                Button appButton = new Button(() => ConduitUpdateChecker.LaunchVpmApp(app))
                {
                    text = $"Open {app.Name}",
                };
                appButton.AddToClassList("cw-button");
                appButton.AddToClassList(i == 0 ? "cw-button--ok" : "cw-button--primary");
                primaryActions.Add(appButton);
            }

            Button releaseNotesButton = new Button(OnReleaseNotesClicked) { text = "Release notes" };
            releaseNotesButton.AddToClassList("cw-button");
            releaseNotesButton.AddToClassList(installedApps.Count == 0 ? "cw-button--ok" : "cw-button--primary");
            primaryActions.Add(releaseNotesButton);

            VisualElement divider = new VisualElement();
            divider.AddToClassList("cw-divider");
            card.Add(divider);

            VisualElement dismissActions = new VisualElement();
            dismissActions.AddToClassList("cw-actions");
            card.Add(dismissActions);

            Button remindLaterButton = new Button(OnRemindLaterClicked) { text = "Remind me later" };
            remindLaterButton.AddToClassList("cw-button");
            dismissActions.Add(remindLaterButton);

            Button skipButton = new Button(OnSkipVersionClicked) { text = $"Skip v{_latestVersion}" };
            skipButton.AddToClassList("cw-button");
            dismissActions.Add(skipButton);
        }

        /// <summary>
        /// Appends a single label/value metadata row to the target card container.
        /// </summary>
        /// <param name="parent">Parent card element.</param>
        /// <param name="labelText">Left-hand row label.</param>
        /// <param name="valueText">Right-hand row value.</param>
        private static void AddRow(VisualElement parent, string labelText, string valueText)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("cw-row");

            Label label = new Label(labelText);
            label.AddToClassList("cw-row__label");
            row.Add(label);

            Label value = new Label(valueText);
            value.AddToClassList("cw-row__value");
            row.Add(value);

            parent.Add(row);
        }

        /// <summary>
        /// Formats the "Update via" row value from the detected VPM applications.
        /// </summary>
        /// <param name="apps">Installed VPM apps ordered by preference.</param>
        /// <returns>Human-readable app list string.</returns>
        private static string BuildUpdateViaLabel(List<ConduitUpdateChecker.InstalledVpmApp> apps)
        {
            if (apps == null || apps.Count == 0) return "ALCOM or VCC";
            if (apps.Count == 1) return apps[0].Name;
            return $"{apps[0].Name} or {apps[1].Name}";
        }

        /// <summary>
        /// Resolves Conduit's stylesheet by GUID first, falling back to asset name lookup.
        /// </summary>
        /// <returns>The loaded ConduitWindow stylesheet, or null if not found.</returns>
        private static StyleSheet LoadStyleSheet()
        {
            if (_styleSheet != null) return _styleSheet;

            string guidPath = AssetDatabase.GUIDToAssetPath(STYLE_GUID);
            if (!string.IsNullOrEmpty(guidPath))
            {
                _styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(guidPath);
            }

            if (_styleSheet != null) return _styleSheet;

            string[] guids = AssetDatabase.FindAssets("t:StyleSheet " + STYLE_NAME);
            for (int i = 0; i < guids.Length; i++)
            {
                StyleSheet candidate = AssetDatabase.LoadAssetAtPath<StyleSheet>(AssetDatabase.GUIDToAssetPath(guids[i]));
                if (candidate != null)
                {
                    _styleSheet = candidate;
                    break;
                }
            }

            return _styleSheet;
        }

        /// <summary>
        /// Resolves Conduit's brand mark by GUID first, falling back to ConduitLogo inside Conduit's folder.
        /// </summary>
        /// <returns>The loaded brand mark texture, or null if not found.</returns>
        private static Texture2D LoadLogo()
        {
            if (_logo != null) return _logo;

            string guidPath = AssetDatabase.GUIDToAssetPath(LOGO_GUID);
            if (!string.IsNullOrEmpty(guidPath))
            {
                _logo = AssetDatabase.LoadAssetAtPath<Texture2D>(guidPath);
            }

            if (_logo != null) return _logo;

            string root = ConduitSkills.ConduitRoot();
            if (root.Length == 0) return null;

            string[] guids = AssetDatabase.FindAssets("t:Texture2D " + LOGO_NAME, new[] { root });
            for (int i = 0; i < guids.Length; i++)
            {
                string candidatePath = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!candidatePath.EndsWith("/" + LOGO_NAME + ".png", StringComparison.Ordinal)) continue;

                _logo = AssetDatabase.LoadAssetAtPath<Texture2D>(candidatePath);
                if (_logo != null) break;
            }

            return _logo;
        }

        #endregion

        #region Button Handlers

        /// <summary>
        /// Opens the GitHub release notes page for the advertised version.
        /// </summary>
        private void OnReleaseNotesClicked()
        {
            ConduitUpdateChecker.OpenReleaseNotes(_latestVersion);
        }

        /// <summary>
        /// Mutes the popup for the rest of this Unity session and closes it.
        /// </summary>
        private void OnRemindLaterClicked()
        {
            ConduitUpdateChecker.DismissForSession(_latestVersion);
            Close();
        }

        /// <summary>
        /// Persists a skip preference for the advertised version and closes the popup.
        /// </summary>
        private void OnSkipVersionClicked()
        {
            ConduitUpdateChecker.SkipVersion(_latestVersion);
            Close();
        }

        #endregion
    }
}
