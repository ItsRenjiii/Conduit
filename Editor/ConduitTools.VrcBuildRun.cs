/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Runs VRChat SDK builds, local tests, and avatar publishes, reporting every stage to the session
    /// that asked for it across domain reloads.
    /// </summary>
    /// <remarks>
    /// Builds and uploads run asynchronously, can take minutes, and can cross domain reloads (including
    /// platform switches during multi-platform avatar publishes). Every call therefore validates upfront,
    /// answers immediately, and reports stages and the final verdict through the requesting session's inbox.
    /// Every notice carries the SDK's own message rather than paraphrased prose.
    /// </remarks>
    internal static partial class ConduitBridge
    {
        #region Constants

        /// <summary>Marker for a build or upload in flight, surviving domain reloads.</summary>
        private const string VRC_BUILD_SESSION_KEY = "ItsRenji.Conduit.VrcBuild.InFlight";

        /// <summary>SDK type tracking multi-platform build state across platform-switch reloads.</summary>
        private const string VRC_MPB_TYPE = "VRC.SDKBase.Editor.VRCMultiPlatformBuild";

        /// <summary>SDK copyright agreement helper type.</summary>
        private const string VRC_COPYRIGHT_TYPE = "VRC.SDKBase.VRCCopyrightAgreement";

        /// <summary>Maximum number of delayCall retries when re-subscribing after a domain reload.</summary>
        private const int VRC_RELOAD_RESUBSCRIBE_LIMIT = 40;

        /// <summary>
        /// Last upload progress status string queued from the SDK's HTTP worker thread, used to deduplicate
        /// percentage ticks without touching <see cref="SessionState"/> off the main thread.
        /// </summary>
        private static volatile string _lastUploadProgressStatus;

        /// <summary>
        /// Thread-safe queue of main-thread actions drained on <see cref="EditorApplication.update"/>
        /// rather than <see cref="EditorApplication.delayCall"/>, because <c>delayCall</c> stalls while
        /// Unity is unfocused in the background whereas <c>update</c> keeps ticking.
        /// </summary>
        private static readonly ConcurrentQueue<Action> _vrcMainThreadActions = new ConcurrentQueue<Action>();

        #endregion

        #region Domain-reload recovery and main-thread queue

        /// <summary>
        /// Registers the background-safe main-thread drain and re-attaches build/upload event handlers
        /// after a domain reload when a Conduit-initiated build or multi-platform upload is in flight.
        /// </summary>
        [InitializeOnLoadMethod]
        private static void ResumeVrcBuildReportingAfterReload()
        {
            EditorApplication.update -= DrainVrcMainThreadActions;
            EditorApplication.update += DrainVrcMainThreadActions;

            if (ReadVrcFlight() == null) return;
            ScheduleReloadResubscribe(0);
        }

        /// <summary>Queues an action to run on Unity's main thread on the next <c>EditorApplication.update</c> tick.</summary>
        /// <param name="action">Action to execute on the main thread.</param>
        private static void EnqueueVrcMainThreadAction(Action action)
        {
            if (action == null) return;
            _vrcMainThreadActions.Enqueue(action);
        }

        /// <summary>Drains queued VRC build/upload main-thread callbacks even when Unity is unfocused.</summary>
        private static void DrainVrcMainThreadActions()
        {
            while (_vrcMainThreadActions.TryDequeue(out Action action))
            {
                try { action(); }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[Conduit] VRC build callback threw: " + Unwrap(ex));
                }
            }
        }

        /// <summary>Retries builder event re-subscription across editor ticks up to a bounded limit.</summary>
        /// <param name="attempt">Current attempt count.</param>
        private static void ScheduleReloadResubscribe(int attempt)
        {
            if (attempt >= VRC_RELOAD_RESUBSCRIBE_LIMIT) return;

            EnqueueVrcMainThreadAction(() =>
            {
                if (ReadVrcFlight() == null) return;

                Type panelType = FindLoadedType("VRCSdkControlPanel");
                if (panelType == null || ReadStaticUnityObject(panelType, "window") == null)
                {
                    ScheduleReloadResubscribe(attempt + 1);
                    return;
                }

                object builder;
                bool isAvatar;
                string ignoredError;
                if (!TryGetVrcBuilder(panelType, out builder, out isAvatar, out ignoredError))
                {
                    ScheduleReloadResubscribe(attempt + 1);
                    return;
                }

                string subscribeError;
                TrySubscribeVrcBuildEvents(builder, out subscribeError);
            });
        }

        #endregion

        #region Starting builds (Worlds and Avatars)

        /// <summary>
        /// Starts a local VRChat SDK bundle build without launching a client or uploading, reporting
        /// stages and the final verdict to the requesting session.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>sessionId</c> and optional <c>target</c> avatar.</param>
        /// <returns>What was started, or the reason nothing was started.</returns>
        internal static string VrcBuildCommand(ConduitArgs args)
        {
            return StartVrcBuildOrTest(
                "vrc-build",
                "Build",
                "A bundle was built and is the last build on disk, which vrc-test-last can launch.",
                "An avatar bundle was built on disk.",
                args.GetTrimmedString("sessionId"),
                args.GetTrimmedString("target"));
        }

        /// <summary>
        /// Starts a local VRChat SDK build-and-test run, reporting stages and the final verdict to the
        /// requesting session.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>sessionId</c> and optional <c>target</c> avatar.</param>
        /// <returns>What was started, or the reason nothing was started.</returns>
        internal static string VrcBuildTestCommand(ConduitArgs args)
        {
            return StartVrcBuildOrTest(
                "vrc-build-test",
                "BuildAndTest",
                "A bundle was built and a test client was launched or reloaded onto it.",
                "An avatar bundle was built and added to VRChat's local test avatar list.",
                args.GetTrimmedString("sessionId"),
                args.GetTrimmedString("target"));
        }

        /// <summary>
        /// Reopens the last local VRChat world build on disk in a test client without rebuilding, reporting
        /// stages and the final verdict to the requesting session.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>sessionId</c>.</param>
        /// <returns>What was started, or the reason nothing was started.</returns>
        internal static string VrcTestLastCommand(ConduitArgs args)
        {
            return StartVrcBuildOrTest(
                "vrc-test-last",
                "TestLastBuild",
                "The last build on disk was reopened in a test client; nothing was rebuilt.",
                "Not supported on Avatars.",
                args.GetTrimmedString("sessionId"),
                string.Empty);
        }

        /// <summary>
        /// Starts a local build or build-and-test operation on whichever VRChat SDK (Worlds or Avatars)
        /// is active in this project.
        /// </summary>
        /// <param name="operation">Verb name for notices.</param>
        /// <param name="method">Builder method name (Build, BuildAndTest, or TestLastBuild).</param>
        /// <param name="describesWorldResult">Closing description for Worlds projects.</param>
        /// <param name="describesAvatarResult">Closing description for Avatars projects.</param>
        /// <param name="sessionId">Requesting agent session ID.</param>
        /// <param name="targetArg">Optional avatar target path, name, or instance ID.</param>
        /// <returns>What was started, or the reason nothing was started.</returns>
        private static string StartVrcBuildOrTest(
            string operation,
            string method,
            string describesWorldResult,
            string describesAvatarResult,
            string sessionId,
            string targetArg)
        {

            string reachError;
            if (!CanNotifyAgent(sessionId, out reachError))
            {
                return "Refusing to start " + operation + ": " + reachError;
            }

            object builder;
            bool isAvatarBuilder;
            string prepareError;
            if (!TryPrepareVrcBuilder(out builder, out isAvatarBuilder, out prepareError))
            {
                return prepareError;
            }

            string busyError = CheckVrcBuilderIdle(builder);
            if (busyError != null) return busyError;

            if (!isAvatarBuilder)
            {
                return InvokeParameterlessWorldBuild(builder, operation, method, describesWorldResult, sessionId);
            }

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

            MethodInfo entry;
            object[] invokeArgs;
            if (method == "Build")
            {
                object overrides = GetAvatarOverridesObject(targetGo);
                Type overridesListType = overrides == null ? null : overrides.GetType();
                entry = overridesListType != null
                    ? builder.GetType().GetMethod("Build", new[] { typeof(GameObject), overridesListType })
                    : null;
                if (entry != null)
                {
                    invokeArgs = new object[] { targetGo, overrides };
                }
                else
                {
                    entry = builder.GetType().GetMethod("Build", new[] { typeof(GameObject) });
                    invokeArgs = new object[] { targetGo };
                }
            }
            else
            {
                entry = builder.GetType().GetMethod(method, new[] { typeof(GameObject) });
                invokeArgs = new object[] { targetGo };
            }

            if (entry == null)
            {
                return "This SDK's avatar builder has no " + method + "(GameObject); Conduit will not guess at another entry point.";
            }

            string recordError = BeginVrcFlight(
                builder, operation, sessionId, describesAvatarResult, false, false, GetGameObjectPath(targetGo));
            if (recordError != null) return recordError;

            try
            {
                object taskObj = entry.Invoke(builder, invokeArgs);
                ObserveVrcTaskFault(taskObj as Task, builder, operation);
            }
            catch (Exception ex)
            {
                AbortVrcFlight(builder);
                return "The SDK refused to start " + operation + ": " + Unwrap(ex);
            }

            var report = new StringBuilder();
            report.Append(operation).Append(" started for avatar ").Append(GetGameObjectPath(targetGo))
                .Append(" [#").Append(targetGo.GetInstanceID()).Append("]. ")
                .Append("This call is NOT the result; stages and the final verdict will be reported to session ")
                .Append(sessionId).Append('.');
            report.Append(Environment.NewLine)
                .Append("vrc-build-state reads the current state on demand. Nothing is uploaded by this verb.");
            return report.ToString();
        }

        /// <summary>Invokes a parameterless Worlds SDK builder method (Build, BuildAndTest, TestLastBuild).</summary>
        /// <param name="builder">Worlds builder instance.</param>
        /// <param name="operation">Verb name.</param>
        /// <param name="method">Parameterless method name.</param>
        /// <param name="describesResult">Closing notice description.</param>
        /// <param name="sessionId">Target session ID.</param>
        /// <returns>Start confirmation or refusal.</returns>
        private static string InvokeParameterlessWorldBuild(
            object builder, string operation, string method, string describesResult, string sessionId)
        {
            MethodInfo entry = builder.GetType().GetMethod(method, Type.EmptyTypes);
            if (entry == null)
            {
                return "This SDK's world builder has no " + method + "; Conduit will not guess at another "
                    + "entry point for a build.";
            }

            string recordError = BeginVrcFlight(builder, operation, sessionId, describesResult, false, false, string.Empty);
            if (recordError != null) return recordError;

            try
            {
                object taskObj = entry.Invoke(builder, null);
                ObserveVrcTaskFault(taskObj as Task, builder, operation);
            }
            catch (Exception ex)
            {
                AbortVrcFlight(builder);
                return "The SDK refused to start " + operation + ": " + Unwrap(ex);
            }

            var report = new StringBuilder();
            report.Append(operation).Append(" started. This call is NOT the result: a world build runs for ")
                .Append("minutes to over an hour and crosses domain reloads, so it cannot be answered here.");
            report.Append(Environment.NewLine).Append("Stages are reported to session ").Append(sessionId).Append('.');
            report.Append(Environment.NewLine).Append("Stages are reported as the SDK raises them, each ")
                .Append("carrying the SDK's own message. vrc-build-state reads the current state on demand.");
            return report.ToString();
        }

        #endregion

        #region Avatar publish (BuildAndUpload / BuildAndUploadMultiPlatform)

        /// <summary>
        /// Builds and publishes an avatar to VRChat (single-platform or multi-platform), enforcing login,
        /// publish permission, metadata requirements, and the VRChat copyright ownership agreement gate.
        /// </summary>
        /// <param name="args">Typed arguments carrying <c>sessionId</c>, optional <c>target</c> avatar, and optional <c>optionsJson</c>.</param>
        /// <returns>Start confirmation, copyright agreement prompt, or refusal.</returns>
        internal static string VrcBuildPublishCommand(ConduitArgs args)
        {
            string sessionId = args.GetTrimmedString("sessionId");
            string targetArg = args.GetTrimmedString("target");

            bool multiPlatform = false;
            bool useOverrides = true;
            bool copyrightAgreed = false;

            JObject options;
            string optionsError;
            if (!args.TryGetJsonObject("optionsJson", out options, out optionsError))
            {
                return optionsError;
            }

            if (options != null)
            {
                foreach (var prop in options)
                {
                    switch (prop.Key)
                    {
                        case "multiPlatform":
                            if (prop.Value.Type != JTokenType.Boolean)
                                return "optionsJson.multiPlatform must be true or false.";
                            multiPlatform = (bool)prop.Value;
                            break;
                        case "useOverrides":
                            if (prop.Value.Type != JTokenType.Boolean)
                                return "optionsJson.useOverrides must be true or false.";
                            useOverrides = (bool)prop.Value;
                            break;
                        case "copyrightAgreed":
                            if (prop.Value.Type != JTokenType.Boolean)
                                return "optionsJson.copyrightAgreed must be true or false.";
                            copyrightAgreed = (bool)prop.Value;
                            break;
                        default:
                            return "Unknown option '" + prop.Key
                                + "' in optionsJson. Accepted: multiPlatform, useOverrides, copyrightAgreed.";
                    }
                }
            }

            string reachError;
            if (!CanNotifyAgent(sessionId, out reachError))
            {
                return "Refusing to start vrc-build-publish: " + reachError;
            }

            // Verify VRChat login and avatar publish permission upfront.
            string authError = CheckAvatarPublishAccountPermission();
            if (authError != null) return authError;

            object builder;
            bool isAvatarBuilder;
            string prepareError;
            if (!TryPrepareVrcBuilder(out builder, out isAvatarBuilder, out prepareError))
            {
                return prepareError;
            }

            if (!isAvatarBuilder)
            {
                return "vrc-build-publish is currently implemented for VRChat Avatars projects only.";
            }

            string busyError = CheckVrcBuilderIdle(builder);
            if (busyError != null) return busyError;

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

            Type pmType = FindLoadedType(VRC_PIPELINE_MANAGER_TYPE);
            if (pmType == null || targetGo.GetComponent(pmType) == null)
            {
                return "Refusing to publish: " + GetGameObjectPath(targetGo)
                    + " has no PipelineManager component.";
            }

            string blueprintId = ReadAvatarBlueprintId(targetGo);
            bool isNewAvatar = string.IsNullOrWhiteSpace(blueprintId);

            object avatarStruct;
            string thumbnailPath;
            string buildStructError;
            if (!TryAssembleVrcAvatarStruct(
                builder, targetGo, blueprintId, out avatarStruct, out thumbnailPath, out buildStructError))
            {
                return buildStructError;
            }

            string avatarName = Convert.ToString(ReadMemberValue(avatarStruct, avatarStruct.GetType(), "Name")) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(avatarName))
            {
                return isNewAvatar
                    ? "Refusing to publish a new avatar without a name. Set one with vrc-avatar-set first."
                    : "Refusing to publish: avatar name is empty (the SDK panel may still be loading remote "
                        + "data for " + blueprintId + "). Wait a moment or set a name with vrc-avatar-set.";
            }

            object pendingObj = ReadMemberValue(avatarStruct, avatarStruct.GetType(), "PendingUpload");
            bool isPendingUpload = pendingObj is bool && (bool)pendingObj;
            string remoteThumbUrl = Convert.ToString(ReadMemberValue(avatarStruct, avatarStruct.GetType(), "ThumbnailImageUrl")) ?? string.Empty;
            bool needsLocalThumbnail = isNewAvatar || isPendingUpload || string.IsNullOrWhiteSpace(remoteThumbUrl);
            if (needsLocalThumbnail && (string.IsNullOrWhiteSpace(thumbnailPath) || !File.Exists(thumbnailPath)))
            {
                return "Refusing to publish: this avatar needs a thumbnail before building (no uploaded "
                    + "thumbnail exists yet). Either use Capture In Scene / Select Image in the VRChat SDK "
                    + "Control Panel, or set thumbnailPath via vrc-avatar-set.";
            }

            // Copyright ownership agreement gate: never silently accept without explicit user approval.
            bool alreadyAgreedInSession = !isNewAvatar && HasSessionCopyrightAgreement(blueprintId);
            if (!alreadyAgreedInSession && !copyrightAgreed)
            {
                string agreementText = ReadVrcCopyrightAgreementText();
                return "Copyright ownership agreement required before publishing " + GetGameObjectPath(targetGo)
                    + (isNewAvatar ? " (new avatar)." : " (" + blueprintId + ").")
                    + Environment.NewLine
                    + "Surface this VRChat agreement to the user first:" + Environment.NewLine
                    + "\"" + agreementText + "\"" + Environment.NewLine
                    + "Only after the user explicitly confirms, re-run vrc-build-publish with "
                    + "{\"copyrightAgreed\": true}. Nothing was built or uploaded.";
            }

            if (multiPlatform)
            {
                string mpbError = SyncBuilderSelectedTargetsFromSession(builder);
                if (mpbError != null) return mpbError;
            }

            object overridesObj = useOverrides ? GetAvatarOverridesObject(targetGo) : null;

            string methodName = multiPlatform ? "BuildAndUploadMultiPlatform" : "BuildAndUpload";
            MethodInfo publishMethod = FindAvatarPublishMethod(builder.GetType(), methodName, avatarStruct.GetType(), overridesObj);
            if (publishMethod == null)
            {
                return "This SDK's avatar builder has no matching " + methodName + " overload.";
            }

            string describesResult = multiPlatform
                ? "Multi-platform avatar build and upload finished."
                : "Avatar bundle was built and uploaded to VRChat.";

            string recordError = BeginVrcFlight(
                builder, "vrc-build-publish", sessionId, describesResult, true, multiPlatform, GetGameObjectPath(targetGo));
            if (recordError != null) return recordError;

            // If copyrightAgreed was explicitly passed for an existing avatar not yet agreed this session,
            // call VRCCopyrightAgreement.Agree(blueprintId) asynchronously before starting BuildAndUpload
            // so the SDK's CheckCopyrightAgreement sees consent and does not pop a modal.
            if (!alreadyAgreedInSession && copyrightAgreed && !isNewAvatar)
            {
                string agreeDispatchError = AgreeCopyrightThenInvokePublish(
                    blueprintId, builder, publishMethod, targetGo, overridesObj, avatarStruct, thumbnailPath);
                if (agreeDispatchError != null)
                {
                    AbortVrcFlight(builder);
                    return agreeDispatchError;
                }
            }
            else
            {
                string invokeError = InvokeAvatarPublishMethod(
                    builder, publishMethod, targetGo, overridesObj, avatarStruct, thumbnailPath);
                if (invokeError != null)
                {
                    AbortVrcFlight(builder);
                    return invokeError;
                }

                if (isNewAvatar && copyrightAgreed)
                {
                    StartNewAvatarCopyrightModalWatcher();
                }
            }

            var report = new StringBuilder();
            report.Append("vrc-build-publish started (").Append(multiPlatform ? "multi-platform" : "single-platform")
                .Append(") for avatar ").Append(GetGameObjectPath(targetGo))
                .Append(" [#").Append(targetGo.GetInstanceID()).Append("].");
            report.Append(Environment.NewLine)
                .Append("This call is NOT the result; build stages, upload progress, and the final verdict ")
                .Append("will be reported to session ").Append(sessionId).Append('.');
            return report.ToString();
        }

        /// <summary>Checks VRChat account login and avatar publishing permission.</summary>
        /// <returns>Null when allowed, or a refusal string.</returns>
        private static string CheckAvatarPublishAccountPermission()
        {
            Type apiUserType = FindLoadedType("VRC.Core.APIUser");
            if (apiUserType == null)
            {
                return "VRC.Core.APIUser was not found; the VRChat Base SDK is not loaded.";
            }

            object currentUser = ReadStaticMember(apiUserType, "CurrentUser");
            if (currentUser == null)
            {
                return "Refusing to publish: no VRChat user is logged in. Sign in via the VRChat SDK Control Panel first.";
            }

            object canPublish = ReadMemberValue(currentUser, currentUser.GetType(), "canPublishAvatars");
            if (!(canPublish is bool && (bool)canPublish))
            {
                return "Refusing to publish: the logged-in VRChat account does not have avatar publishing permissions (canPublishAvatars is false).";
            }

            return null;
        }

        /// <summary>Reads <c>VRCCopyrightAgreement.AgreementText</c> from the loaded Base SDK.</summary>
        /// <returns>The SDK's exact copyright agreement prose.</returns>
        private static string ReadVrcCopyrightAgreementText()
        {
            Type type = FindLoadedType(VRC_COPYRIGHT_TYPE);
            if (type != null)
            {
                var text = ReadStaticMember(type, "AgreementText") as string;
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }

            return "By clicking OK, I certify that I have the necessary rights to upload this content and that it will not infringe on any third-party legal or intellectual property rights.";
        }

        /// <summary>
        /// Assembles a <c>VRCAvatar</c> struct from the live panel's loaded data (when present for this
        /// existing blueprintId) overlaid with any values stored in <c>AvatarBuilderSessionState</c>.
        /// </summary>
        /// <param name="builder">Live avatar builder.</param>
        /// <param name="targetGo">Target avatar GameObject.</param>
        /// <param name="blueprintId">Target avatar's blueprint ID, or empty for a new avatar.</param>
        /// <param name="avatarStruct">Receives the boxed <c>VRCAvatar</c> struct.</param>
        /// <param name="thumbnailPath">Receives the local thumbnail file path, or null.</param>
        /// <param name="error">Receives any error preventing assembly.</param>
        /// <returns>True when assembled.</returns>
        private static bool TryAssembleVrcAvatarStruct(
            object builder,
            GameObject targetGo,
            string blueprintId,
            out object avatarStruct,
            out string thumbnailPath,
            out string error)
        {
            avatarStruct = null;
            thumbnailPath = null;
            error = null;

            Type avatarType = FindLoadedType("VRC.SDKBase.Editor.Api.VRCAvatar");
            if (avatarType == null)
            {
                error = "VRCAvatar type was not found in the loaded VRChat SDK.";
                return false;
            }

            Type state = FindLoadedType(VRC_AVATAR_STATE_TYPE);
            object panelData = TryReadPanelAvatarData(builder, targetGo, blueprintId);
            avatarStruct = panelData != null ? panelData : Activator.CreateInstance(avatarType);

            if (!string.IsNullOrWhiteSpace(blueprintId))
            {
                SetBoxedProperty(avatarStruct, avatarType, "ID", blueprintId);
            }

            if (state != null)
            {
                string sName = ReadStaticMember(state, "AvatarName") as string;
                string sDesc = ReadStaticMember(state, "AvatarDesc") as string;
                string sVis = ReadStaticMember(state, "AvatarReleaseStatus") as string;
                string sThumb = ReadStaticMember(state, "AvatarThumbPath") as string;
                string sPrimary = ReadStaticMember(state, "AvatarPrimaryStyle") as string;
                string sSecondary = ReadStaticMember(state, "AvatarSecondaryStyle") as string;
                List<string> sTags = VrcReadAvatarSessionTags(state);

                if (!string.IsNullOrWhiteSpace(sName) || panelData == null)
                    SetBoxedProperty(avatarStruct, avatarType, "Name", sName ?? string.Empty);
                if (!string.IsNullOrEmpty(sDesc) || panelData == null)
                    SetBoxedProperty(avatarStruct, avatarType, "Description", sDesc ?? string.Empty);
                if (!string.IsNullOrWhiteSpace(sVis) || panelData == null)
                    SetBoxedProperty(avatarStruct, avatarType, "ReleaseStatus", string.IsNullOrWhiteSpace(sVis) ? "private" : sVis);
                if (sTags.Count > 0 || panelData == null)
                    SetBoxedProperty(avatarStruct, avatarType, "Tags", sTags);

                if (!string.IsNullOrWhiteSpace(sThumb))
                {
                    thumbnailPath = sThumb;
                }

                // Resolve style names to IDs if the panel's StyleField map is loaded.
                if (!string.IsNullOrWhiteSpace(sPrimary) || !string.IsNullOrWhiteSpace(sSecondary))
                {
                    Type stylesType = avatarType.GetNestedType("AvatarStyles", BindingFlags.Public);
                    if (stylesType != null)
                    {
                        object styles = Activator.CreateInstance(stylesType);
                        string resolvedPrimary = ResolveAvatarStyleId(builder, "_primaryStyleField", sPrimary);
                        string resolvedSecondary = ResolveAvatarStyleId(builder, "_secondaryStyleField", sSecondary);
                        SetBoxedProperty(styles, stylesType, "Primary", resolvedPrimary);
                        SetBoxedProperty(styles, stylesType, "Secondary", resolvedSecondary);
                        SetBoxedProperty(avatarStruct, avatarType, "Styles", styles);
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(thumbnailPath) && builder != null)
            {
                var panelThumb = ReadMemberValue(builder, builder.GetType(), "_newThumbnailImagePath") as string;
                if (!string.IsNullOrWhiteSpace(panelThumb)) thumbnailPath = panelThumb;
            }

            // Ensure Tags is never null so ContentInfoEqual does not throw NullReferenceException.
            if (ReadMemberValue(avatarStruct, avatarType, "Tags") == null)
            {
                SetBoxedProperty(avatarStruct, avatarType, "Tags", new List<string>());
            }

            return true;
        }

        /// <summary>Resolves a style display name to its VRChat style ID using the panel's StyleField when available.</summary>
        /// <param name="builder">Live avatar builder.</param>
        /// <param name="fieldName">Private StyleField name on the builder.</param>
        /// <param name="styleNameOrId">Style name or ID.</param>
        /// <returns>Resolved style ID, or the original value when no map is loaded.</returns>
        private static string ResolveAvatarStyleId(object builder, string fieldName, string styleNameOrId)
        {
            if (string.IsNullOrWhiteSpace(styleNameOrId)) return null;
            if (builder == null) return styleNameOrId;

            object styleField = ReadMemberValue(builder, builder.GetType(), fieldName);
            if (styleField == null) return styleNameOrId;

            MethodInfo getId = styleField.GetType().GetMethod("GetStyleId", new[] { typeof(string) });
            if (getId == null) return styleNameOrId;

            var resolved = getId.Invoke(styleField, new object[] { styleNameOrId }) as string;
            return string.IsNullOrWhiteSpace(resolved) ? styleNameOrId : resolved;
        }

        /// <summary>Sets a property on a boxed struct or class instance.</summary>
        /// <param name="boxed">Boxed target instance.</param>
        /// <param name="type">Instance type.</param>
        /// <param name="propertyName">Property name.</param>
        /// <param name="value">Value to assign.</param>
        private static void SetBoxedProperty(object boxed, Type type, string propertyName, object value)
        {
            PropertyInfo prop = type.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (prop != null && prop.CanWrite) prop.SetValue(boxed, value);
        }

        /// <summary>
        /// Syncs the builder's <c>_selectedBuildTargets</c> from <c>AvatarBuilderSessionState.AvatarPlatforms</c>
        /// before starting a multi-platform publish.
        /// </summary>
        /// <param name="builder">Live avatar builder.</param>
        /// <returns>Null on success, or a refusal when fewer than one platform is configured.</returns>
        private static string SyncBuilderSelectedTargetsFromSession(object builder)
        {
            Type state = FindLoadedType(VRC_AVATAR_STATE_TYPE);
            var platforms = state == null ? null : ReadStaticMember(state, "AvatarPlatforms") as List<BuildTarget>;
            if (platforms == null || platforms.Count == 0)
            {
                return "Refusing multi-platform publish: no platforms are configured in AvatarBuilderSessionState.AvatarPlatforms. "
                    + "Set platforms first with vrc-avatar-set ({\"platforms\": [\"Windows\", \"Android\"]}).";
            }

            FieldInfo field = builder.GetType().GetField(
                "_selectedBuildTargets", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null)
            {
                return "This SDK's avatar builder has no _selectedBuildTargets field; cannot configure multi-platform targets.";
            }

            field.SetValue(builder, new List<BuildTarget>(platforms));
            return null;
        }

        /// <summary>Finds the matching <c>BuildAndUpload</c> or <c>BuildAndUploadMultiPlatform</c> overload.</summary>
        /// <param name="builderType">Resolved builder type.</param>
        /// <param name="methodName">Method name.</param>
        /// <param name="avatarType">Resolved <c>VRCAvatar</c> type.</param>
        /// <param name="overridesObj">Overrides list, or null.</param>
        /// <returns>Matched <see cref="MethodInfo"/>, or null.</returns>
        private static MethodInfo FindAvatarPublishMethod(
            Type builderType, string methodName, Type avatarType, object overridesObj)
        {
            if (overridesObj != null)
            {
                MethodInfo withOverrides = builderType.GetMethod(
                    methodName,
                    new[] { typeof(GameObject), overridesObj.GetType(), avatarType, typeof(string), typeof(CancellationToken) });
                if (withOverrides != null) return withOverrides;
            }

            return builderType.GetMethod(
                methodName,
                new[] { typeof(GameObject), avatarType, typeof(string), typeof(CancellationToken) });
        }

        /// <summary>
        /// Calls <c>VRCCopyrightAgreement.Agree(blueprintId)</c> asynchronously and then invokes the publish
        /// method on the Unity main thread once agreement succeeds.
        /// </summary>
        /// <param name="blueprintId">Existing avatar blueprint ID.</param>
        /// <param name="builder">Live avatar builder.</param>
        /// <param name="publishMethod">Resolved publish method.</param>
        /// <param name="targetGo">Target avatar GameObject.</param>
        /// <param name="overridesObj">Optional per-platform overrides.</param>
        /// <param name="avatarStruct">Boxed <c>VRCAvatar</c>.</param>
        /// <param name="thumbnailPath">Optional thumbnail path.</param>
        /// <returns>Null if dispatched, or an immediate error string.</returns>
        private static string AgreeCopyrightThenInvokePublish(
            string blueprintId,
            object builder,
            MethodInfo publishMethod,
            GameObject targetGo,
            object overridesObj,
            object avatarStruct,
            string thumbnailPath)
        {
            Type copyrightType = FindLoadedType(VRC_COPYRIGHT_TYPE);
            MethodInfo agreeMethod = copyrightType == null
                ? null
                : copyrightType.GetMethod("Agree", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (agreeMethod == null)
            {
                return "VRCCopyrightAgreement.Agree was not found in this SDK version.";
            }

            Task<bool> agreeTask;
            try
            {
                agreeTask = agreeMethod.Invoke(null, new object[] { blueprintId }) as Task<bool>;
            }
            catch (Exception ex)
            {
                return "Failed to submit copyright ownership agreement: " + Unwrap(ex);
            }

            if (agreeTask == null)
            {
                return "VRCCopyrightAgreement.Agree did not return a Task<bool>.";
            }

            agreeTask.ContinueWith(completed =>
            {
                EnqueueVrcMainThreadAction(() =>
                {
                    JObject flight = ReadVrcFlight();
                    if (flight == null) return;

                    if (completed.IsFaulted || !completed.Result)
                    {
                        string reason = completed.IsFaulted && completed.Exception != null
                            ? Unwrap(completed.Exception.GetBaseException())
                            : "VRChat API refused copyright ownership consent for " + blueprintId + ".";
                        FinishVrcBuild(flight, "upload failed", "FAILED: " + reason, false);
                        return;
                    }

                    string invokeError = InvokeAvatarPublishMethod(
                        builder, publishMethod, targetGo, overridesObj, avatarStruct, thumbnailPath);
                    if (invokeError != null)
                    {
                        FinishVrcBuild(flight, "upload failed", "FAILED: " + invokeError, false);
                    }
                });
            }, TaskScheduler.Default);

            return null;
        }

        /// <summary>
        /// Watches the open VRChat SDK Control Panel for up to 30 seconds after starting a brand-new avatar
        /// publish with <c>copyrightAgreed: true</c>, and submits the SDK's copyright modal automatically
        /// once VRChat reserves the new blueprint ID and opens it.
        /// </summary>
        private static void StartNewAvatarCopyrightModalWatcher()
        {
            double deadline = EditorApplication.timeSinceStartup + 30.0;
            EditorApplication.CallbackFunction tick = null;
            tick = () =>
            {
                if (ReadVrcFlight() == null || EditorApplication.timeSinceStartup > deadline)
                {
                    EditorApplication.update -= tick;
                    return;
                }

                Type panelType = FindLoadedType("VRCSdkControlPanel");
                var panelWindow = panelType == null ? null : ReadStaticUnityObject(panelType, "window") as EditorWindow;
                if (panelWindow == null || panelWindow.rootVisualElement == null) return;

                Button okButton = FindOpenCopyrightModalOkButton(panelWindow.rootVisualElement);
                if (okButton == null) return;

                EditorApplication.update -= tick;
                using (var submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = okButton;
                    okButton.SendEvent(submit);
                }
            };

            EditorApplication.update += tick;
        }

        /// <summary>
        /// Searches a UI Toolkit hierarchy (shadow DOM included) for an open VRChat SDK copyright modal's OK button.
        /// </summary>
        /// <param name="root">Root visual element to search.</param>
        /// <returns>The OK <see cref="Button"/> if an open copyright modal is present, else null.</returns>
        private static Button FindOpenCopyrightModalOkButton(VisualElement root)
        {
            if (root == null) return null;

            if (root.GetType().Name == "Modal")
            {
                object isOpen = ReadMemberValue(root, root.GetType(), "IsOpen");
                if (isOpen is bool && (bool)isOpen)
                {
                    var titleLabel = ReadMemberValue(root, root.GetType(), "_title") as Label;
                    if (titleLabel != null && string.Equals(
                        titleLabel.text, "Copyright ownership agreement", StringComparison.OrdinalIgnoreCase))
                    {
                        return ReadMemberValue(root, root.GetType(), "_actionButton") as Button;
                    }
                }
            }

            int count = root.hierarchy.childCount;
            for (int i = 0; i < count; i++)
            {
                Button found = FindOpenCopyrightModalOkButton(root.hierarchy[i]);
                if (found != null) return found;
            }

            return null;
        }

        /// <summary>Invokes the resolved avatar publish method and attaches a task-fault observer.</summary>
        /// <param name="builder">Live avatar builder.</param>
        /// <param name="publishMethod">Resolved publish method.</param>
        /// <param name="targetGo">Target avatar GameObject.</param>
        /// <param name="overridesObj">Optional per-platform overrides.</param>
        /// <param name="avatarStruct">Boxed <c>VRCAvatar</c>.</param>
        /// <param name="thumbnailPath">Optional thumbnail path.</param>
        /// <returns>Null on successful dispatch, or an error string.</returns>
        private static string InvokeAvatarPublishMethod(
            object builder,
            MethodInfo publishMethod,
            GameObject targetGo,
            object overridesObj,
            object avatarStruct,
            string thumbnailPath)
        {
            ParameterInfo[] parameters = publishMethod.GetParameters();
            object[] args = parameters.Length == 5
                ? new object[] { targetGo, overridesObj, avatarStruct, thumbnailPath, default(CancellationToken) }
                : new object[] { targetGo, avatarStruct, thumbnailPath, default(CancellationToken) };

            try
            {
                bool hookedPanelUi = TryToggleAvatarPanelCallbacks(builder, true);
                object taskObj = publishMethod.Invoke(builder, args);
                ObserveVrcTaskCompletion(taskObj as Task, builder, "vrc-build-publish", hookedPanelUi);
                return null;
            }
            catch (Exception ex)
            {
                TryToggleAvatarPanelCallbacks(builder, false);
                return "The SDK refused to start vrc-build-publish: " + Unwrap(ex);
            }
        }

        /// <summary>
        /// Subscribes or unsubscribes the Avatar Builder panel's own progress bar and UI lock callbacks
        /// when the Builder tab UI is mounted (<c>_builderProgress</c> and <c>_thumbnail</c> non-null).
        /// </summary>
        /// <param name="builder">Live avatar builder.</param>
        /// <param name="subscribe">True to subscribe, false to unsubscribe.</param>
        /// <returns>True when the panel callbacks were toggled.</returns>
        private static bool TryToggleAvatarPanelCallbacks(object builder, bool subscribe)
        {
            if (builder == null) return false;
            Type builderType = builder.GetType();
            if (ReadMemberValue(builder, builderType, "_builderProgress") == null
                || ReadMemberValue(builder, builderType, "_thumbnail") == null)
            {
                return false;
            }

            string methodName = subscribe
                ? "SubscribePanelToBuildCallbacks"
                : "UnsubscribePanelFromBuildCallbacks";
            MethodInfo method = builderType.GetMethod(
                methodName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (method == null) return false;

            ParameterInfo[] parameters = method.GetParameters();
            var args = new object[parameters.Length];
            try
            {
                method.Invoke(builder, args);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Observes an async SDK <see cref="Task"/> so panel callbacks are always unsubscribed on completion
        /// and any exception thrown before an SDK error event fires is reported cleanly on the main thread.
        /// </summary>
        /// <param name="task">Task returned by the SDK builder, or null.</param>
        /// <param name="builder">Builder instance for cleanup.</param>
        /// <param name="operation">Operation name for notices.</param>
        /// <param name="hookedPanelUi">Whether panel UI callbacks were subscribed before invoking.</param>
        private static void ObserveVrcTaskCompletion(
            Task task, object builder, string operation, bool hookedPanelUi)
        {
            if (task == null) return;

            task.ContinueWith(completed =>
            {
                string faultReason = completed.IsFaulted && completed.Exception != null
                    ? Unwrap(completed.Exception.GetBaseException())
                    : null;

                EnqueueVrcMainThreadAction(() =>
                {
                    if (hookedPanelUi)
                    {
                        TryToggleAvatarPanelCallbacks(builder, false);
                    }

                    if (faultReason == null) return;

                    JObject flight = ReadVrcFlight();
                    if (flight == null) return;

                    UnsubscribeVrcBuildEvents(builder);
                    FinishVrcBuild(
                        flight,
                        "build failed",
                        "FAILED: " + operation + " threw " + faultReason,
                        false);
                });
            }, TaskScheduler.Default);
        }

        /// <summary>
        /// Observes an async SDK <see cref="Task"/> so exceptions thrown before an SDK error event fires
        /// are still reported cleanly to the requesting session on the main thread.
        /// </summary>
        /// <param name="task">Task returned by the SDK builder, or null.</param>
        /// <param name="builder">Builder instance for cleanup.</param>
        /// <param name="operation">Operation name for notices.</param>
        private static void ObserveVrcTaskFault(Task task, object builder, string operation)
        {
            if (task == null) return;

            task.ContinueWith(completed =>
            {
                if (!completed.IsFaulted || completed.Exception == null) return;
                string reason = Unwrap(completed.Exception.GetBaseException());

                EnqueueVrcMainThreadAction(() =>
                {
                    JObject flight = ReadVrcFlight();
                    if (flight == null) return;

                    UnsubscribeVrcBuildEvents(builder);
                    FinishVrcBuild(
                        flight,
                        "build failed",
                        "FAILED: " + operation + " threw " + reason,
                        false);
                });
            }, TaskScheduler.Default);
        }

        #endregion

        #region Flight lifecycle and builder resolution

        /// <summary>Checks whether the SDK builder or Conduit already has an active build or upload.</summary>
        /// <param name="builder">Live builder instance.</param>
        /// <returns>Null when idle, or a refusal explaining what is already running.</returns>
        private static string CheckVrcBuilderIdle(object builder)
        {
            Type builderType = builder.GetType();
            object buildState = ReadMemberValue(builder, builderType, "BuildState");
            if (buildState != null && string.Equals(Convert.ToString(buildState), "Building", StringComparison.Ordinal))
            {
                return "A build is already running. Wait for it to finish rather than starting a second.";
            }

            object uploadState = ReadMemberValue(builder, builderType, "UploadState");
            if (uploadState != null && string.Equals(Convert.ToString(uploadState), "Uploading", StringComparison.Ordinal))
            {
                return "An upload is already running. Wait for it to finish or cancel it with vrc-build-cancel.";
            }

            if (!string.IsNullOrEmpty(SessionState.GetString(VRC_BUILD_SESSION_KEY, string.Empty)))
            {
                return "Conduit is still reporting a previous build. vrc-build-state reads what the SDK "
                    + "currently reports.";
            }

            return null;
        }

        /// <summary>Records the in-flight build marker and subscribes to SDK events before starting.</summary>
        /// <param name="builder">Live builder instance.</param>
        /// <param name="operation">Verb name.</param>
        /// <param name="sessionId">Requesting session ID.</param>
        /// <param name="describesResult">Closing notice description.</param>
        /// <param name="expectUpload">True for publish operations where upload follows build.</param>
        /// <param name="multiPlatform">True for multi-platform publish chains.</param>
        /// <param name="targetLabel">Optional avatar path label.</param>
        /// <returns>Null on success, or a refusal string.</returns>
        private static string BeginVrcFlight(
            object builder,
            string operation,
            string sessionId,
            string describesResult,
            bool expectUpload,
            bool multiPlatform,
            string targetLabel)
        {
            var context = _commandContext;
            string jobId = context == null ? string.Empty : (context.JobId ?? string.Empty);

            SessionState.SetString(VRC_BUILD_SESSION_KEY, new JObject
            {
                ["operation"] = operation,
                ["sessionId"] = sessionId,
                ["jobId"] = jobId,
                ["startedUtc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ["describesResult"] = describesResult,
                ["lastStage"] = string.Empty,
                ["expectUpload"] = expectUpload,
                ["multiPlatform"] = multiPlatform,
                ["target"] = targetLabel ?? string.Empty,
            }.ToString(Formatting.None));

            string subscribeError;
            if (!TrySubscribeVrcBuildEvents(builder, out subscribeError))
            {
                SessionState.EraseString(VRC_BUILD_SESSION_KEY);
                return "Refusing to start: " + subscribeError + " Without those events nothing would report "
                    + "what the build did.";
            }

            return null;
        }

        /// <summary>Cleans up event handlers and clears the in-flight marker after a failed start.</summary>
        /// <param name="builder">Live builder instance.</param>
        private static void AbortVrcFlight(object builder)
        {
            UnsubscribeVrcBuildEvents(builder);
            SessionState.EraseString(VRC_BUILD_SESSION_KEY);
        }

        /// <summary>
        /// Resolves whichever SDK builder (Avatars or Worlds) is active, surfacing the Control Panel when closed.
        /// </summary>
        /// <param name="builder">Receives the live builder.</param>
        /// <param name="isAvatarBuilder">True when an Avatars builder was resolved.</param>
        /// <param name="error">Receives why no builder is available.</param>
        /// <returns>True when a builder was obtained.</returns>
        private static bool TryPrepareVrcBuilder(out object builder, out bool isAvatarBuilder, out string error)
        {
            builder = null;
            isAvatarBuilder = false;

            Type panelType;
            UnityEngine.Object panel;
            if (!TryEnsureVrcPanel(out panelType, out panel, out error))
            {
                return false;
            }

            return TryGetVrcBuilder(panelType, out builder, out isAvatarBuilder, out error);
        }

        #endregion

        #region Stage reporting

        /// <summary>
        /// Subscribes to the SDK's build and upload events.
        /// </summary>
        /// <param name="builder">Builder to subscribe to.</param>
        /// <param name="error">Receives which required events could not be reached.</param>
        /// <returns>True when the required outcome events were subscribed.</returns>
        private static bool TrySubscribeVrcBuildEvents(object builder, out string error)
        {
            error = null;

            if (!TryHookVrcEvent(builder, "OnSdkBuildSuccess", "VrcBuildSucceeded")
                || !TryHookVrcEvent(builder, "OnSdkBuildError", "VrcBuildFailed"))
            {
                error = "this SDK does not publish OnSdkBuildSuccess and OnSdkBuildError as expected.";
                return false;
            }

            TryHookVrcEvent(builder, "OnSdkBuildProgress", "VrcBuildProgressed");
            TryHookVrcEvent(builder, "OnSdkUploadStart", "VrcUploadStarted");
            TryHookVrcEvent(builder, "OnSdkUploadProgress", "VrcUploadProgressed");
            TryHookVrcEvent(builder, "OnSdkUploadSuccess", "VrcUploadSucceeded");
            TryHookVrcEvent(builder, "OnSdkUploadError", "VrcUploadFailed");
            return true;
        }

        /// <summary>Attaches one named static handler to one named event on the builder.</summary>
        /// <param name="builder">Object publishing the event.</param>
        /// <param name="eventName">Event name.</param>
        /// <param name="handlerName">Private static handler name in <see cref="ConduitBridge"/>.</param>
        /// <returns>True when attached.</returns>
        private static bool TryHookVrcEvent(object builder, string eventName, string handlerName)
        {
            try
            {
                EventInfo info = builder.GetType().GetEvent(eventName);
                if (info == null) return false;

                MethodInfo handler = typeof(ConduitBridge).GetMethod(
                    handlerName, BindingFlags.Static | BindingFlags.NonPublic);
                if (handler == null) return false;

                Delegate typed = Delegate.CreateDelegate(info.EventHandlerType, handler, false);
                if (typed == null) return false;

                info.RemoveEventHandler(builder, typed);
                info.AddEventHandler(builder, typed);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Detaches all subscribed build and upload handlers from the builder.</summary>
        /// <param name="builder">Object publishing the events.</param>
        private static void UnsubscribeVrcBuildEvents(object builder)
        {
            if (builder == null) return;

            foreach (string pair in new[]
            {
                "OnSdkBuildSuccess|VrcBuildSucceeded", "OnSdkBuildError|VrcBuildFailed",
                "OnSdkBuildProgress|VrcBuildProgressed", "OnSdkUploadStart|VrcUploadStarted",
                "OnSdkUploadProgress|VrcUploadProgressed", "OnSdkUploadSuccess|VrcUploadSucceeded",
                "OnSdkUploadError|VrcUploadFailed",
            })
            {
                string[] parts = pair.Split('|');
                try
                {
                    EventInfo info = builder.GetType().GetEvent(parts[0]);
                    MethodInfo handler = typeof(ConduitBridge).GetMethod(
                        parts[1], BindingFlags.Static | BindingFlags.NonPublic);
                    if (info == null || handler == null) continue;

                    Delegate typed = Delegate.CreateDelegate(info.EventHandlerType, handler, false);
                    if (typed != null) info.RemoveEventHandler(builder, typed);
                }
                catch (Exception)
                {
                    // Clearing VRC_BUILD_SESSION_KEY guarantees any leftover handler is a no-op.
                }
            }
        }

        /// <summary>Reports a changed build stage string.</summary>
        /// <param name="sender">Builder raising the event.</param>
        /// <param name="stage">SDK stage message.</param>
        private static void VrcBuildProgressed(object sender, string stage)
        {
            JObject flight = ReadVrcFlight();
            if (flight == null) return;

            string text = stage ?? string.Empty;
            if (string.Equals((string)flight["lastStage"], text, StringComparison.Ordinal)) return;

            flight["lastStage"] = text;
            SessionState.SetString(VRC_BUILD_SESSION_KEY, flight.ToString(Formatting.None));

            SendVrcNotice(flight, "build stage", "Stage: " + OneLine(text) + Environment.NewLine
                + "This is progress, not an outcome.");
        }

        /// <summary>Reports build completion; finishes the flight unless an upload follows.</summary>
        /// <param name="sender">Builder raising the event.</param>
        /// <param name="message">SDK success message or output bundle path.</param>
        private static void VrcBuildSucceeded(object sender, string message)
        {
            JObject flight = ReadVrcFlight();
            if (flight == null) return;

            bool expectUpload = flight["expectUpload"] != null && (bool)flight["expectUpload"];
            if (expectUpload)
            {
                flight["lastStage"] = "Build succeeded; starting upload";
                SessionState.SetString(VRC_BUILD_SESSION_KEY, flight.ToString(Formatting.None));

                SendVrcNotice(flight, "build stage",
                    "Build stage passed (" + OneLine(message) + "). Starting upload to VRChat...");
                return;
            }

            var body = new StringBuilder();
            body.Append("PASSED: ").Append((string)flight["operation"]).Append(" finished.");
            body.Append(Environment.NewLine).Append("The SDK reported: ").Append(OneLine(message));
            body.Append(Environment.NewLine).Append((string)flight["describesResult"]);
            body.Append(Environment.NewLine).Append("Nothing was uploaded by this operation.");

            FinishVrcBuild(flight, "build passed", body.ToString(), true);
        }

        /// <summary>Reports a failed build and terminates the flight.</summary>
        /// <param name="sender">Builder raising the event.</param>
        /// <param name="message">SDK error message.</param>
        private static void VrcBuildFailed(object sender, string message)
        {
            JObject flight = ReadVrcFlight();
            if (flight == null) return;

            var body = new StringBuilder();
            body.Append("FAILED: ").Append((string)flight["operation"]).Append(" did not finish.");
            body.Append(Environment.NewLine).Append("The SDK reported: ").Append(OneLine(message));

            var stage = (string)flight["lastStage"] ?? string.Empty;
            body.Append(Environment.NewLine).Append(stage.Length == 0
                ? "It failed before reporting any stage, so the fault is in validation or setup."
                : "The last stage it reached was: " + stage);
            body.Append(Environment.NewLine).Append("Run vrc-validate for the SDK's own validation report.");

            FinishVrcBuild(flight, "build failed", body.ToString(), false);
        }

        /// <summary>Reports that upload has begun (marshalled safely to Unity's main thread).</summary>
        /// <param name="sender">Builder raising the event.</param>
        /// <param name="args">Event arguments.</param>
        private static void VrcUploadStarted(object sender, EventArgs args)
        {
            _lastUploadProgressStatus = string.Empty;
            EnqueueVrcMainThreadAction(() =>
            {
                JObject flight = ReadVrcFlight();
                if (flight == null) return;

                flight["lastStage"] = "Uploading";
                SessionState.SetString(VRC_BUILD_SESSION_KEY, flight.ToString(Formatting.None));
                SendVrcNotice(flight, "upload stage", "Upload started.");
            });
        }

        /// <summary>
        /// Reports changed upload status labels without spamming every percentage tick.
        /// <para>
        /// VRChat's <c>VRCApi.UploadFile</c> invokes progress callbacks on HTTP worker threads, so this
        /// handler never touches <see cref="SessionState"/> or any Unity API directly and marshals to the
        /// main thread via <see cref="EnqueueVrcMainThreadAction"/> (drained on <c>EditorApplication.update</c>,
        /// which ticks even while Unity is unfocused).
        /// </para>
        /// </summary>
        /// <param name="sender">Builder raising the event.</param>
        /// <param name="progress">Status string and progress fraction.</param>
        private static void VrcUploadProgressed(object sender, (string status, float percentage) progress)
        {
            string status = progress.status ?? string.Empty;
            if (string.IsNullOrWhiteSpace(status)) return;
            // Skip per-chunk percentage ticks ("Uploading File (12%)...") so notices only report phase transitions.
            if (status.Contains("%)")) return;
            if (string.Equals(_lastUploadProgressStatus, status, StringComparison.Ordinal)) return;

            _lastUploadProgressStatus = status;
            EnqueueVrcMainThreadAction(() =>
            {
                JObject flight = ReadVrcFlight();
                if (flight == null) return;

                if (string.Equals((string)flight["lastStage"], status, StringComparison.Ordinal)) return;
                flight["lastStage"] = status;
                SessionState.SetString(VRC_BUILD_SESSION_KEY, flight.ToString(Formatting.None));
                SendVrcNotice(flight, "upload stage", "Upload stage: " + OneLine(status));
            });
        }

        /// <summary>Reports a finished upload and terminates the flight (or continues multi-platform).</summary>
        /// <param name="sender">Builder raising the event.</param>
        /// <param name="message">Uploaded content ID or SDK message.</param>
        private static void VrcUploadSucceeded(object sender, string message)
        {
            string captured = message;
            EnqueueVrcMainThreadAction(() =>
            {
                JObject flight = ReadVrcFlight();
                if (flight == null) return;

                bool multiPlatform = flight["multiPlatform"] != null && (bool)flight["multiPlatform"];
                if (multiPlatform && HasRemainingMultiPlatformTargets())
                {
                    flight["lastStage"] = "Platform upload succeeded; switching to next platform";
                    SessionState.SetString(VRC_BUILD_SESSION_KEY, flight.ToString(Formatting.None));

                    SendVrcNotice(flight, "upload stage",
                        "Platform upload passed (" + EditorUserBuildSettings.activeBuildTarget + ", id: "
                        + OneLine(captured) + "). Switching to next target platform...");
                    return;
                }

                var body = new StringBuilder();
                body.Append("PASSED: ").Append((string)flight["operation"]).Append(" uploaded successfully.");
                body.Append(Environment.NewLine).Append("The SDK reported: ").Append(OneLine(captured));
                body.Append(Environment.NewLine).Append((string)flight["describesResult"]);

                FinishVrcBuild(flight, "upload passed", body.ToString(), true);
            });
        }

        /// <summary>Reports a failed upload and terminates the flight.</summary>
        /// <param name="sender">Builder raising the event.</param>
        /// <param name="message">SDK upload error message.</param>
        private static void VrcUploadFailed(object sender, string message)
        {
            string captured = message;
            EnqueueVrcMainThreadAction(() =>
            {
                JObject flight = ReadVrcFlight();
                if (flight == null) return;

                string body = "FAILED: upload did not finish." + Environment.NewLine
                    + "The SDK reported: " + OneLine(captured);
                FinishVrcBuild(flight, "upload failed", body, false);
            });
        }

        /// <summary>Checks whether <c>VRCMultiPlatformBuild</c> still has another platform queued.</summary>
        /// <returns>True when more platforms remain in the current multi-platform chain.</returns>
        private static bool HasRemainingMultiPlatformTargets()
        {
            Type mpbType = FindLoadedType(VRC_MPB_TYPE);
            if (mpbType == null) return false;

            object mpbActive = ReadStaticMember(mpbType, "MPB");
            if (!(mpbActive is bool && (bool)mpbActive)) return false;

            var list = ReadStaticMember(mpbType, "MPBPlatformsList") as IList;
            object builtObj = ReadStaticMember(mpbType, "MPBBuiltCount");
            int builtCount = builtObj is int ? (int)builtObj : 0;
            return list != null && builtCount + 1 < list.Count;
        }

        /// <summary>Sends the closing notice, terminalises the job, and clears the marker.</summary>
        /// <param name="flight">In-flight record.</param>
        /// <param name="subject">Notice subject.</param>
        /// <param name="body">Notice body.</param>
        /// <param name="passed">Whether the operation succeeded.</param>
        private static void FinishVrcBuild(JObject flight, string subject, string body, bool passed)
        {
            SessionState.EraseString(VRC_BUILD_SESSION_KEY);

            var jobId = (string)flight["jobId"] ?? string.Empty;
            if (jobId.Length > 0)
            {
                string ledgerError;
                if (passed) ConduitJobLedger.Complete(jobId, "vrc_build_passed", body, out ledgerError);
                else ConduitJobLedger.Fail(jobId, "vrc_build_failed", body, out ledgerError);
            }

            SendVrcNotice(flight, subject, body);
        }

        /// <summary>Sends one notice to the session that asked for the build.</summary>
        /// <param name="flight">In-flight record naming the requesting session.</param>
        /// <param name="subject">Notice subject.</param>
        /// <param name="body">Notice body.</param>
        private static void SendVrcNotice(JObject flight, string subject, string body)
        {
            string detail;
            string state = NotifyAgent((string)flight["sessionId"] ?? string.Empty, subject, body, out detail);
            if (state != ConduitAgentInbox.STATE_ACCEPTED)
            {
                UnityEngine.Debug.LogWarning(
                    "[Conduit] Could not report a build stage to the requesting session (" + state + "): "
                    + detail);
            }
        }

        /// <summary>Reads the in-flight record, or null when no build is being reported.</summary>
        /// <returns>The record, or null.</returns>
        private static JObject ReadVrcFlight()
        {
            var stored = SessionState.GetString(VRC_BUILD_SESSION_KEY, string.Empty);
            if (string.IsNullOrEmpty(stored)) return null;

            try { return JObject.Parse(stored); }
            catch (Exception) { return null; }
        }

        #endregion

        #region Cancel and state

        /// <summary>Cancels an in-flight upload on the active VRChat SDK builder and reads back state.</summary>
        /// <param name="args">Unused arguments payload.</param>
        /// <returns>Before and after upload/build state.</returns>
        internal static string VrcBuildCancelCommand(ConduitArgs args)
        {
            object builder;
            bool isAvatarBuilder;
            string error;
            if (!TryPrepareVrcBuilder(out builder, out isAvatarBuilder, out error))
            {
                return error;
            }

            Type builderType = builder.GetType();
            string beforeUpload = Convert.ToString(ReadMemberValue(builder, builderType, "UploadState"));
            MethodInfo cancel = builderType.GetMethod("CancelUpload", Type.EmptyTypes);
            if (cancel == null)
            {
                return "This SDK's builder has no CancelUpload method.";
            }

            try
            {
                cancel.Invoke(builder, null);
            }
            catch (Exception ex)
            {
                return "SDK CancelUpload failed: " + Unwrap(ex);
            }

            string afterUpload = Convert.ToString(ReadMemberValue(builder, builderType, "UploadState"));
            string afterBuild = Convert.ToString(ReadMemberValue(builder, builderType, "BuildState"));
            if (!string.Equals(afterUpload, "Uploading", StringComparison.Ordinal)
                && !string.Equals(afterBuild, "Building", StringComparison.Ordinal))
            {
                SessionState.EraseString(VRC_BUILD_SESSION_KEY);
            }

            return "CancelUpload invoked. uploadState: " + beforeUpload + " -> " + afterUpload
                + ", buildState: " + afterBuild + ".";
        }

        /// <summary>Reads current build, upload, multi-platform, and Conduit reporting state.</summary>
        /// <param name="args">Unused arguments payload.</param>
        /// <returns>Formatted status report.</returns>
        internal static string VrcBuildStateCommand(ConduitArgs args)
        {
            object builder;
            bool isAvatarBuilder;
            string error;
            if (!TryPrepareVrcBuilder(out builder, out isAvatarBuilder, out error))
            {
                return error;
            }

            Type builderType = builder.GetType();
            var report = new StringBuilder();
            report.Append("builderKind: ").Append(isAvatarBuilder ? "Avatars" : "Worlds");
            report.Append(Environment.NewLine).Append("buildState: ")
                .Append(Convert.ToString(ReadMemberValue(builder, builderType, "BuildState")));
            report.Append(Environment.NewLine).Append("uploadState: ")
                .Append(Convert.ToString(ReadMemberValue(builder, builderType, "UploadState")));

            if (isAvatarBuilder)
            {
                GameObject selected = GetSelectedAvatarFromBuilder(builder);
                report.Append(Environment.NewLine).Append("selectedAvatar: ")
                    .Append(selected == null
                        ? "(none)"
                        : GetGameObjectPath(selected) + " [#" + selected.GetInstanceID() + "]");
            }

            Type mpbType = FindLoadedType(VRC_MPB_TYPE);
            if (mpbType != null)
            {
                object mpbActive = ReadStaticMember(mpbType, "MPB");
                if (mpbActive is bool && (bool)mpbActive)
                {
                    report.Append(Environment.NewLine).Append("multiPlatformBuild: active (state=")
                        .Append(Convert.ToString(ReadStaticMember(mpbType, "MPBState")))
                        .Append(", builtCount=")
                        .Append(Convert.ToString(ReadStaticMember(mpbType, "MPBBuiltCount")))
                        .Append(')');
                }
            }

            JObject flight = ReadVrcFlight();
            if (flight == null)
            {
                report.Append(Environment.NewLine)
                    .Append("Conduit is reporting no build. A build started from the panel by hand raises the ")
                    .Append("same SDK events, but Conduit only reports one it was asked for.");
                return report.ToString();
            }

            report.Append(Environment.NewLine).Append("reporting: ").Append((string)flight["operation"])
                .Append(" started ").Append((string)flight["startedUtc"])
                .Append(" to session ").Append((string)flight["sessionId"]);

            var target = (string)flight["target"] ?? string.Empty;
            if (target.Length > 0)
            {
                report.Append(Environment.NewLine).Append("target: ").Append(target);
            }

            var stage = (string)flight["lastStage"] ?? string.Empty;
            report.Append(Environment.NewLine).Append("lastStage: ")
                .Append(stage.Length == 0 ? "(none reported yet)" : stage);

            return report.ToString();
        }

        #endregion
    }
}
