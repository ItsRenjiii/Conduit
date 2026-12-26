/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// VRChat Avatars SDK Control Panel commands: listing and selecting scene avatars, reading and
    /// editing avatar metadata (session state and live panel data), and managing per-platform overrides.
    /// <para>
    /// Every SDK type is resolved at runtime via reflection so Conduit compiles cleanly in plain Unity
    /// and VRChat Worlds projects where <c>com.vrchat.avatars</c> is absent.
    /// </para>
    /// </summary>
    internal static partial class ConduitBridge
    {
        #region Constants

        /// <summary>SDK type storing avatar builder session fields across domain reloads.</summary>
        private const string VRC_AVATAR_STATE_TYPE = "VRC.SDK3A.Editor.AvatarBuilderSessionState";

        /// <summary>Base descriptor type shared by all VRChat avatars in a scene.</summary>
        private const string VRC_AVATAR_DESCRIPTOR_TYPE = "VRC.SDKBase.VRC_AvatarDescriptor";

        /// <summary>PipelineManager component type holding blueprintId and fallbackStatus.</summary>
        private const string VRC_PIPELINE_MANAGER_TYPE = "VRC.Core.PipelineManager";

        /// <summary>SDK helper static class managing per-platform avatar overrides.</summary>
        private const string VRC_PER_PLATFORM_OVERRIDES_TYPE = "VRC.SDK3A.Editor.PerPlatformOverrides";

        /// <summary>SessionState key where VRChat records content IDs whose copyright agreement was accepted.</summary>
        private const string VRC_COPYRIGHT_CONTENT_LIST_KEY = "VRCSdkControlPanel.CopyrightAgreement.ContentList";

        #endregion

        #region Avatar list and selection

        /// <summary>
        /// Lists all active <c>VRC_AvatarDescriptor</c> GameObjects in the open scene along with their
        /// hierarchy paths, instance IDs, blueprint IDs, override counts, and current panel selection.
        /// </summary>
        /// <returns>Formatted list of scene avatars, or why none could be listed.</returns>
        private static string VrcAvatarsCommand()
        {
            List<Component> descriptors = FindActiveSceneAvatars();
            if (descriptors.Count == 0)
            {
                return "No active VRC_AvatarDescriptor components were found in the open scene.";
            }

            GameObject selectedGo = null;
            Type panelType = FindLoadedType("VRCSdkControlPanel");
            if (panelType != null && ReadStaticUnityObject(panelType, "window") != null)
            {
                object builder;
                string ignoredError;
                if (TryGetVrcAvatarBuilder(panelType, out builder, out ignoredError))
                {
                    selectedGo = GetSelectedAvatarFromBuilder(builder);
                }
            }

            var report = new StringBuilder();
            report.Append("Found ").Append(descriptors.Count).Append(" active avatar(s) in the scene:");
            foreach (Component descriptor in descriptors)
            {
                GameObject go = descriptor.gameObject;
                bool isSelected = selectedGo != null && go == selectedGo;
                string blueprintId = ReadAvatarBlueprintId(go);
                int overrideCount = CountAvatarOverrides(go);

                report.Append(Environment.NewLine)
                    .Append(isSelected ? "* " : "  ")
                    .Append(GetGameObjectPath(go))
                    .Append(" [#").Append(go.GetInstanceID()).Append("]")
                    .Append("  blueprintId: ")
                    .Append(string.IsNullOrEmpty(blueprintId) ? "(new / unset)" : blueprintId);

                if (overrideCount > 0)
                {
                    report.Append("  overrides: ").Append(overrideCount);
                }

                if (isSelected)
                {
                    report.Append("  [selected]");
                }
            }

            return report.ToString();
        }

        /// <summary>
        /// Selects the named avatar GameObject in the VRChat SDK Control Panel's Avatar Builder and
        /// reads back the selected avatar to confirm.
        /// </summary>
        /// <param name="args">Target avatar path, name, or instance ID.</param>
        /// <returns>Confirmation with read-back evidence, or a refusal.</returns>
        private static string VrcAvatarSelectCommand(string args)
        {
            string targetArg = StripLeadingPipe(args);
            if (targetArg.Length == 0)
            {
                return "Usage: vrc-avatar-select <target>. Run vrc-avatars to list scene avatars.";
            }

            Type panelType;
            UnityEngine.Object panel;
            string panelError;
            if (!TryEnsureVrcPanel(out panelType, out panel, out panelError))
            {
                return panelError;
            }

            object builder;
            string builderError;
            if (!TryGetVrcAvatarBuilder(panelType, out builder, out builderError))
            {
                return builderError;
            }

            GameObject before = GetSelectedAvatarFromBuilder(builder);
            GameObject targetGo;
            string resolveError;
            if (!TryResolveAvatarTarget(builder, targetArg, out targetGo, out resolveError))
            {
                return resolveError;
            }

            string selectError;
            if (!TrySelectAvatarOnBuilder(builder, targetGo, out selectError))
            {
                return selectError;
            }

            GameObject after = GetSelectedAvatarFromBuilder(builder);
            string beforeLabel = before == null ? "(none)" : GetGameObjectPath(before) + " [#" + before.GetInstanceID() + "]";
            string afterLabel = after == null ? "(none)" : GetGameObjectPath(after) + " [#" + after.GetInstanceID() + "]";

            if (after != targetGo)
            {
                return "Selection mismatch: requested " + GetGameObjectPath(targetGo)
                    + ", but the SDK builder reports " + afterLabel + ".";
            }

            return "Selected avatar: " + beforeLabel + " -> " + afterLabel;
        }

        #endregion

        #region Avatar info and metadata

        /// <summary>
        /// Reads the metadata, session state, panel-loaded remote record (when available), fallback status,
        /// per-platform overrides, and copyright agreement status for the named or selected avatar.
        /// </summary>
        /// <param name="args">Optional target avatar (with or without leading pipe).</param>
        /// <returns>Structured metadata report, or a refusal.</returns>
        private static string VrcAvatarInfoCommand(string args)
        {
            string targetArg = StripLeadingPipe(args);

            object builder = null;
            Type panelType = FindLoadedType("VRCSdkControlPanel");
            if (panelType != null && ReadStaticUnityObject(panelType, "window") != null)
            {
                string ignoredError;
                TryGetVrcAvatarBuilder(panelType, out builder, out ignoredError);
            }

            GameObject targetGo;
            string resolveError;
            if (!TryResolveAvatarTarget(builder, targetArg, out targetGo, out resolveError))
            {
                return resolveError;
            }

            Type state = FindLoadedType(VRC_AVATAR_STATE_TYPE);
            if (state == null)
            {
                return "AvatarBuilderSessionState was not found; this project has no Avatars SDK.";
            }

            string blueprintId = ReadAvatarBlueprintId(targetGo);
            string fallbackStatus = ReadAvatarFallbackStatus(targetGo);
            bool isNew = string.IsNullOrWhiteSpace(blueprintId);

            // Prefer live panel _avatarData when the panel has loaded this exact existing avatar;
            // fall back to AvatarBuilderSessionState otherwise.
            object panelAvatarData = TryReadPanelAvatarData(builder, targetGo, blueprintId);
            bool fromPanel = panelAvatarData != null;

            string name;
            string description;
            string visibility;
            string primaryStyle;
            string secondaryStyle;
            string thumbPath;
            List<string> tags;

            if (fromPanel)
            {
                Type dataType = panelAvatarData.GetType();
                name = Convert.ToString(ReadMemberValue(panelAvatarData, dataType, "Name")) ?? string.Empty;
                description = Convert.ToString(ReadMemberValue(panelAvatarData, dataType, "Description")) ?? string.Empty;
                visibility = Convert.ToString(ReadMemberValue(panelAvatarData, dataType, "ReleaseStatus")) ?? "private";
                object stylesObj = ReadMemberValue(panelAvatarData, dataType, "Styles");
                primaryStyle = stylesObj == null ? null : Convert.ToString(ReadMemberValue(stylesObj, stylesObj.GetType(), "Primary"));
                secondaryStyle = stylesObj == null ? null : Convert.ToString(ReadMemberValue(stylesObj, stylesObj.GetType(), "Secondary"));
                thumbPath = ReadMemberValue(builder, builder.GetType(), "_newThumbnailImagePath") as string
                    ?? Convert.ToString(ReadMemberValue(panelAvatarData, dataType, "ThumbnailImageUrl"))
                    ?? string.Empty;
                tags = ReadStringListMember(panelAvatarData, dataType, "Tags");
            }
            else
            {
                name = ReadStaticMember(state, "AvatarName") as string ?? string.Empty;
                description = ReadStaticMember(state, "AvatarDesc") as string ?? string.Empty;
                visibility = ReadStaticMember(state, "AvatarReleaseStatus") as string ?? "private";
                primaryStyle = ReadStaticMember(state, "AvatarPrimaryStyle") as string;
                secondaryStyle = ReadStaticMember(state, "AvatarSecondaryStyle") as string;
                thumbPath = ReadStaticMember(state, "AvatarThumbPath") as string ?? string.Empty;
                tags = VrcReadAvatarSessionTags(state);
            }

            var warnings = new List<string>();
            var authored = new List<string>();
            var other = new List<string>();
            foreach (string tag in tags)
            {
                if (VrcIsContentWarning(tag)) warnings.Add(tag + " (" + VrcWarningLabel(tag) + ")");
                else if (IsVrcAuthorTag(tag)) authored.Add(tag.Substring(VRC_AUTHOR_TAG_PREFIX.Length));
                else if (tag != VRC_REVIEWED_TAG) other.Add(tag);
            }

            var report = new StringBuilder();
            report.Append("avatar: ").Append(GetGameObjectPath(targetGo)).Append(" [#").Append(targetGo.GetInstanceID()).Append("]");
            report.Append(Environment.NewLine).Append("blueprintId: ").Append(isNew ? "(new / unset)" : blueprintId);
            report.Append(Environment.NewLine).Append("recordKind: ").Append(isNew ? "new avatar" : "existing avatar");
            report.Append(Environment.NewLine).Append("dataSource: ").Append(fromPanel ? "SDK panel loaded record" : "AvatarBuilderSessionState");
            report.Append(Environment.NewLine).Append("name: ").Append(VrcDescribe(name));
            report.Append(Environment.NewLine).Append("description: ").Append(VrcDescribe(description));
            report.Append(Environment.NewLine).Append("visibility: ").Append(VrcDescribe(visibility));
            report.Append(Environment.NewLine).Append("primaryStyle: ").Append(VrcDescribe(primaryStyle));
            report.Append(Environment.NewLine).Append("secondaryStyle: ").Append(VrcDescribe(secondaryStyle));
            report.Append(Environment.NewLine).Append("thumbnailPath: ").Append(VrcDescribe(thumbPath));
            report.Append(Environment.NewLine).Append("contentWarnings: ")
                .Append(warnings.Count == 0 ? "(none marked)" : string.Join(", ", warnings.ToArray()));
            report.Append(Environment.NewLine).Append("tags: ")
                .Append(authored.Count == 0 ? "(none)" : string.Join(", ", authored.ToArray()));
            if (other.Count > 0)
            {
                report.Append(Environment.NewLine).Append("otherTags: ").Append(string.Join(", ", other.ToArray()));
            }

            var platforms = ReadStaticMember(state, "AvatarPlatforms") as IList;
            var platformNames = new List<string>();
            if (platforms != null)
            {
                foreach (object platform in platforms) platformNames.Add(Convert.ToString(platform));
            }

            report.Append(Environment.NewLine).Append("platforms: ")
                .Append(platformNames.Count == 0
                    ? "(none selected; defaults to active build target " + EditorUserBuildSettings.activeBuildTarget + ")"
                    : string.Join(", ", platformNames.ToArray()));
            report.Append(Environment.NewLine).Append("fallbackStatus: ").Append(VrcDescribe(fallbackStatus));

            string overridesSummary = FormatAvatarOverridesSummary(targetGo);
            report.Append(Environment.NewLine).Append("perPlatformOverrides: ").Append(overridesSummary);

            bool copyrightInSession = !isNew && HasSessionCopyrightAgreement(blueprintId);
            report.Append(Environment.NewLine).Append("copyrightAgreedInSession: ")
                .Append(isNew ? "false (new avatar has no blueprintId yet)" : (copyrightInSession ? "true" : "false"));

            if (tags.Contains(VRC_REVIEWED_TAG))
            {
                report.Append(Environment.NewLine)
                    .Append("Moderation has reviewed this avatar's content warnings, so the panel locks them.");
            }

            return report.ToString();
        }

        /// <summary>
        /// Writes avatar metadata fields atomically after validating every key and value.
        /// Updates <c>AvatarBuilderSessionState</c> and, when the target matches the live SDK panel's
        /// selected avatar, updates the panel's in-memory avatar data as well.
        /// </summary>
        /// <param name="args">Flat JSON payload followed by an optional pipe-delimited target avatar.</param>
        /// <returns>Per-field old -> new read-back evidence, or a refusal.</returns>
        private static string VrcAvatarSetCommand(string args)
        {
            string raw = (args ?? string.Empty).Trim();
            if (raw.StartsWith("|", StringComparison.Ordinal)) raw = raw.Substring(1).Trim();
            if (raw.Length == 0)
            {
                return "Usage: vrc-avatar-set | <json> [| target]. Keys: name, description, visibility "
                    + "(private|public), thumbnailPath, tags[], contentWarnings[], primaryStyle, "
                    + "secondaryStyle, platforms[], blueprintId. Run vrc-avatar-info to see current values.";
            }

            string[] sections = SplitPipeArgs(raw);
            string payload = sections[0].Trim();
            string targetArg = sections.Length > 1 ? sections[1].Trim() : string.Empty;

            Type state = FindLoadedType(VRC_AVATAR_STATE_TYPE);
            if (state == null)
            {
                return "AvatarBuilderSessionState was not found; this project has no Avatars SDK.";
            }

            JObject requested;
            try { requested = JObject.Parse(payload); }
            catch (Exception ex) { return "The payload is not a JSON object: " + ex.Message; }

            object builder = null;
            Type panelType = FindLoadedType("VRCSdkControlPanel");
            if (panelType != null && ReadStaticUnityObject(panelType, "window") != null)
            {
                string ignoredError;
                TryGetVrcAvatarBuilder(panelType, out builder, out ignoredError);
            }

            GameObject targetGo = null;
            bool needsTarget = targetArg.Length > 0 || requested["blueprintId"] != null;
            if (needsTarget)
            {
                string resolveError;
                if (!TryResolveAvatarTarget(builder, targetArg, out targetGo, out resolveError))
                {
                    return resolveError;
                }
            }
            else if (builder != null)
            {
                targetGo = GetSelectedAvatarFromBuilder(builder);
            }

            var plannedSession = new List<KeyValuePair<string, object>>();
            var unknown = new List<string>();
            List<string> tags = VrcReadAvatarSessionTags(state);
            bool tagsChanged = false;
            bool blueprintChanged = false;
            string newBlueprintId = null;

            // Validate every field BEFORE mutating anything.
            foreach (var field in requested)
            {
                switch (field.Key)
                {
                    case "name":
                        plannedSession.Add(new KeyValuePair<string, object>("AvatarName", (string)field.Value ?? string.Empty));
                        break;

                    case "description":
                        plannedSession.Add(new KeyValuePair<string, object>("AvatarDesc", (string)field.Value ?? string.Empty));
                        break;

                    case "visibility":
                    case "releaseStatus":
                    {
                        string vis = ((string)field.Value ?? string.Empty).Trim().ToLowerInvariant();
                        if (vis != "private" && vis != "public")
                        {
                            return "Refusing the whole payload: " + field.Key + " must be 'private' or 'public', "
                                + "and was '" + Convert.ToString(field.Value) + "'. Nothing was changed.";
                        }

                        plannedSession.Add(new KeyValuePair<string, object>("AvatarReleaseStatus", vis));
                        break;
                    }

                    case "thumbnailPath":
                    {
                        string path = (string)field.Value ?? string.Empty;
                        if (path.Length > 0 && !File.Exists(path))
                        {
                            return "Refusing the whole payload: thumbnailPath '" + path
                                + "' does not exist on disk. Nothing was changed.";
                        }

                        plannedSession.Add(new KeyValuePair<string, object>("AvatarThumbPath", path));
                        break;
                    }

                    case "primaryStyle":
                    {
                        string style = field.Value == null || field.Value.Type == JTokenType.Null
                            ? null
                            : ((string)field.Value).Trim();
                        if (string.IsNullOrEmpty(style)) style = null;
                        plannedSession.Add(new KeyValuePair<string, object>("AvatarPrimaryStyle", style));
                        break;
                    }

                    case "secondaryStyle":
                    {
                        string style = field.Value == null || field.Value.Type == JTokenType.Null
                            ? null
                            : ((string)field.Value).Trim();
                        if (string.IsNullOrEmpty(style)) style = null;
                        plannedSession.Add(new KeyValuePair<string, object>("AvatarSecondaryStyle", style));
                        break;
                    }

                    case "contentWarnings":
                    {
                        var resolved = new List<string>();
                        foreach (JToken entry in VrcAsArray(field.Value))
                        {
                            string tag = VrcResolveWarning(Convert.ToString(entry));
                            if (tag == null)
                            {
                                return "Refusing the whole payload: '" + Convert.ToString(entry)
                                    + "' is not a content warning. " + VrcWarningList() + " Nothing was changed.";
                            }

                            if (!resolved.Contains(tag)) resolved.Add(tag);
                        }

                        tags.RemoveAll(VrcIsContentWarning);
                        tags.AddRange(resolved);
                        tagsChanged = true;
                        break;
                    }

                    case "tags":
                    {
                        var resolved = new List<string>();
                        foreach (JToken entry in VrcAsArray(field.Value))
                        {
                            string entryText = (Convert.ToString(entry) ?? string.Empty).Trim();
                            if (entryText.Length == 0) continue;

                            string tag = IsVrcAuthorTag(entryText)
                                ? entryText
                                : VRC_AUTHOR_TAG_PREFIX + entryText.ToLowerInvariant().Replace(' ', '_');
                            if (!resolved.Contains(tag)) resolved.Add(tag);
                        }

                        tags.RemoveAll(IsVrcAuthorTag);
                        tags.AddRange(resolved);
                        tagsChanged = true;
                        break;
                    }

                    case "platforms":
                    {
                        var parsedTargets = new List<BuildTarget>();
                        foreach (JToken entry in VrcAsArray(field.Value))
                        {
                            BuildTarget parsed;
                            if (!TryParseVrcBuildTarget(Convert.ToString(entry), out parsed))
                            {
                                return "Refusing the whole payload: '" + Convert.ToString(entry)
                                    + "' is not a supported VRChat avatar platform. Accepted: Windows "
                                    + "(StandaloneWindows64), Android, iOS. Nothing was changed.";
                            }

                            if (!parsedTargets.Contains(parsed)) parsedTargets.Add(parsed);
                        }

                        plannedSession.Add(new KeyValuePair<string, object>("AvatarPlatforms", parsedTargets));
                        break;
                    }

                    case "blueprintId":
                    {
                        newBlueprintId = (string)field.Value ?? string.Empty;
                        blueprintChanged = true;
                        break;
                    }

                    default:
                        unknown.Add(field.Key);
                        break;
                }
            }

            if (unknown.Count > 0)
            {
                return "Refusing the whole payload: no such field " + string.Join(", ", unknown.ToArray())
                    + ". Accepted: name, description, visibility, releaseStatus, thumbnailPath, tags, "
                    + "contentWarnings, primaryStyle, secondaryStyle, platforms, blueprintId. Nothing was changed.";
            }

            if (plannedSession.Count == 0 && !tagsChanged && !blueprintChanged)
            {
                return "Nothing to change: the payload named no fields.";
            }

            var evidence = new StringBuilder();
            foreach (KeyValuePair<string, object> change in plannedSession)
            {
                object before = ReadStaticMember(state, change.Key);
                string writeError = WriteStaticMember(state, change.Key, change.Value);
                if (writeError != null)
                {
                    evidence.Append(Environment.NewLine).Append(change.Key).Append(": not written - ").Append(writeError);
                    continue;
                }

                object after = ReadStaticMember(state, change.Key);
                evidence.Append(Environment.NewLine).Append(change.Key).Append(": ")
                    .Append(FormatVrcValue(before)).Append(" -> ").Append(FormatVrcValue(after));
            }

            if (tagsChanged)
            {
                string before = Convert.ToString(ReadStaticMember(state, "AvatarTags"));
                string writeError = WriteStaticMember(state, "AvatarTags", string.Join("|", tags.ToArray()));
                evidence.Append(Environment.NewLine).Append("AvatarTags: ");
                if (writeError != null) evidence.Append("not written - ").Append(writeError);
                else
                {
                    evidence.Append(VrcDescribe(before)).Append(" -> ")
                        .Append(VrcDescribe(Convert.ToString(ReadStaticMember(state, "AvatarTags"))));
                }
            }

            if (blueprintChanged && targetGo != null)
            {
                string beforeId = ReadAvatarBlueprintId(targetGo);
                string bpError = WriteAvatarBlueprintId(targetGo, newBlueprintId);
                evidence.Append(Environment.NewLine).Append("blueprintId (").Append(GetGameObjectPath(targetGo)).Append("): ");
                if (bpError != null) evidence.Append("not written - ").Append(bpError);
                else
                {
                    evidence.Append(VrcDescribe(beforeId)).Append(" -> ")
                        .Append(VrcDescribe(ReadAvatarBlueprintId(targetGo)));
                }
            }

            return "Wrote the avatar fields." + evidence.ToString();
        }

        #endregion

        #region Per-platform overrides

        /// <summary>
        /// Reads or sets per-platform avatar overrides (<c>VRCPerPlatformOverrides</c>) for the named or
        /// currently selected avatar.
        /// </summary>
        /// <param name="args">Optional target avatar and optional pipe-delimited overrides JSON.</param>
        /// <returns>Current overrides or before -> after mutation evidence.</returns>
        private static string VrcAvatarOverridesCommand(string args)
        {
            string raw = (args ?? string.Empty).Trim();
            if (raw.StartsWith("|", StringComparison.Ordinal)) raw = raw.Substring(1).Trim();

            string targetArg = string.Empty;
            string overridesJson = string.Empty;
            if (raw.Length > 0)
            {
                string[] sections = SplitPipeArgs(raw);
                if (sections.Length == 1 && (sections[0].Trim().StartsWith("{", StringComparison.Ordinal)
                    || string.Equals(sections[0].Trim(), "null", StringComparison.OrdinalIgnoreCase)))
                {
                    overridesJson = sections[0].Trim();
                }
                else
                {
                    targetArg = sections[0].Trim();
                    if (sections.Length > 1) overridesJson = sections[1].Trim();
                }
            }

            object builder = null;
            Type panelType = FindLoadedType("VRCSdkControlPanel");
            if (panelType != null && ReadStaticUnityObject(panelType, "window") != null)
            {
                string ignoredError;
                TryGetVrcAvatarBuilder(panelType, out builder, out ignoredError);
            }

            GameObject targetGo;
            string resolveError;
            if (!TryResolveAvatarTarget(builder, targetArg, out targetGo, out resolveError))
            {
                return resolveError;
            }

            if (overridesJson.Length == 0)
            {
                return "Per-platform overrides for " + GetGameObjectPath(targetGo) + " [#"
                    + targetGo.GetInstanceID() + "]: " + FormatAvatarOverridesSummary(targetGo);
            }

            Type helperType = FindLoadedType(VRC_PER_PLATFORM_OVERRIDES_TYPE);
            Type descriptorType = FindLoadedType(VRC_AVATAR_DESCRIPTOR_TYPE);
            if (helperType == null || descriptorType == null)
            {
                return "PerPlatformOverrides type was not found; this project has no Avatars SDK.";
            }

            string before = FormatAvatarOverridesSummary(targetGo);

            if (string.Equals(overridesJson, "null", StringComparison.OrdinalIgnoreCase))
            {
                MethodInfo clearMethod = helperType.GetMethod("ClearPlatformOverrides", BindingFlags.Static | BindingFlags.Public);
                if (clearMethod == null) return "PerPlatformOverrides.ClearPlatformOverrides was not found in this SDK.";
                clearMethod.Invoke(null, new object[] { targetGo });
                return "Cleared per-platform overrides for " + GetGameObjectPath(targetGo) + ": "
                    + before + " -> " + FormatAvatarOverridesSummary(targetGo);
            }

            JObject map;
            try { map = JObject.Parse(overridesJson); }
            catch (Exception ex) { return "overridesJson is not a JSON object: " + ex.Message; }

            if (map.Count == 0)
            {
                MethodInfo clearMethod = helperType.GetMethod("ClearPlatformOverrides", BindingFlags.Static | BindingFlags.Public);
                if (clearMethod == null) return "PerPlatformOverrides.ClearPlatformOverrides was not found in this SDK.";
                clearMethod.Invoke(null, new object[] { targetGo });
                return "Cleared per-platform overrides for " + GetGameObjectPath(targetGo) + ": "
                    + before + " -> " + FormatAvatarOverridesSummary(targetGo);
            }

            Type optionType = helperType.GetNestedType("Option", BindingFlags.Public);
            if (optionType == null) return "PerPlatformOverrides.Option was not found in this SDK.";

            Type listType = typeof(List<>).MakeGenericType(optionType);
            var optionsList = (IList)Activator.CreateInstance(listType);
            FieldInfo avatarField = optionType.GetField("avatar", BindingFlags.Instance | BindingFlags.Public);
            FieldInfo platformField = optionType.GetField("platform", BindingFlags.Instance | BindingFlags.Public);
            if (avatarField == null || platformField == null)
            {
                return "PerPlatformOverrides.Option fields (avatar, platform) were not found in this SDK.";
            }

            // Validate every entry before mutating.
            foreach (var pair in map)
            {
                BuildTarget platform;
                if (!TryParseVrcBuildTarget(pair.Key, out platform))
                {
                    return "Refusing the whole payload: '" + pair.Key + "' is not a supported platform "
                        + "(Windows, Android, iOS). Nothing was changed.";
                }

                string overrideTargetName = (string)pair.Value ?? string.Empty;
                if (string.IsNullOrWhiteSpace(overrideTargetName)) continue;

                GameObject overrideGo;
                string findError = TryFindGameObject(overrideTargetName, out overrideGo);
                if (findError != null || overrideGo == null)
                {
                    return "Refusing the whole payload: override avatar for " + platform + " not found ("
                        + (findError ?? overrideTargetName) + "). Nothing was changed.";
                }

                Component overrideDescriptor = overrideGo.GetComponent(descriptorType);
                if (overrideDescriptor == null)
                {
                    return "Refusing the whole payload: " + GetGameObjectPath(overrideGo)
                        + " has no VRC_AvatarDescriptor. Nothing was changed.";
                }

                object option = Activator.CreateInstance(optionType);
                avatarField.SetValue(option, overrideDescriptor);
                platformField.SetValue(option, platform);
                optionsList.Add(option);
            }

            MethodInfo setMethod = helperType.GetMethod("SetPlatformOverrides", BindingFlags.Static | BindingFlags.Public);
            if (setMethod == null) return "PerPlatformOverrides.SetPlatformOverrides was not found in this SDK.";

            setMethod.Invoke(null, new object[] { targetGo, optionsList });
            return "Updated per-platform overrides for " + GetGameObjectPath(targetGo) + ": "
                + before + " -> " + FormatAvatarOverridesSummary(targetGo);
        }

        #endregion

        #region Shared avatar helpers

        /// <summary>Finds all active <c>VRC_AvatarDescriptor</c> components in the open scenes.</summary>
        /// <returns>Active avatar descriptor components.</returns>
        private static List<Component> FindActiveSceneAvatars()
        {
            var results = new List<Component>();
            Type descriptorType = FindLoadedType(VRC_AVATAR_DESCRIPTOR_TYPE);
            if (descriptorType == null) return results;

            UnityEngine.Object[] found = UnityEngine.Object.FindObjectsOfType(descriptorType, false);
            foreach (UnityEngine.Object obj in found)
            {
                var comp = obj as Component;
                if (comp != null && comp.gameObject != null && comp.gameObject.activeInHierarchy)
                {
                    results.Add(comp);
                }
            }

            return results;
        }

        /// <summary>
        /// Resolves an avatar GameObject from an explicit target string, or falls back to the SDK panel's
        /// currently selected avatar, or the first active scene avatar.
        /// </summary>
        /// <param name="builder">Live avatar builder, or null if the panel is closed.</param>
        /// <param name="targetArg">Explicit target path/name/ID, or empty to use the selected avatar.</param>
        /// <param name="avatarGo">Receives the resolved avatar GameObject.</param>
        /// <param name="error">Receives the refusal reason when no valid avatar could be resolved.</param>
        /// <returns>True when an avatar GameObject with a <c>VRC_AvatarDescriptor</c> was resolved.</returns>
        private static bool TryResolveAvatarTarget(
            object builder, string targetArg, out GameObject avatarGo, out string error)
        {
            avatarGo = null;
            error = null;

            Type descriptorType = FindLoadedType(VRC_AVATAR_DESCRIPTOR_TYPE);
            if (descriptorType == null)
            {
                error = "VRC_AvatarDescriptor was not found; this project has no Avatars SDK.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(targetArg))
            {
                string findError = TryFindGameObject(targetArg, out avatarGo);
                if (findError != null || avatarGo == null)
                {
                    error = "Avatar target not found: " + (findError ?? targetArg)
                        + ". Run vrc-avatars to list active avatars in the scene.";
                    return false;
                }

                if (avatarGo.GetComponent(descriptorType) == null)
                {
                    error = GetGameObjectPath(avatarGo) + " does not have a VRC_AvatarDescriptor component.";
                    avatarGo = null;
                    return false;
                }

                return true;
            }

            GameObject selected = GetSelectedAvatarFromBuilder(builder);
            if (selected != null && selected.GetComponent(descriptorType) != null)
            {
                avatarGo = selected;
                return true;
            }

            List<Component> active = FindActiveSceneAvatars();
            if (active.Count == 0)
            {
                error = "No active VRC_AvatarDescriptor was found in the open scene.";
                return false;
            }

            avatarGo = active[0].gameObject;
            return true;
        }

        /// <summary>
        /// Reads the currently selected avatar GameObject from the live builder, checking the public
        /// <c>SelectedAvatar</c> property first and falling back to the static <c>_selectedAvatar</c> field.
        /// </summary>
        /// <param name="builder">Live avatar builder instance, or null.</param>
        /// <returns>Selected avatar GameObject, or null.</returns>
        private static GameObject GetSelectedAvatarFromBuilder(object builder)
        {
            if (builder != null)
            {
                var selectedGo = ReadMemberValue(builder, builder.GetType(), "SelectedAvatar") as GameObject;
                if (selectedGo != null) return selectedGo;
            }

            Type builderClass = FindLoadedType("VRC.SDK3A.Editor.VRCSdkControlPanelAvatarBuilder");
            if (builderClass == null) return null;

            var descriptor = ReadStaticUnityObject(builderClass, "_selectedAvatar") as Component;
            return descriptor != null ? descriptor.gameObject : null;
        }

        /// <summary>
        /// Selects an avatar on the Avatar Builder safely, using the public <c>SelectAvatar(GameObject)</c>
        /// API when the panel UI is mounted and falling back to the static <c>_selectedAvatar</c> field
        /// when the Control Panel is on another tab so it never null-refs on <c>_avatarSelector</c>.
        /// </summary>
        /// <param name="builder">Live avatar builder instance.</param>
        /// <param name="avatarGo">Avatar GameObject carrying a <c>VRC_AvatarDescriptor</c>.</param>
        /// <param name="error">Receives the refusal reason on failure.</param>
        /// <returns>True when the avatar is selected.</returns>
        private static bool TrySelectAvatarOnBuilder(object builder, GameObject avatarGo, out string error)
        {
            error = null;
            if (builder == null || avatarGo == null)
            {
                error = "Avatar builder or target GameObject is null.";
                return false;
            }

            // Do not re-select an already-selected avatar: SelectAvatar triggers HandleAvatarSwitch,
            // which clears _avatarData while starting an async remote fetch.
            if (GetSelectedAvatarFromBuilder(builder) == avatarGo)
            {
                return true;
            }

            Type descriptorType = FindLoadedType(VRC_AVATAR_DESCRIPTOR_TYPE);
            Component descriptor = descriptorType == null ? null : avatarGo.GetComponent(descriptorType);
            if (descriptor == null)
            {
                error = GetGameObjectPath(avatarGo) + " has no VRC_AvatarDescriptor.";
                return false;
            }

            Type builderType = builder.GetType();
            object avatarSelector = ReadMemberValue(builder, builderType, "_avatarSelector");
            object instance = ReadStaticMember(builderType, "_instance");

            if (avatarSelector != null && instance != null)
            {
                MethodInfo selectMethod = builderType.GetMethod("SelectAvatar", new[] { typeof(GameObject) });
                if (selectMethod != null)
                {
                    try
                    {
                        selectMethod.Invoke(builder, new object[] { avatarGo });
                        return true;
                    }
                    catch (Exception ex)
                    {
                        error = "SDK SelectAvatar failed: " + Unwrap(ex);
                        return false;
                    }
                }
            }

            // Panel UI is not currently on the Builder tab (_avatarSelector is null), so set the static
            // backing field directly so validation and builds target this avatar without NRE.
            Type baseBuilder = FindLoadedType("VRC.SDK3A.Editor.VRCSdkControlPanelAvatarBuilder") ?? builderType;
            string writeErr = WriteStaticMember(baseBuilder, "_selectedAvatar", descriptor);
            if (writeErr != null)
            {
                error = "Could not select avatar on builder: " + writeErr;
                return false;
            }

            return true;
        }

        /// <summary>Reads <c>PipelineManager.blueprintId</c> on an avatar GameObject.</summary>
        /// <param name="avatarGo">Avatar GameObject.</param>
        /// <returns>The blueprint ID, or empty string when absent.</returns>
        private static string ReadAvatarBlueprintId(GameObject avatarGo)
        {
            if (avatarGo == null) return string.Empty;
            Type pmType = FindLoadedType(VRC_PIPELINE_MANAGER_TYPE);
            if (pmType == null) return string.Empty;
            Component pm = avatarGo.GetComponent(pmType);
            if (pm == null) return string.Empty;
            return Convert.ToString(ReadMemberValue(pm, pmType, "blueprintId")) ?? string.Empty;
        }

        /// <summary>Writes <c>PipelineManager.blueprintId</c> on an avatar GameObject under Undo.</summary>
        /// <param name="avatarGo">Avatar GameObject.</param>
        /// <param name="blueprintId">Blueprint ID to assign (or empty string to clear).</param>
        /// <returns>Null on success, or an error string.</returns>
        private static string WriteAvatarBlueprintId(GameObject avatarGo, string blueprintId)
        {
            Type pmType = FindLoadedType(VRC_PIPELINE_MANAGER_TYPE);
            if (pmType == null) return "PipelineManager type was not found.";
            Component pm = avatarGo.GetComponent(pmType);
            if (pm == null) return "No PipelineManager component on " + GetGameObjectPath(avatarGo) + ".";

            FieldInfo field = pmType.GetField("blueprintId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return "PipelineManager.blueprintId field was not found.";

            Undo.RecordObject(pm, "Conduit Set Avatar Blueprint ID");
            field.SetValue(pm, blueprintId ?? string.Empty);
            EditorUtility.SetDirty(pm);
            return null;
        }

        /// <summary>Reads <c>PipelineManager.fallbackStatus</c> on an avatar GameObject.</summary>
        /// <param name="avatarGo">Avatar GameObject.</param>
        /// <returns>Fallback status string, or empty.</returns>
        private static string ReadAvatarFallbackStatus(GameObject avatarGo)
        {
            if (avatarGo == null) return string.Empty;
            Type pmType = FindLoadedType(VRC_PIPELINE_MANAGER_TYPE);
            if (pmType == null) return string.Empty;
            Component pm = avatarGo.GetComponent(pmType);
            if (pm == null) return string.Empty;
            return Convert.ToString(ReadMemberValue(pm, pmType, "fallbackStatus")) ?? string.Empty;
        }

        /// <summary>
        /// Reads the live panel's loaded <c>_avatarData</c> when the builder is showing the same existing
        /// avatar and its ID matches <paramref name="blueprintId"/>.
        /// </summary>
        /// <param name="builder">Live avatar builder, or null.</param>
        /// <param name="targetGo">Target avatar GameObject.</param>
        /// <param name="blueprintId">Target avatar's blueprint ID.</param>
        /// <returns>Boxed <c>VRCAvatar</c> struct, or null when not loaded.</returns>
        private static object TryReadPanelAvatarData(object builder, GameObject targetGo, string blueprintId)
        {
            if (builder == null || targetGo == null || string.IsNullOrWhiteSpace(blueprintId)) return null;
            if (GetSelectedAvatarFromBuilder(builder) != targetGo) return null;

            object data = ReadMemberValue(builder, builder.GetType(), "_avatarData");
            if (data == null) return null;

            string loadedId = Convert.ToString(ReadMemberValue(data, data.GetType(), "ID"));
            return string.Equals(loadedId, blueprintId, StringComparison.Ordinal) ? data : null;
        }

        /// <summary>Reads the pipe-joined tag list from <c>AvatarBuilderSessionState.AvatarTags</c>.</summary>
        /// <param name="state">Resolved <c>AvatarBuilderSessionState</c> type.</param>
        /// <returns>Deduplicated list of tags.</returns>
        private static List<string> VrcReadAvatarSessionTags(Type state)
        {
            var joined = ReadStaticMember(state, "AvatarTags") as string ?? string.Empty;
            var tags = new List<string>();
            foreach (string tag in joined.Split('|'))
            {
                string trimmed = tag.Trim();
                if (trimmed.Length > 0 && !tags.Contains(trimmed)) tags.Add(trimmed);
            }

            return tags;
        }

        /// <summary>Reads a <c>List&lt;string&gt;</c> property or field from a reflected object.</summary>
        /// <param name="target">Object instance.</param>
        /// <param name="type">Its type.</param>
        /// <param name="name">Member name.</param>
        /// <returns>Copied list of strings, never null.</returns>
        private static List<string> ReadStringListMember(object target, Type type, string name)
        {
            var result = new List<string>();
            var list = ReadMemberValue(target, type, name) as IList;
            if (list == null) return result;
            foreach (object item in list)
            {
                string value = Convert.ToString(item);
                if (!string.IsNullOrEmpty(value)) result.Add(value);
            }

            return result;
        }

        /// <summary>Gets the SDK's per-platform override list object for an avatar, or null.</summary>
        /// <param name="avatarGo">Avatar GameObject.</param>
        /// <returns>The <c>List&lt;PerPlatformOverrides.Option&gt;</c> instance, or null.</returns>
        private static object GetAvatarOverridesObject(GameObject avatarGo)
        {
            if (avatarGo == null) return null;
            Type helperType = FindLoadedType(VRC_PER_PLATFORM_OVERRIDES_TYPE);
            if (helperType == null) return null;
            MethodInfo getter = helperType.GetMethod("GetPlatformOverrides", BindingFlags.Static | BindingFlags.Public);
            if (getter == null) return null;
            return getter.Invoke(null, new object[] { avatarGo });
        }

        /// <summary>Counts configured per-platform overrides on an avatar GameObject.</summary>
        /// <param name="avatarGo">Avatar GameObject.</param>
        /// <returns>Number of overrides.</returns>
        private static int CountAvatarOverrides(GameObject avatarGo)
        {
            var list = GetAvatarOverridesObject(avatarGo) as IList;
            return list == null ? 0 : list.Count;
        }

        /// <summary>Formats per-platform overrides for display.</summary>
        /// <param name="avatarGo">Avatar GameObject.</param>
        /// <returns>Human-readable summary.</returns>
        private static string FormatAvatarOverridesSummary(GameObject avatarGo)
        {
            var list = GetAvatarOverridesObject(avatarGo) as IList;
            if (list == null || list.Count == 0) return "(none)";

            var parts = new List<string>();
            foreach (object option in list)
            {
                Type optType = option.GetType();
                string platform = Convert.ToString(ReadMemberValue(option, optType, "platform"));
                var desc = ReadMemberValue(option, optType, "avatar") as Component;
                string descLabel = desc == null
                    ? "(null)"
                    : GetGameObjectPath(desc.gameObject) + " [#" + desc.gameObject.GetInstanceID() + "]";
                parts.Add(platform + "=" + descLabel);
            }

            return string.Join(", ", parts.ToArray());
        }

        /// <summary>Checks whether a content ID is already in VRChat's session copyright-agreement list.</summary>
        /// <param name="contentId">Blueprint ID to check.</param>
        /// <returns>True when already agreed in this editor session.</returns>
        private static bool HasSessionCopyrightAgreement(string contentId)
        {
            if (string.IsNullOrWhiteSpace(contentId)) return false;
            string saved = SessionState.GetString(VRC_COPYRIGHT_CONTENT_LIST_KEY, string.Empty);
            if (string.IsNullOrWhiteSpace(saved)) return false;
            foreach (string entry in saved.Split(';'))
            {
                if (string.Equals(entry.Trim(), contentId, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        /// <summary>Parses a VRChat avatar platform name into a Unity <see cref="BuildTarget"/>.</summary>
        /// <param name="name">Platform name (Windows, StandaloneWindows64, Android, Quest, iOS).</param>
        /// <param name="target">Receives the parsed build target.</param>
        /// <returns>True when recognized.</returns>
        private static bool TryParseVrcBuildTarget(string name, out BuildTarget target)
        {
            target = BuildTarget.NoTarget;
            string key = (name ?? string.Empty).Trim().ToLowerInvariant();
            switch (key)
            {
                case "windows":
                case "pc":
                case "standalonewindows":
                case "standalonewindows64":
                    target = BuildTarget.StandaloneWindows64;
                    return true;
                case "android":
                case "quest":
                    target = BuildTarget.Android;
                    return true;
                case "ios":
                    target = BuildTarget.iOS;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Formats a reflected session value (string, list, or null) for read-back evidence.</summary>
        /// <param name="value">Value to format.</param>
        /// <returns>Readable representation.</returns>
        private static string FormatVrcValue(object value)
        {
            if (value == null) return "(empty)";
            var list = value as IList;
            if (list != null)
            {
                if (list.Count == 0) return "(none)";
                var items = new List<string>();
                foreach (object item in list) items.Add(Convert.ToString(item));
                return string.Join(", ", items.ToArray());
            }

            return VrcDescribe(Convert.ToString(value));
        }

        #endregion

        /// <summary>
        /// Routes the VRChat Avatars metadata and selection verbs. Returns null when another area owns the verb.
        /// </summary>
        /// <param name="verb">Lowercased leading verb.</param>
        /// <param name="command">Raw command line.</param>
        /// <param name="parts">Tokenized command.</param>
        /// <returns>Verb output, or null.</returns>
        private static string DispatchVrcAvatars(string verb, string command, string[] parts)
        {
            if (verb == "vrc-avatars")
            {
                return VrcAvatarsCommand();
            }

            if (verb == "vrc-avatar-select")
            {
                return VrcAvatarSelectCommand(GetCommandRemainder(command, parts[0]));
            }

            if (verb == "vrc-avatar-info")
            {
                return VrcAvatarInfoCommand(GetCommandRemainder(command, parts[0]));
            }

            if (verb == "vrc-avatar-set")
            {
                return VrcAvatarSetCommand(GetCommandRemainder(command, parts[0]));
            }

            if (verb == "vrc-avatar-overrides")
            {
                return VrcAvatarOverridesCommand(GetCommandRemainder(command, parts[0]));
            }

            return null;
        }
    }
}
