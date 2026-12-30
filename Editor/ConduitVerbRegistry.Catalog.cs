/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Declarative registration table for every canonical Conduit bridge verb, preserving
    /// 1:1 MCP inputSchema compatibility, deterministic ordering, execution tiers, project
    /// scopes, and explicit Read / Control / Authoring classification.
    /// </summary>
    internal static partial class ConduitVerbRegistry
    {
        #region Verb Table

        /// <summary>
        /// Populates the ordered list of canonical Conduit bridge verbs compiled into this domain.
        /// </summary>
        /// <param name="verbs">Destination list populated in deterministic registration order.</param>
        static partial void PopulateRegisteredVerbs(List<ConduitVerb> verbs)
        {
            ConduitVerb[] entries = new[]
            {
                new ConduitVerb("ping", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.PingCommand),
                new ConduitVerb("help", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.HelpCommand),
                new ConduitVerb("commands", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.CommandsCommand),
                new ConduitVerb("mcp-refresh-tools", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.McpRefreshToolsCommand),
                new ConduitVerb("tail", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.Number("count", false) }, ConduitBridge.ConsoleTailCommand),
                new ConduitVerb("head", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.Number("count", false) }, ConduitBridge.ConsoleHeadCommand),
                new ConduitVerb("entry", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.IntArray("entries", true, 1, "console entry numbers to read in full") }, ConduitBridge.ConsoleEntryCommand),
                new ConduitVerb("grep", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("text", true) }, ConduitBridge.ConsoleGrepCommand),
                new ConduitVerb("project-search", ConduitTier.ThreadFree, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("pattern", true), ConduitParam.String("optionsJson", false) }, ConduitBridge.ProjectSearchCommand),
                new ConduitVerb("project-files", ConduitTier.ThreadFree, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("optionsJson", false) }, ConduitBridge.ProjectFilesCommand),
                new ConduitVerb("summary", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.Number("count", false) }, ConduitBridge.ConsoleSummaryCommand),
                new ConduitVerb("clear", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.ConsoleClearCommand),
                new ConduitVerb("status", ConduitTier.ThreadFree, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.StatusCommand),
                new ConduitVerb("play", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.PlayCommand),
                new ConduitVerb("stop", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.StopCommand),
                new ConduitVerb("toggleplay", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.TogglePlayCommand),
                new ConduitVerb("pause", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.PauseCommand),
                new ConduitVerb("resume", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.ResumeCommand),
                new ConduitVerb("togglepause", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.TogglePauseCommand),
                new ConduitVerb("domain-refresh", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.DomainRefreshCommand),
                new ConduitVerb("refresh", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.RefreshCommand),
                new ConduitVerb("reimport", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.ReimportCommand),
                new ConduitVerb("reimport-customer-dll", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.ReimportCustomerDllCommand),
                new ConduitVerb("create-usharp", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.CreateUdonSharpCommand),
                new ConduitVerb("create-usharp-batch", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("folder", true), ConduitParam.String("names", true) }, ConduitBridge.CreateUdonSharpBatchCommand),
                new ConduitVerb("delete-usharp", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.DeleteUdonSharpCommand),
                new ConduitVerb("project-info", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.ProjectInfoCommand),
                new ConduitVerb("save-assets", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring, EmptyParams, ConduitBridge.SaveAssetsCommand),
                new ConduitVerb("save-scenes", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("scene", true) }, ConduitBridge.SaveScenesCommand),
                new ConduitVerb("menu", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("menuPath", true) }, ConduitBridge.MenuCommand),
                new ConduitVerb("select", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.SelectCommand),
                new ConduitVerb("screenshot-scene", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("path", false),
                        ConduitParam.Number("width", false),
                        ConduitParam.Number("height", false),
                    }, ConduitBridge.ScreenshotSceneCommand),
                new ConduitVerb("screenshot-game", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.String("path", false),
                        ConduitParam.Number("width", false),
                        ConduitParam.Number("height", false),
                    }, ConduitBridge.ScreenshotGameCommand),
                new ConduitVerb("game-view-focus", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.GameViewFocusCommand),
                new ConduitVerb("game-view-click", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Number("x", true), ConduitParam.Number("y", true) }, ConduitBridge.GameViewClickCommand),
                new ConduitVerb("game-view-key", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("key", true),
                        ConduitParam.Number("seconds", false, "0", null),
                        ConduitParam.Enum("phase", new[] { "down", "up", "press" }, false, null),
                    }, ConduitBridge.GameViewKeyCommand),
                new ConduitVerb("scene-view-state", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.SceneViewStateCommand),
                new ConduitVerb("scene-view-pivot", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.Number("x", true),
                        ConduitParam.Number("y", true),
                        ConduitParam.Number("z", true),
                    }, ConduitBridge.SceneViewPivotCommand),
                new ConduitVerb("scene-view-rotation", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.Number("x", true),
                        ConduitParam.Number("y", true),
                        ConduitParam.Number("z", true),
                    }, ConduitBridge.SceneViewRotationCommand),
                new ConduitVerb("scene-view-size", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Number("size", true) }, ConduitBridge.SceneViewSizeCommand),
                new ConduitVerb("scene-view-pan", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Number("right", true), ConduitParam.Number("up", true) }, ConduitBridge.SceneViewPanCommand),
                new ConduitVerb("scene-view-orbit", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Number("yaw", true), ConduitParam.Number("pitch", true) }, ConduitBridge.SceneViewOrbitCommand),
                new ConduitVerb("scene-view-zoom", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Number("factor", true) }, ConduitBridge.SceneViewZoomCommand),
                new ConduitVerb("scene-view-move", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.Number("right", true),
                        ConduitParam.Number("up", true),
                        ConduitParam.Number("forward", true),
                    }, ConduitBridge.SceneViewMoveCommand),
                new ConduitVerb("scene-view-frame", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("objectPathOrId", true) }, ConduitBridge.SceneViewFrameCommand),
                new ConduitVerb("scene-view-pick", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.Number("x", true),
                        ConduitParam.Number("y", true),
                        ConduitParam.String("imageWidth", false),
                        ConduitParam.String("imageHeight", false),
                    }, ConduitBridge.SceneViewPickCommand),
                new ConduitVerb("scene-view-align", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Enum("view", new[] { "front", "back", "left", "right", "top", "bottom", "iso" }, true, null) }, ConduitBridge.SceneViewAlignCommand),
                new ConduitVerb("scene-tree", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.Number("maxDepth", false, "12", null),
                        ConduitParam.String("names", false),
                    }, ConduitBridge.SceneTreeCommand),
                new ConduitVerb("find-object", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("nameOrPathOrId", true) }, ConduitBridge.FindObjectCommand),
                new ConduitVerb("create-empty", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.String("name", true),
                        ConduitParam.String("parent", false),
                    }, ConduitBridge.CreateEmptyCommand),
                new ConduitVerb("rename-object", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("newName", true) }, ConduitBridge.RenameObjectCommand),
                new ConduitVerb("reparent-object", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("parent", true) }, ConduitBridge.ReparentObjectCommand),
                new ConduitVerb("set-sibling-index", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.Number("index", true) }, ConduitBridge.SetSiblingIndexCommand),
                new ConduitVerb("set-position", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Number("x", true),
                        ConduitParam.Number("y", true),
                        ConduitParam.Number("z", true),
                    }, ConduitBridge.SetPositionCommand),
                new ConduitVerb("set-rotation", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Number("x", true),
                        ConduitParam.Number("y", true),
                        ConduitParam.Number("z", true),
                    }, ConduitBridge.SetRotationCommand),
                new ConduitVerb("set-scale", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Number("x", true),
                        ConduitParam.Number("y", true),
                        ConduitParam.Number("z", true),
                    }, ConduitBridge.SetScaleCommand),
                new ConduitVerb("vrc-menu", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control,
                    new[] { ConduitParam.Enum("action", new[] { "status", "close", "open", "accept-warning" }, true, null) }, ConduitBridge.VrcMenuCommand),
                new ConduitVerb("vrc-player-state", ConduitTier.Immediate, ConduitProjectScope.Worlds, ConduitVerbKind.Read, EmptyParams, ConduitBridge.VrcPlayerStateCommand),
                new ConduitVerb("vrc-input", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.Enum("action", new[] { "jump", "run", "use", "grab", "drop", "crouch", "prone", "menu", "release-mouse" }, true, null),
                        ConduitParam.Enum("phase", new[] { "down", "up", "press" }, false, null),
                    }, ConduitBridge.VrcInputCommand),
                new ConduitVerb("vrc-stance", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control,
                    new[] { ConduitParam.Enum("stance", new[] { "stand", "crouch", "prone" }, true, null) }, ConduitBridge.VrcStanceCommand),
                new ConduitVerb("vrc-drive", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.Number("forward", true),
                        ConduitParam.Number("strafe", true),
                        ConduitParam.Number("turnDegPerSec", true),
                        ConduitParam.Number("seconds", false),
                        ConduitParam.Number("speed", false),
                    }, ConduitBridge.VrcDriveCommand),
                new ConduitVerb("vrc-drive-stop", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control, EmptyParams, ConduitBridge.VrcDriveStopCommand),
                new ConduitVerb("vrc-teleport", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.Number("x", true),
                        ConduitParam.Number("y", true),
                        ConduitParam.Number("z", true),
                        ConduitParam.Number("yawDegrees", false),
                    }, ConduitBridge.VrcTeleportCommand),
                new ConduitVerb("vrc-look", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control,
                    new[] { ConduitParam.Number("yawDegrees", true), ConduitParam.Number("pitchDegrees", true) }, ConduitBridge.VrcLookCommand),
                new ConduitVerb("vrc-look-delta", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control,
                    new[] { ConduitParam.Number("deltaYawDegrees", true), ConduitParam.Number("deltaPitchDegrees", true) }, ConduitBridge.VrcLookDeltaCommand),
                new ConduitVerb("vrc-look-at", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("targetOrPoint", true) }, ConduitBridge.VrcLookAtCommand),
                new ConduitVerb("vrc-account-info", ConduitTier.Durable, ConduitProjectScope.VrchatShared, ConduitVerbKind.Read, EmptyParams, ConduitBridge.VrcAccountInfoCommand),
                new ConduitVerb("vrc-validate", ConduitTier.Durable, ConduitProjectScope.VrchatShared, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("target", false) }, ConduitBridge.VrcValidateCommand),
                new ConduitVerb("vrc-world-info", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Read, EmptyParams, ConduitBridge.VrcWorldInfoCommand),
                new ConduitVerb("vrc-world-set", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("worldJson", true) }, ConduitBridge.VrcWorldSetCommand),
                new ConduitVerb("vrc-avatars", ConduitTier.Durable, ConduitProjectScope.Avatars, ConduitVerbKind.Read, EmptyParams, ConduitBridge.VrcAvatarsCommand),
                new ConduitVerb("vrc-avatar-select", ConduitTier.Durable, ConduitProjectScope.Avatars, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.VrcAvatarSelectCommand),
                new ConduitVerb("vrc-avatar-info", ConduitTier.Durable, ConduitProjectScope.Avatars, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("target", false) }, ConduitBridge.VrcAvatarInfoCommand),
                new ConduitVerb("vrc-avatar-set", ConduitTier.Durable, ConduitProjectScope.Avatars, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("avatarJson", true), ConduitParam.String("target", false) }, ConduitBridge.VrcAvatarSetCommand),
                new ConduitVerb("vrc-avatar-overrides", ConduitTier.Durable, ConduitProjectScope.Avatars, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", false), ConduitParam.String("overridesJson", false) }, ConduitBridge.VrcAvatarOverridesCommand),
                new ConduitVerb("vrc-build", ConduitTier.Durable, ConduitProjectScope.VrchatShared, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("sessionId", true), ConduitParam.String("target", false) }, ConduitBridge.VrcBuildCommand),
                new ConduitVerb("vrc-build-test", ConduitTier.Durable, ConduitProjectScope.VrchatShared, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("sessionId", true), ConduitParam.String("target", false) }, ConduitBridge.VrcBuildTestCommand),
                new ConduitVerb("vrc-build-publish", ConduitTier.Durable, ConduitProjectScope.Avatars, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("sessionId", true),
                        ConduitParam.String("target", false),
                        ConduitParam.String("optionsJson", false),
                    }, ConduitBridge.VrcBuildPublishCommand),
                new ConduitVerb("vrc-test-last", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("sessionId", true) }, ConduitBridge.VrcTestLastCommand),
                new ConduitVerb("vrc-build-cancel", ConduitTier.Durable, ConduitProjectScope.VrchatShared, ConduitVerbKind.Control, EmptyParams, ConduitBridge.VrcBuildCancelCommand),
                new ConduitVerb("vrc-build-state", ConduitTier.Durable, ConduitProjectScope.VrchatShared, ConduitVerbKind.Read, EmptyParams, ConduitBridge.VrcBuildStateCommand),
                new ConduitVerb("agent-session-list", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.AgentSessionListCommand),
                new ConduitVerb("agent-notify", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("sessionId", true), ConduitParam.String("text", true) }, ConduitBridge.AgentNotifyCommand),
#if CONDUIT_PROBUILDER
                new ConduitVerb("probuilder-shape-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.Enum("shape", new[] { "cube", "plane", "cylinder", "prism", "stair", "curved-stair", "door", "pipe", "cone", "arch", "sphere", "torus", "sprite" }, true, null),
                        ConduitParam.String("optionsJson", false),
                    }, ConduitBridge.ProBuilderShapeCreateCommand),
                new ConduitVerb("probuilder-poly-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.String("name", true),
                        ConduitParam.String("points", true),
                        ConduitParam.String("optionsJson", false),
                    }, ConduitBridge.ProBuilderPolyCreateCommand),
                new ConduitVerb("probuilder-bezier-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.String("name", true),
                        ConduitParam.String("points", true),
                        ConduitParam.String("optionsJson", false),
                    }, ConduitBridge.ProBuilderBezierCreateCommand),
                new ConduitVerb("probuilder-ize", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("optionsJson", false) }, ConduitBridge.ProBuilderizeCommand),
                new ConduitVerb("probuilder-mesh-get", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("section", new[] { "summary", "faces", "selection", "colors" }, false, null),
                    }, ConduitBridge.ProBuilderMeshGetCommand),
                new ConduitVerb("probuilder-select", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", true) }, ConduitBridge.ProBuilderSelectCommand),
                new ConduitVerb("probuilder-face-extrude", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("distance", true),
                        ConduitParam.String("faces", false),
                        ConduitParam.Enum("method", new[] { "vertex-normal", "face-normal", "individual" }, false, null),
                    }, ConduitBridge.ProBuilderFaceExtrudeCommand),
                new ConduitVerb("probuilder-face-delete", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderFaceDeleteCommand),
                new ConduitVerb("probuilder-subdivide", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderSubdivideCommand),
                new ConduitVerb("probuilder-uv-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("settingsJson", true),
                        ConduitParam.String("faces", false),
                    }, ConduitBridge.ProBuilderUvSetCommand),
                new ConduitVerb("probuilder-uv-project", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("projection", new[] { "box", "sphere", "planar" }, true, null),
                        ConduitParam.String("faces", false),
                        ConduitParam.Enum("channel", new[] { "uv0", "uv2" }, false, null),
                    }, ConduitBridge.ProBuilderUvProjectCommand),
                new ConduitVerb("probuilder-uv-split", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("vertices", false) }, ConduitBridge.ProBuilderUvSplitCommand),
                new ConduitVerb("probuilder-uv-collapse", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("vertices", false) }, ConduitBridge.ProBuilderUvCollapseCommand),
                new ConduitVerb("probuilder-uv-sew", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("distance", true),
                        ConduitParam.String("vertices", false),
                    }, ConduitBridge.ProBuilderUvSewCommand),
                new ConduitVerb("probuilder-uv-stitch", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("faceA", true),
                        ConduitParam.String("faceB", true),
                        ConduitParam.Enum("channel", new[] { "uv0", "uv2" }, false, null),
                    }, ConduitBridge.ProBuilderUvStitchCommand),
                new ConduitVerb("probuilder-uv-flip", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("axis", new[] { "u", "v" }, true, null),
                        ConduitParam.String("vertices", false),
                        ConduitParam.Enum("channel", new[] { "uv0", "uv2" }, false, null),
                    }, ConduitBridge.ProBuilderUvFlipCommand),
                new ConduitVerb("probuilder-uv-mode", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("mode", new[] { "auto", "manual" }, true, null),
                        ConduitParam.String("faces", false),
                    }, ConduitBridge.ProBuilderUvModeCommand),
                new ConduitVerb("probuilder-uv-fit", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("vertices", false),
                        ConduitParam.Enum("channel", new[] { "uv0", "uv2" }, false, null),
                    }, ConduitBridge.ProBuilderUvFitCommand),
                new ConduitVerb("probuilder-uv-transform", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("settingsJson", true),
                        ConduitParam.String("vertices", false),
                        ConduitParam.Enum("channel", new[] { "uv0", "uv2" }, false, null),
                    }, ConduitBridge.ProBuilderUvTransformCommand),
                new ConduitVerb("probuilder-face-material", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("materialPath", true),
                        ConduitParam.String("faces", false),
                    }, ConduitBridge.ProBuilderFaceMaterialCommand),
                new ConduitVerb("probuilder-smoothing-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("group", true),
                        ConduitParam.String("faces", false),
                    }, ConduitBridge.ProBuilderSmoothingSetCommand),
                new ConduitVerb("probuilder-vertex-color-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("color", true),
                        ConduitParam.String("elements", false),
                    }, ConduitBridge.ProBuilderVertexColorSetCommand),
                new ConduitVerb("probuilder-grow-selection", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("angle", false),
                        ConduitParam.String("faces", false),
                    }, ConduitBridge.ProBuilderSelectGrowCommand),
                new ConduitVerb("probuilder-select-loop", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("kind", new[] { "loop", "ring" }, true, null),
                        ConduitParam.String("faces", false),
                    }, ConduitBridge.ProBuilderSelectLoopCommand),
                new ConduitVerb("probuilder-select-edge-loop", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("edges", false),
                        ConduitParam.Enum("reach", new[] { "whole", "iterative" }, false, null),
                    }, ConduitBridge.ProBuilderSelectEdgeLoopCommand),
                new ConduitVerb("probuilder-select-edge-ring", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("edges", false),
                        ConduitParam.Enum("reach", new[] { "whole", "iterative" }, false, null),
                    }, ConduitBridge.ProBuilderSelectEdgeRingCommand),
                new ConduitVerb("probuilder-select-flood", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("angle", false),
                        ConduitParam.String("faces", false),
                    }, ConduitBridge.ProBuilderSelectFloodCommand),
                new ConduitVerb("probuilder-bevel-edges", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("amount", true),
                        ConduitParam.String("edges", false),
                    }, ConduitBridge.ProBuilderBevelEdgesCommand),
                new ConduitVerb("probuilder-insert-edge-loop", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("edges", false) }, ConduitBridge.ProBuilderInsertEdgeLoopCommand),
                new ConduitVerb("probuilder-fill-hole", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("vertices", false) }, ConduitBridge.ProBuilderFillHoleCommand),
                new ConduitVerb("probuilder-select-hole", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("vertices", false) }, ConduitBridge.ProBuilderSelectHoleCommand),
                new ConduitVerb("probuilder-shrink-selection", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderShrinkSelectionCommand),
                new ConduitVerb("probuilder-select-material", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("materialPath", true) }, ConduitBridge.ProBuilderSelectMaterialCommand),
                new ConduitVerb("probuilder-select-smoothing-group", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderSelectSmoothingGroupCommand),
                new ConduitVerb("probuilder-select-vertex-color", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderSelectVertexColorCommand),
                new ConduitVerb("probuilder-offset-elements", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("offset", true),
                        ConduitParam.String("elements", false),
                    }, ConduitBridge.ProBuilderOffsetElementsCommand),
                new ConduitVerb("probuilder-cut", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("points", true),
                        ConduitParam.String("face", false),
                    }, ConduitBridge.ProBuilderCutCommand),
                new ConduitVerb("probuilder-insert-vertex-in-face", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("face", true),
                        ConduitParam.String("point", true),
                    }, ConduitBridge.ProBuilderInsertVertexInFaceCommand),
                new ConduitVerb("probuilder-insert-vertex-on-edge", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("edge", true),
                        ConduitParam.String("point", true),
                    }, ConduitBridge.ProBuilderInsertVertexOnEdgeCommand),
                new ConduitVerb("probuilder-set-collider", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.ProBuilderSetColliderCommand),
                new ConduitVerb("probuilder-set-trigger", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.ProBuilderSetTriggerCommand),
                new ConduitVerb("probuilder-face-merge", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderFaceMergeCommand),
                new ConduitVerb("probuilder-face-detach", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("to", new[] { "gameobject", "submesh" }, false, null),
                        ConduitParam.String("faces", false),
                    }, ConduitBridge.ProBuilderFaceDetachCommand),
                new ConduitVerb("probuilder-face-duplicate", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("to", new[] { "gameobject", "submesh" }, false, null),
                        ConduitParam.String("faces", false),
                    }, ConduitBridge.ProBuilderFaceDuplicateCommand),
                new ConduitVerb("probuilder-face-duplicate-flip", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderFaceDuplicateFlipCommand),
                new ConduitVerb("probuilder-flip-normals", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderNormalsFlipCommand),
                new ConduitVerb("probuilder-conform-normals", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderNormalsConformCommand),
                new ConduitVerb("probuilder-recalculate-normals", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.ProBuilderNormalsRecalculateCommand),
                new ConduitVerb("probuilder-to-quads", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderToQuadsCommand),
                new ConduitVerb("probuilder-triangulate", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderToTrianglesCommand),
                new ConduitVerb("probuilder-vert-weld", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("radius", true),
                        ConduitParam.String("vertices", false),
                    }, ConduitBridge.ProBuilderVertexWeldCommand),
                new ConduitVerb("probuilder-vert-split", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("vertices", false) }, ConduitBridge.ProBuilderVertexSplitCommand),
                new ConduitVerb("probuilder-vert-translate", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("offset", true),
                        ConduitParam.String("vertices", false),
                    }, ConduitBridge.ProBuilderVertexTranslateCommand),
                new ConduitVerb("probuilder-vert-set-position", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("position", true),
                        ConduitParam.String("vertices", false),
                        ConduitParam.Enum("space", new[] { "local", "world" }, false, null),
                    }, ConduitBridge.ProBuilderVertSetPositionCommand),
                new ConduitVerb("probuilder-xray", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Enum("state", new[] { "on", "off" }, false, null) }, ConduitBridge.ProBuilderXRayCommand),
                new ConduitVerb("probuilder-edge-bridge", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("edgeA", true),
                        ConduitParam.String("edgeB", true),
                    }, ConduitBridge.ProBuilderEdgeBridgeCommand),
                new ConduitVerb("probuilder-edge-connect", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderEdgeConnectCommand),
                new ConduitVerb("probuilder-extrude-edges", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("distance", true),
                        ConduitParam.String("edges", false),
                        ConduitParam.String("optionsJson", false),
                    }, ConduitBridge.ProBuilderExtrudeEdgesCommand),
                new ConduitVerb("probuilder-subdivide-edges", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("subdivisions", false),
                        ConduitParam.String("edges", false),
                    }, ConduitBridge.ProBuilderSubdivideEdgesCommand),
                new ConduitVerb("probuilder-collapse-vertices", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("to", new[] { "center", "first" }, false, null),
                        ConduitParam.String("vertices", false),
                    }, ConduitBridge.ProBuilderCollapseVerticesCommand),
                new ConduitVerb("probuilder-connect-vertices", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("vertices", false) }, ConduitBridge.ProBuilderConnectVerticesCommand),
                new ConduitVerb("probuilder-flip-face-edge", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("faces", false) }, ConduitBridge.ProBuilderFlipFaceEdgeCommand),
                new ConduitVerb("probuilder-set-pivot", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("where", true) }, ConduitBridge.ProBuilderPivotSetCommand),
                new ConduitVerb("probuilder-freeze-transform", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.ProBuilderFreezeTransformCommand),
                new ConduitVerb("probuilder-fit-to-size", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("size", true) }, ConduitBridge.ProBuilderFitToSizeCommand),
                new ConduitVerb("probuilder-lightmap-uvs", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.Enum("mode", new[] { "lightmap", "nolightmap" }, false, null) }, ConduitBridge.ProBuilderOptimizeCommand),
                new ConduitVerb("probuilder-lightmap-static", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.Enum("state", new[] { "on", "off" }, false, null) }, ConduitBridge.ProBuilderLightmapStaticCommand),
                new ConduitVerb("probuilder-colliders-rebuild", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.ProBuilderCollidersRebuildCommand),
                new ConduitVerb("probuilder-cleanup", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.ProBuilderCleanupCommand),
                new ConduitVerb("probuilder-validate", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.ProBuilderValidateCommand),
                new ConduitVerb("probuilder-merge-objects", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("others", true) }, ConduitBridge.ProBuilderCombineCommand),
                new ConduitVerb("probuilder-mirror-objects", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("axes", true),
                        ConduitParam.Enum("mode", new[] { "duplicate", "inplace" }, false, null),
                    }, ConduitBridge.ProBuilderMirrorCommand),
                new ConduitVerb("probuilder-export", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("kind", new[] { "mesh", "prefab", "obj", "ply", "stl-ascii", "stl-binary" }, false, null),
                        ConduitParam.String("path", false),
                    }, ConduitBridge.ProBuilderExportCommand),
                new ConduitVerb("probuilder-strip", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.ProBuilderStripCommand),
#endif
                new ConduitVerb("animation-clip-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true), ConduitParam.String("settingsJson", false) }, ConduitBridge.AnimationClipCreateCommand),
                new ConduitVerb("animation-clip-get", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("clipPath", true) }, ConduitBridge.AnimationClipGetCommand),
                new ConduitVerb("animation-clip-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("clipPath", true), ConduitParam.String("settingsJson", true) }, ConduitBridge.AnimationClipSetCommand),
                new ConduitVerb("animation-clip-set-curve", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("clipPath", true),
                        ConduitParam.String("targetPath", true),
                        ConduitParam.String("componentType", true),
                        ConduitParam.String("propertyName", true),
                        ConduitParam.String("keysJson", true, null, "keysJson, null (send the payload, or null)", 0),
                    }, ConduitBridge.AnimationClipSetCurveCommand),
                new ConduitVerb("animator-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.AnimatorCreateCommand),
                new ConduitVerb("animator-get", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("controllerPath", true) }, ConduitBridge.AnimatorGetCommand),
                new ConduitVerb("animator-parameter-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("name", true),
                        ConduitParam.Enum("parameterType", new[] { "float", "int", "bool", "trigger" }, true, null),
                        ConduitParam.String("defaultValue", false),
                    }, ConduitBridge.AnimatorParameterSetCommand),
                new ConduitVerb("animator-parameter-remove", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("controllerPath", true), ConduitParam.String("name", true) }, ConduitBridge.AnimatorParameterRemoveCommand),
                new ConduitVerb("animator-layer-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("layerNameOrIndex", true),
                        ConduitParam.String("optionsJson", false),
                    }, ConduitBridge.AnimatorLayerSetCommand),
                new ConduitVerb("animator-layer-remove", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("controllerPath", true), ConduitParam.String("layerNameOrIndex", true) }, ConduitBridge.AnimatorLayerRemoveCommand),
                new ConduitVerb("animator-mask-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true), ConduitParam.String("configJson", false) }, ConduitBridge.AnimatorMaskCreateCommand),
                new ConduitVerb("animator-mask-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("maskPath", true), ConduitParam.String("configJson", true) }, ConduitBridge.AnimatorMaskSetCommand),
                new ConduitVerb("animator-state-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("layerNameOrIndex", true),
                        ConduitParam.String("statePath", true),
                        ConduitParam.String("optionsJson", false),
                    }, ConduitBridge.AnimatorStateSetCommand),
                new ConduitVerb("animator-state-remove", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("layerNameOrIndex", true),
                        ConduitParam.String("statePath", true),
                    }, ConduitBridge.AnimatorStateRemoveCommand),
                new ConduitVerb("animator-statemachine-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("layerNameOrIndex", true),
                        ConduitParam.String("smPath", true),
                        ConduitParam.String("optionsJson", false),
                    }, ConduitBridge.AnimatorStateMachineSetCommand),
                new ConduitVerb("animator-statemachine-remove", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("layerNameOrIndex", true),
                        ConduitParam.String("smPath", true),
                    }, ConduitBridge.AnimatorStateMachineRemoveCommand),
                new ConduitVerb("animator-transition-add", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("layerNameOrIndex", true),
                        ConduitParam.String("from", true),
                        ConduitParam.String("to", true),
                        ConduitParam.String("optionsJson", false),
                    }, ConduitBridge.AnimatorTransitionAddCommand),
                new ConduitVerb("animator-transition-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("layerNameOrIndex", true),
                        ConduitParam.String("from", true),
                        ConduitParam.String("to", true),
                        ConduitParam.String("optionsJson", true),
                    }, ConduitBridge.AnimatorTransitionSetCommand),
                new ConduitVerb("animator-transition-remove", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("layerNameOrIndex", true),
                        ConduitParam.String("from", true),
                        ConduitParam.String("to", true),
                    }, ConduitBridge.AnimatorTransitionRemoveCommand),
                new ConduitVerb("animator-blendtree-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("controllerPath", true),
                        ConduitParam.String("layerNameOrIndex", true),
                        ConduitParam.String("statePath", true),
                        ConduitParam.String("treeJson", true),
                    }, ConduitBridge.AnimatorBlendTreeSetCommand),
                new ConduitVerb("assets-copy", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("sourcePath", true), ConduitParam.String("destinationPath", true) }, ConduitBridge.AssetsCopyCommand),
                new ConduitVerb("assets-create-folder", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("parentFolder", true), ConduitParam.String("name", true) }, ConduitBridge.AssetsCreateFolderCommand),
                new ConduitVerb("assets-delete", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.AssetsDeleteCommand),
                new ConduitVerb("assets-find", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("filter", false), ConduitParam.String("folder", false) }, ConduitBridge.AssetsFindCommand),
                new ConduitVerb("assets-find-built-in", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("filter", false) }, ConduitBridge.AssetsFindBuiltInCommand),
                new ConduitVerb("assets-find-references", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("scene", true), ConduitParam.String("assetPath", true) }, ConduitBridge.AssetsFindReferencesCommand),
                new ConduitVerb("assets-get-data", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.AssetsGetDataCommand),
                new ConduitVerb("assets-importer-get", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.AssetImporterGetCommand),
                new ConduitVerb("assets-importer-modify", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true), ConduitParam.String("json", true) }, ConduitBridge.AssetImporterModifyCommand),
                new ConduitVerb("assets-material-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true), ConduitParam.String("shaderName", true) }, ConduitBridge.AssetsMaterialCreateCommand),
                new ConduitVerb("assets-material-set-shader", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("materialPath", true),
                        ConduitParam.String("shaderNameOrPath", true),
                        ConduitParam.String("keywords", false),
                    }, ConduitBridge.AssetsMaterialSetShaderCommand),
                new ConduitVerb("assets-material-set-texture", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("materialPath", true),
                        ConduitParam.String("propertyName", true),
                        ConduitParam.String("texturePath", true),
                    }, ConduitBridge.AssetsMaterialSetTextureCommand),
                new ConduitVerb("assets-modify", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true), ConduitParam.String("json", true) }, ConduitBridge.AssetsModifyCommand),
                new ConduitVerb("assets-move", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("sourcePath", true), ConduitParam.String("destinationPath", true) }, ConduitBridge.AssetsMoveCommand),
                new ConduitVerb("assets-orphans", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("folder", true), ConduitParam.String("scanRoot", false) }, ConduitBridge.AssetsOrphansCommand),
                new ConduitVerb("assets-prefab-close", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("save", false) }, ConduitBridge.AssetsPrefabCloseCommand),
                new ConduitVerb("assets-prefab-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("assetPath", true) }, ConduitBridge.AssetsPrefabCreateCommand),
                new ConduitVerb("assets-prefab-instantiate", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.String("prefabPath", true),
                        ConduitParam.String("parent", false),
                        ConduitParam.String("position", false),
                    }, ConduitBridge.AssetsPrefabInstantiateCommand),
                new ConduitVerb("assets-prefab-open", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("targetOrPath", true) }, ConduitBridge.AssetsPrefabOpenCommand),
                new ConduitVerb("assets-prefab-save", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring, EmptyParams, ConduitBridge.AssetsPrefabSaveCommand),
                new ConduitVerb("assets-prefab-unpack", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.Enum("mode", new[] { "outermost", "completely" }, false, null) }, ConduitBridge.AssetsPrefabUnpackCommand),
                new ConduitVerb("assets-refresh", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.AssetsRefreshCommand),
                new ConduitVerb("assets-replace-references", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.String("oldAsset", true),
                        ConduitParam.String("newAsset", true),
                    }, ConduitBridge.AssetsReplaceReferencesCommand),
                new ConduitVerb("assets-shader-get-data", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("shaderNameOrPath", true) }, ConduitBridge.AssetsShaderGetDataCommand),
                new ConduitVerb("assets-shader-list-all", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("filter", false) }, ConduitBridge.AssetsShaderListAllCommand),
                new ConduitVerb("gameobject-component-add", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("typeName", true) }, ConduitBridge.GameObjectComponentAddCommand),
                new ConduitVerb("gameobject-component-destroy", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("component", true) }, ConduitBridge.GameObjectComponentDestroyCommand),
                new ConduitVerb("gameobject-component-get", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("component", true) }, ConduitBridge.GameObjectComponentGetCommand),
                new ConduitVerb("gameobject-component-list-all", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("filter", false) }, ConduitBridge.GameObjectComponentListAllCommand),
                new ConduitVerb("gameobject-component-list", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.GameObjectComponentListCommand),
                new ConduitVerb("gameobject-remove-missing-scripts", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.GameObjectRemoveMissingScriptsCommand),
                new ConduitVerb("gameobject-component-modify", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("component", true),
                        ConduitParam.String("json", true),
                    }, ConduitBridge.GameObjectComponentModifyCommand),
                new ConduitVerb("set-reference", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("component", true),
                        ConduitParam.String("field", true),
                        ConduitParam.String("reference", true),
                    }, ConduitBridge.SetReferenceCommand),
                new ConduitVerb("unity-event-get", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("component", true),
                        ConduitParam.String("eventField", true),
                    }, ConduitBridge.UnityEventGetCommand),
                new ConduitVerb("unity-event-set-string", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("component", true),
                        ConduitParam.String("eventField", true),
                        ConduitParam.Enum("mode", new[] { "replace", "append", "index" }, true, null),
                        ConduitParam.String("listenerTarget", true),
                        ConduitParam.NullableString("listenerComponent", true, "component selector on the listener target, or null for no selector"),
                        ConduitParam.String("methodName", true),
                        ConduitParam.String("stringArg", true),
                        ConduitParam.Enum("callState", new[] { "runtimeOnly", "editorAndRuntime", "off" }, false, null),
                    }, ConduitBridge.UnityEventSetStringCommand),
                new ConduitVerb("gameobject-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.String("name", true),
                        ConduitParam.String("primitive", false),
                        ConduitParam.String("parent", false),
                    }, ConduitBridge.GameObjectCreateCommand),
                new ConduitVerb("gameobject-destroy", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.GameObjectDestroyCommand),
                new ConduitVerb("gameobject-duplicate", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.GameObjectDuplicateCommand),
                new ConduitVerb("gameobject-duplicate-multi", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.Integer("amount", true) }, ConduitBridge.GameObjectDuplicateMultiCommand),
                new ConduitVerb("gameobject-find", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.GameObjectFindCommand),
                new ConduitVerb("find-by-component", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("scene", true), ConduitParam.String("componentType", true) }, ConduitBridge.FindByComponentCommand),
                new ConduitVerb("gameobject-modify", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("property", new[] { "name", "tag", "layer", "active", "position", "rotation", "scale" }, true, null),
                        ConduitParam.String("value", true),
                    }, ConduitBridge.GameObjectModifyCommand),
                new ConduitVerb("gameobject-set-parent", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("parent", true) }, ConduitBridge.GameObjectSetParentCommand),
                new ConduitVerb("gameobject-tree", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Number("maxDepth", false),
                        ConduitParam.String("names", false),
                    }, ConduitBridge.GameObjectTreeCommand),
                new ConduitVerb("object-get-data", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.ObjectGetDataCommand),
                new ConduitVerb("object-modify", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("target", true), ConduitParam.String("json", true) }, ConduitBridge.ObjectModifyCommand),
                new ConduitVerb("scene-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.SceneCreateCommand),
                new ConduitVerb("scene-get-data", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("scenePath", false), ConduitParam.Number("maxDepth", false) }, ConduitBridge.SceneGetDataCommand),
                new ConduitVerb("scene-list-opened", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.SceneListOpenedCommand),
                new ConduitVerb("scene-open", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("assetPath", true),
                        ConduitParam.Enum("mode", new[] { "single", "additive", "unloaded" }, false, null),
                    }, ConduitBridge.SceneOpenCommand),
                new ConduitVerb("scene-save", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("scenePath", false) }, ConduitBridge.SceneSaveCommand),
                new ConduitVerb("scene-set-active", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("sceneNameOrPathOrIndex", true) }, ConduitBridge.SceneSetActiveCommand),
                new ConduitVerb("scene-unload", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("sceneNameOrPathOrIndex", true),
                        ConduitParam.Enum("mode", new[] { "keep", "remove" }, false, null),
                        ConduitParam.Enum("changes", new[] { "save", "discard" }, false, null),
                    }, ConduitBridge.SceneUnloadCommand),
                new ConduitVerb("script-update-or-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true), ConduitParam.String("content", true) }, ConduitBridge.ScriptUpdateOrCreateCommand),
                new ConduitVerb("script-update-or-create-batch", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.BatchScripts("files", true),
                        ConduitParam.Enum("report", new[] { "full", "summary" }, false, "(optional) full, the default, lists every written/created/unchanged file with line counts; summary returns one compact headline plus History and the post-compile report."),
                    }, ConduitBridge.ScriptUpdateOrCreateBatchCommand),
                new ConduitVerb("script-read", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("assetPath", true),
                        ConduitParam.Integer("startLine", false),
                        ConduitParam.Integer("count", false),
                    }, ConduitBridge.ScriptReadCommand),
                new ConduitVerb("file-history", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("assetPath", true),
                        ConduitParam.String("revision", false),
                        ConduitParam.Enum("view", new[] { "content", "diff" }, false, null),
                    }, ConduitBridge.FileHistoryCommand),
                new ConduitVerb("file-restore", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("assetPath", true),
                        ConduitParam.String("revision", true),
                        ConduitParam.String("expectedCurrentSha256", true),
                    }, ConduitBridge.FileRestoreCommand),
                new ConduitVerb("script-delete", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true) }, ConduitBridge.ScriptDeleteCommand),
                new ConduitVerb("udon-batch-edit", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.BatchEdits("edits", true),
                        ConduitParam.Enum("report", new[] { "full", "summary" }, false, "(optional) full, the default, echoes every edit as a line-numbered diff; summary returns one line per edit with the lines it landed on. Use summary for long or whole-file batches. A refusal reads the same either way."),
                    }, ConduitBridge.UdonBatchEditCommand),
                new ConduitVerb("shader-update-or-create", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("assetPath", true), ConduitParam.String("content", true) }, ConduitBridge.ShaderUpdateOrCreateCommand),
                new ConduitVerb("shader-batch-edit", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.BatchEdits("edits", true),
                        ConduitParam.Enum("report", new[] { "full", "summary" }, false, "(optional) full, the default, echoes every edit as a line-numbered diff; summary returns one line per edit with the lines it landed on. Use summary for long or whole-file batches. A refusal reads the same either way."),
                    }, ConduitBridge.ShaderBatchEditCommand),
                new ConduitVerb("console-get-logs", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.Number("count", false) }, ConduitBridge.ConsoleGetLogsCommand),
                new ConduitVerb("console-clear-logs", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.ConsoleClearLogsCommand),
                new ConduitVerb("editor-application-get-state", ConduitTier.ThreadFree, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.EditorApplicationGetStateCommand),
                new ConduitVerb("editor-application-set-state", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Enum("state", new[] { "play", "stop", "pause", "resume", "unpause" }, true, null) }, ConduitBridge.EditorApplicationSetStateCommand),
                new ConduitVerb("editor-selection-get", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.EditorSelectionGetCommand),
                new ConduitVerb("editor-selection-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("target", true) }, ConduitBridge.EditorSelectionSetCommand),
                new ConduitVerb("editor-tag-list", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.TagListCommand),
                new ConduitVerb("editor-tag-add", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("tag", true) }, ConduitBridge.TagAddCommand),
                new ConduitVerb("editor-tag-remove", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("tag", true), ConduitParam.String("confirm", false) }, ConduitBridge.TagRemoveCommand),
                new ConduitVerb("editor-tag-rename", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("from", true), ConduitParam.String("to", true) }, ConduitBridge.TagRenameCommand),
                new ConduitVerb("editor-undo", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("confirm", false) }, ConduitBridge.UndoCommand),
                new ConduitVerb("editor-redo", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("confirm", false) }, ConduitBridge.RedoCommand),
                new ConduitVerb("editor-layer-list", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.LayerListCommand),
                new ConduitVerb("editor-layer-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[]
                    {
                        ConduitParam.String("indexOrName", true),
                        ConduitParam.String("name", true),
                        ConduitParam.String("confirm", false),
                    }, ConduitBridge.LayerSetCommand),
                new ConduitVerb("editor-layer-remove", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Authoring,
                    new[] { ConduitParam.String("indexOrName", true), ConduitParam.String("confirm", false) }, ConduitBridge.LayerRemoveCommand),
                new ConduitVerb("reflection-method-find", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("typeName", true), ConduitParam.String("memberName", false) }, ConduitBridge.ReflectionMethodFindCommand),
                new ConduitVerb("type-get-json-schema", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("typeName", true) }, ConduitBridge.TypeGetJsonSchemaCommand),
                new ConduitVerb("type-find", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("nameFragment", true),
                        ConduitParam.Enum("section", new[] { "members", "constants", "enum", "all" }, false, null),
                    }, ConduitBridge.TypeFindCommand),
                new ConduitVerb("udon-program", ConduitTier.Immediate, ConduitProjectScope.Worlds, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("targetOrAssetPath", true),
                        ConduitParam.Enum("section", new[] { "summary", "exports", "methods", "externs", "symbols", "raw" }, false, null),
                    }, ConduitBridge.UdonProgramCommand),
                new ConduitVerb("udon-program-audit", ConduitTier.Immediate, ConduitProjectScope.Worlds, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("scene", true), ConduitParam.String("typeNameFilter", false) }, ConduitBridge.UdonProgramAuditCommand),
                new ConduitVerb("udon-exposure", ConduitTier.Durable, ConduitProjectScope.Worlds, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("nameFragment", false, null, "(optional) name fragment to search for; required unless a mode is given", 1),
                        ConduitParam.Enum("mode", new[] { "types", "dump", "diff" }, false, "(optional) enumerate the whole registry instead of searching it"),
                        ConduitParam.String("path", false, null, "(optional) baseline file; required when mode is dump or diff", 1),
                    }, ConduitBridge.UdonExposureCommand, ApplyUdonExposureSchemaRules),
                new ConduitVerb("animation-clip-sample", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("clipPath", true),
                        ConduitParam.Number("timeSeconds", true),
                    }, ConduitBridge.AnimationClipSampleCommand),
                new ConduitVerb("animation-clip-sample-stop", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.AnimationClipSampleStopCommand),
                new ConduitVerb("package-add", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("packageNameOrUrl", true) }, ConduitBridge.PackageAddCommand),
                new ConduitVerb("package-list", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("offline", false) }, ConduitBridge.PackageListCommand),
                new ConduitVerb("package-remove", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("packageName", true) }, ConduitBridge.PackageRemoveCommand),
                new ConduitVerb("package-search", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("query", true) }, ConduitBridge.PackageSearchCommand),
                new ConduitVerb("screenshot-camera", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("scene", true),
                        ConduitParam.String("path", true),
                        ConduitParam.Number("width", false, "1280", null),
                        ConduitParam.Number("height", false, "720", null),
                        ConduitParam.String("cameraName", false),
                    }, ConduitBridge.ScreenshotCameraCommand),
                new ConduitVerb("screenshot-isolated", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.String("path", true),
                        ConduitParam.Number("width", false),
                        ConduitParam.Number("height", false),
                    }, ConduitBridge.ScreenshotIsolatedCommand),
                new ConduitVerb("screenshot-window", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("window", true), ConduitParam.String("path", false) }, ConduitBridge.ScreenshotWindowCommand),
                new ConduitVerb("editor-window-list", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("filter", false) }, ConduitBridge.EditorWindowListCommand),
                new ConduitVerb("editor-window-click", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("window", true), ConduitParam.String("label", true) }, ConduitBridge.EditorWindowClickCommand),
                new ConduitVerb("editor-window-controls", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("window", true), ConduitParam.String("filter", false) }, ConduitBridge.EditorWindowControlsCommand),
                new ConduitVerb("editor-window-overlays", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("window", true), ConduitParam.String("filter", false) }, ConduitBridge.EditorWindowOverlaysCommand),
                new ConduitVerb("editor-window-overlay-set", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("window", true),
                        ConduitParam.String("overlayIdOrName", true),
                        ConduitParam.Enum("aspect", new[] { "displayed", "collapsed", "floating" }, true, null),
                        ConduitParam.Enum("value", new[] { "true", "false" }, true, null),
                    }, ConduitBridge.EditorWindowOverlaySetCommand),
                new ConduitVerb("scene-tool-state", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.SceneToolStateCommand),
                new ConduitVerb("editor-window-key", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("window", true),
                        ConduitParam.String("key", true),
                        ConduitParam.EnumArray("modifiers", new[] { "shift", "ctrl", "alt", "cmd" }, false, "(optional) modifier keys, emitted in the order shift ctrl alt cmd"),
                    }, ConduitBridge.EditorWindowKeyCommand),
                new ConduitVerb("editor-window-close", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("window", true) }, ConduitBridge.EditorWindowCloseCommand),
                new ConduitVerb("profiler-start", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.ProfilerStartCommand),
                new ConduitVerb("profiler-stop", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.ProfilerStopCommand),
                new ConduitVerb("profiler-get-status", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.ProfilerGetStatusCommand),
                new ConduitVerb("profiler-capture-frame", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.ProfilerCaptureFrameCommand),
                new ConduitVerb("profiler-get-memory-stats", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.ProfilerGetMemoryStatsCommand),
                new ConduitVerb("profiler-get-rendering-stats", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.ProfilerGetRenderingStatsCommand),
                new ConduitVerb("profiler-get-script-stats", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.ProfilerGetScriptStatsCommand),
                new ConduitVerb("profiler-list-modules", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read, EmptyParams, ConduitBridge.ProfilerListModulesCommand),
                new ConduitVerb("profiler-enable-module", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("moduleName", true), ConduitParam.String("enabled", true) }, ConduitBridge.ProfilerEnableModuleCommand),
                new ConduitVerb("profiler-clear-data", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.ProfilerClearDataCommand),
                new ConduitVerb("profiler-save-data", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("path", true) }, ConduitBridge.ProfilerSaveDataCommand),
                new ConduitVerb("profiler-load-data", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("path", true) }, ConduitBridge.ProfilerLoadDataCommand),
                new ConduitVerb("profiler-record-start", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Integer("frames", false) }, ConduitBridge.ProfilerRecordStartCommand),
                new ConduitVerb("profiler-record-stop", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control, EmptyParams, ConduitBridge.ProfilerRecordStopCommand),
                new ConduitVerb("profiler-frame-hierarchy", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.Integer("topN", false, "15", null),
                        ConduitParam.Integer("threadIndex", false, "0", null),
                        ConduitParam.Integer("frame", false),
                    }, ConduitBridge.ProfilerFrameHierarchyCommand),
                new ConduitVerb("profiler-frames", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.Integer("count", false, "30", null),
                        ConduitParam.String("from", false, "-", null, 0),
                        ConduitParam.String("rows", false, "all", null, 0),
                        ConduitParam.String("counters", false),
                        ConduitParam.String("threads", false),
                    }, ConduitBridge.ProfilerFramesCommand),
                new ConduitVerb("profiler-compare", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("rangesA", true),
                        ConduitParam.String("rangesB", true),
                        ConduitParam.Integer("blockFrames", false, "10", null),
                        ConduitParam.Enum("what", new[] { "figures", "markers", "all" }, false, null),
                        ConduitParam.String("counters", false),
                        ConduitParam.String("threads", false),
                    }, ConduitBridge.ProfilerCompareCommand),
                new ConduitVerb("profiler-mark", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("label", true) }, ConduitBridge.ProfilerMarkCommand),
                new ConduitVerb("profiler-marks", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("action", false, "list", null, 0) }, ConduitBridge.ProfilerMarksCommand),
                new ConduitVerb("profiler-threads", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("frame", false, "-", null, 0), ConduitParam.String("filter", false) }, ConduitBridge.ProfilerThreadsCommand),
                new ConduitVerb("profiler-counters", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("frame", false, "-", null, 0), ConduitParam.String("filter", false) }, ConduitBridge.ProfilerCountersCommand),
                new ConduitVerb("profiler-markers", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("range", true),
                        ConduitParam.Integer("topN", false, "30", null),
                        ConduitParam.String("sort", false, "self", null, 0),
                        ConduitParam.String("thread", false),
                        ConduitParam.String("filter", false),
                        ConduitParam.Enum("scope", new[] { "game", "editor" }, false, null),
                    }, ConduitBridge.ProfilerMarkersCommand),
                new ConduitVerb("profiler-marker-timeline", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[]
                    {
                        ConduitParam.String("range", true),
                        ConduitParam.String("marker", true),
                        ConduitParam.String("thread", false),
                        ConduitParam.Enum("rows", new[] { "worst", "all", "none" }, false, null),
                    }, ConduitBridge.ProfilerMarkerTimelineCommand),
                new ConduitVerb("profiler-settings", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.String("settingsJson", false) }, ConduitBridge.ProfilerSettingsCommand),
                new ConduitVerb("profiler-isolate", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[]
                    {
                        ConduitParam.String("target", true),
                        ConduitParam.Enum("what", new[] { "object", "renderers", "component" }, false, null),
                        ConduitParam.String("componentType", false),
                        ConduitParam.Integer("cycles", false),
                        ConduitParam.Integer("phaseFrames", false),
                        ConduitParam.Enum("gpu", new[] { "off", "on" }, false, null),
                    }, ConduitBridge.ProfilerIsolateCommand),
                new ConduitVerb("profiler-wait-settled", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.Integer("maxSeconds", false, "30", null) }, ConduitBridge.ProfilerWaitSettledCommand),
                new ConduitVerb("profiler-memory-objects", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.Integer("topN", false, "20", null), ConduitParam.String("types", false) }, ConduitBridge.ProfilerMemoryObjectsCommand),
                new ConduitVerb("frame-debugger-capture", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.Integer("details", false, "0", null), ConduitParam.String("filter", false) }, ConduitBridge.FrameDebuggerCaptureCommand),
                new ConduitVerb("editor-focus", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Enum("action", new[] { "front", "restore" }, true, null) }, ConduitBridge.EditorFocusCommand),
                new ConduitVerb("profiler-select-frame", ConduitTier.Durable, ConduitProjectScope.Any, ConduitVerbKind.Control,
                    new[] { ConduitParam.Integer("frame", true) }, ConduitBridge.ProfilerSelectFrameCommand),
                new ConduitVerb("unity-tool-list", ConduitTier.Immediate, ConduitProjectScope.Any, ConduitVerbKind.Read,
                    new[] { ConduitParam.String("filter", false) }, ConduitBridge.UnityToolListCommand),
            };

            verbs.AddRange(entries);
        }

        #endregion
    }
}
