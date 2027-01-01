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
    /// Command catalogue: the canonical verb list, per-verb notes, project gating, and the help and commands renderers.
    /// </summary>
    internal static partial class ConduitBridge
    {
        /// <summary>Absolute path to the Unity project root (the folder that contains <c>Assets/</c>).</summary>
        /// <returns>Unity project root path, or an empty string when unavailable.</returns>
        private static string ProjectRootPath()
        {
            return Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
        }

        /// <summary>True when an embedded VPM package folder of the given id exists under <c>Packages/</c>.</summary>
        /// <param name="packageId">Package id folder name to look for under Packages.</param>
        /// <returns>True when the embedded package folder exists.</returns>
        private static bool HasEmbeddedPackage(string packageId)
        {
            return Directory.Exists(Path.Combine(ProjectRootPath(), "Packages", packageId));
        }

        /// <summary>True for any VRChat SDK project (Worlds or Avatars) - keyed off <c>com.vrchat.base</c>.</summary>
        internal static bool IsVrchatProject => HasEmbeddedPackage("com.vrchat.base");

        /// <summary>True only for VRChat Worlds projects (<c>com.vrchat.worlds</c> present) - Udon/ClientSim capable.</summary>
        internal static bool IsWorldsProject => HasEmbeddedPackage("com.vrchat.worlds");

        /// <summary>True only for VRChat Avatars projects (<c>com.vrchat.avatars</c> present).</summary>
        internal static bool IsAvatarsProject => HasEmbeddedPackage("com.vrchat.avatars");

        /// <summary>Human-readable label for the detected project kind, surfaced in status / project-info / the window.</summary>
        /// <returns>Detected project kind label.</returns>
        internal static string ProjectKindLabel()
        {
            if (!IsVrchatProject)
            {
                return "Unity (non-VRChat)";
            }

            return IsWorldsProject ? "VRChat Worlds (Udon/UdonSharp + ClientSim)" : "VRChat Avatars";
        }

        /// <summary>
        /// The pipe-free command signatures available in THIS project, generated directly from
        /// <see cref="ConduitVerbRegistry.EffectiveVerbs"/> so discovery and MCP schemas cannot drift.
        /// </summary>
        /// <returns>Project-appropriate command signature list.</returns>
        internal static List<string> EffectiveCommandSignatures()
        {
            List<ConduitVerb> verbs = ConduitVerbRegistry.EffectiveVerbs();
            var available = new List<string>(verbs.Count);
            for (int i = 0; i < verbs.Count; i++)
            {
                available.Add(verbs[i].FormatSignature());
            }

            return available;
        }

        /// <summary>Number of commands exposed in this project, after project-scope filtering.</summary>
        internal static int CommandCount => ConduitVerbRegistry.EffectiveVerbs().Count;

        /// <summary>
        /// Bumps the tools-epoch sentinel a stdio server watches. Called by
        /// <see cref="RefreshToolsOnScriptReload"/> after every script reload, and it announces nothing
        /// itself: the HTTP transport compares the catalogue revision it publishes at domain load against
        /// the one the previous domain left in the descriptor, and pushes notifications/tools/list_changed to
        /// every attached stream only when they differ, so a reload that touched no signature tells a client
        /// nothing. The mcp-refresh-tools verb is the on-demand form, through
        /// <see cref="AnnounceToolsOnDemand"/>.
        /// </summary>
        /// <returns>A confirmation line, or an error if the sentinel could not be written.</returns>
        internal static string BumpToolsEpoch()
        {
            try
            {
                Directory.CreateDirectory("Temp");
                File.WriteAllText(ToolsEpochPath, Guid.NewGuid().ToString("N"));
                // The count a client receives is the published catalogue's, not this verb count: conduit-run
                // and job_status are tools without being bridge verbs, so naming the verb count "tools" here
                // disagreed with the descriptor, with health, and with the list the client is about to load.
                return "Tools epoch bumped ("
                    + (ConduitMcpCatalog.IsPublished
                        ? ConduitMcpCatalog.ToolCount + " tools, " + CommandCount + " verbs"
                        : CommandCount + " verbs, catalogue not published yet")
                    + ").";
            }
            catch (Exception ex)
            {
                return "Failed to refresh MCP tools: " + ex.Message;
            }
        }

        /// <summary>
        /// The mcp-refresh-tools verb. A caller asked for a refresh, so every attached stream is told the tool
        /// list changed whether or not the revision moved, and the reply says how many took it. Zero means
        /// nobody was attached to tell, which is a fact about the clients rather than a failure here.
        /// </summary>
        /// <returns>How many streams were told, then the sentinel result.</returns>
        internal static string AnnounceToolsOnDemand()
        {
            var bumped = BumpToolsEpoch();
            var told = ConduitHttpTransport.AnnounceToolListChanged();
            return "Told " + told + " attached stream(s) the tool list changed. " + bumped;
        }

        /// <summary>
        /// Usage guidance for verbs that need the agent to pick the right tool up front. Surfaced in
        /// <c>help</c>, <c>commands</c>, and the published MCP tool catalogue descriptions.
        /// Project-conditional so it never references a tool the current project does not expose.
        /// </summary>
        /// <param name="verb">The command's leading verb.</param>
        /// <returns>A one-line note, or null.</returns>
        internal static string CommandNote(string verb)
        {
            switch (verb)
            {
                // Discovery entry points. Their notes deliberately name the tools that rank poorly on
                // keyword search (create-usharp, gameobject-tree, save-assets, scene-save) so a fresh
                // agent that searches for any of those still surfaces *this* directory tool, calls it,
                // and sees the full command list.
                case "commands":
                    return "Discovery: EVERY Unity editor + VRChat bridge tool as JSON (verb, args, note). In a new MCP session call unity-tool-list with NO filter first for the authoritative map, then search the exact verb name if no typed wrapper is exposed. Includes create-usharp, gameobject-tree, save-assets, scene-save and scene/asset/prefab/component/screenshot/profiler tools.";

                case "unity-tool-list":
                    return "Discovery: list all Unity editor + VRChat bridge tools. Call with NO filter at the start of a new MCP session for the authoritative map before tool search. Filters (any whitespace/comma term) narrow later. Finds exact verbs (create-usharp, gameobject-tree, save-assets, scene-save) that keyword search buries.";

                case "project-search":
                    return "Dependency-free project text search, off Unity's main thread. paths[]: files/dirs, default Assets, Packages, ProjectSettings. Default: case-sensitive UTF-8 literal over text-like extensions, honoring hierarchical .gitignore/.ignore/.rgignore. Options: extensions[] ([\"*\"]=all), ordered globs[] (! excludes), regex, caseSensitive, smartCase, word, wholeLine, multiline, dotAll, output (matches/files/count), context, beforeContext, afterContext, encoding (auto/UTF-8/16/32/ASCII/Latin-1), text (binary as text), includeMeta, includeHidden, respectIgnore, maxDepth, threads (0=auto, 1-64), maxResults, maxFileBytes, timeoutMs. Confined to project; generated folders and reparse points refused; all bounded; JSON reports workers, timing, truncation, timeout, scanned totals, matching files, optional total, results, up to 8 read errors.";

                case "project-files":
                    return "List project files without reading them (rg file enumeration). Same scope and options as project-search: paths[], extensions[], globs[], ignore files, includeMeta, includeHidden, respectIgnore, maxDepth, threads, maxResults, timeoutMs, same confinement and bounds. Returns sorted relative paths with traversal totals.";

                case "vrc-account-info":
                    return "VRChat SDK account/panel state, no credentials: logged in, display name, user id, canPublishAvatars/Worlds, build target, SDK Control Panel open.";

                case "vrc-build":
                    return "Build the world scene (Worlds) or selected/named avatar (Avatars, optional target, uses per-platform overrides) to a local bundle, no upload. Takes your session id (agent-session-list), where stages are reported. Answers immediately, NOT the result: builds run minutes across domain reloads; stages and PASSED/FAILED arrive in that session. Refuses if a build is running or session unreachable.";

                case "vrc-build-test":
                    return "Build and test the open scene (Worlds: launches/reloads test client) or selected/named avatar (Avatars: installs to local test list). Takes your session id, reports stages and PASSED/FAILED there. Optional target avatar. Uploads nothing.";

                case "vrc-build-publish":
                    return "Build and upload the selected/named avatar (BuildAndUpload, or MultiPlatform if optionsJson multiPlatform: true). Takes your session id, optional target, optional JSON {multiPlatform, useOverrides, copyrightAgreed}. Checks login, canPublishAvatars, name/thumbnail for new avatars and the copyright agreement BEFORE starting. Agreement not accepted this session and copyrightAgreed not true: REFUSES and returns the exact agreement text to show the user; pass true only after they confirm. Reports stages, upload progress and PASSED/FAILED to the session across reloads.";

                case "vrc-build-cancel":
                    return "Cancel an in-flight VRChat SDK upload via IVRCSdkBuilderApi.CancelUpload() and report the resulting buildState and uploadState read back from the builder.";

                case "vrc-test-last":
                    return "Reopen the LAST BUILD on disk in a test client without rebuilding (fast loop for an unchanged world). Takes your session id, reports like vrc-build. Refuses if no last build; uploads nothing.";

                case "vrc-build-state":
                    return "SDK's current build and upload state, selected avatar (Avatars), multi-platform state, and for Conduit builds: operation, requester, start time, last stage. For checking in; stages arrive on their own.";

                case "vrc-avatars":
                    return "List active VRC_AvatarDescriptors in the open scene: path, instance id, blueprintId, per-platform override count, which is selected in the SDK panel.";

                case "vrc-avatar-select":
                    return "Select an avatar GameObject (by path, name or instance id) in the VRChat SDK Control Panel's Avatar Builder via IVRCSdkAvatarBuilderApi.SelectAvatar, then read back SelectedAvatar to confirm.";

                case "vrc-avatar-info":
                    return "Fields and SDK state of the named/selected avatar: blueprintId, new/existing, name, description, visibility, primary/secondary styles, thumbnail, content warnings, author tags, platforms, fallback, overrides, copyright agreement status, publish permission. Read before vrc-avatar-set or vrc-build-publish.";

                case "vrc-avatar-set":
                    return "Write avatar metadata from flat JSON (optional trailing target): name, description, visibility/releaseStatus (private/public), thumbnailPath (checked on disk), tags[], contentWarnings[], primaryStyle, secondaryStyle, platforms[] (Windows/Android/iOS), blueprintId. All validated first; any invalid value refuses everything. Updates AvatarBuilderSessionState, and the live panel data if target is its selected avatar. Returns old -> new per field.";

                case "vrc-avatar-overrides":
                    return "Read or set per-platform avatar overrides (VRCPerPlatformOverrides). No overridesJson: read. JSON mapping Windows/Android/iOS to avatar GameObjects (path, name, id) sets; {} or null clears. Validates every platform and descriptor before mutating; reads back.";

                case "agent-session-list":
                    return "List this machine's agent sessions (process, status, cwd) and whether Conduit can report to each NOW, with reason (so 'no credential registered' differs from 'gone'). Gives the session id build verbs need. Names the client this call authenticated as, which can't replace the id: sessions of one harness share a client.";

                case "agent-notify":
                    return "Send one notice to a NAMED session, to exercise reporting without a long build. Pass your own session id (requests carry none; Conduit verifies reachability). Route depends on harness (registered address, or stream held by its plugin); not every harness has one, so REFUSED may mean no route (see agent-session-list), not misconfiguration. Reports ACCEPTED, REFUSED or UNCONFIRMED: accepted is transport only, NOT proof the agent saw it (harness may queue, hold, decline, expire, drop). Text is wrapped as out-of-band tool output granting no authority, so it can't read as an owner instruction.";

                case "vrc-world-info":
                    return "World fields an upload sends: name, description, capacity, recommended capacity, thumbnail, platforms, tags SPLIT BY KIND (content warnings, author, other; SDK keeps one flat list). These live in editor session state: survive reload, lost on restart (SDK design). Read before vrc-world-set.";

                case "vrc-world-set":
                    return "Write upload world fields from flat JSON: name, description, capacity, recommendedCapacity, thumbnailPath, tags[], contentWarnings[], debugAllowed. Warnings take tag (content_sex, content_adult, content_violence, content_gore, content_horror) or panel label; author tags given plain (auto-prefixed). Setting one tag KIND preserves others (shared list). All validated before storing: unknown field, capacity < 1, missing thumbnail or unknown warning refuses all. Reports old -> new read back. Content warnings are a moderation obligation (conduit-build-validation.md). Doesn't repaint an open Build panel (keeps its copy until rebuilt); uploads nothing.";

                case "vrc-validate":
                    return "'Will this build/upload?': runs VRChat SDK validations (scene on Worlds, named/selected avatar on Avatars), returns all alerts with object and instance id. First line is the verdict: only errors block; warnings, stats, infos advisory. READ ONLY: mentions Auto Fix, never presses it. Opens the Control Panel if closed (SDK needs it); if remote config still initialising, it says so: call once more.";

                case "create-usharp":
                    return "Author a NEW UdonSharp behaviour: writes the .cs and queues its UdonSharpProgramAsset link after compile. BLOCKS through compile and reload, returns the Console report; then the component can be added, do NOT poll status. Required for U# (script-update-or-create would get overwritten by a stub). Assets/ and project-local embedded packages only; registry, cache, external local refused.";

                case "script-update-or-create":
                    if (IsWorldsProject)
                    {
                        return "Create/overwrite a .cs (plain or UdonSharp) verbatim and import. NEW UdonSharpBehaviour: create-usharp first, then set body here; editing existing is always fine. Only a NEW plain-C# runtime MonoBehaviour is flagged (stripped from world uploads). Versions (after, and pre-edit of existing) saved in .conduit/history (file-history/file-restore); capture failure only warns. Byte-identical: no write/compile. BLOCKS through compile and reload, returns changes plus Console report: that is the verdict, do NOT reimport or read console after.";
                    }

                    return IsVrchatProject
                        ? "New and overwritten scripts get completed versions in .conduit/history, alongside pre-edit versions of existing files. file-history reads these versions and file-restore can move backwards or forwards. Capture failures warn without blocking the edit. Byte-identical requests do not write or compile. Create or overwrite a C# script (.cs) and import it; multi-line content is written verbatim. A NEW plain-C# runtime MonoBehaviour is stripped from VRChat world uploads (only Udon runs at runtime), so it won't ship - use create-usharp for runtime logic. The import this performs IS the compile trigger, so NEVER follow this verb with reimport: the second request compiles the same change twice and arrives while the first compile is still running, which is what makes it time out."
                        : "Create or overwrite a C# source file and block through import and compilation. New and overwritten scripts get completed versions in .conduit/history alongside existing files' pre-edit versions; use file-history and file-restore to move backwards or forwards. History failures warn without blocking the edit; byte-identical requests do not write or compile.";

                case "script-update-or-create-batch":
                    return "MANDATORY to create or whole-file rewrite SEVERAL .cs: ONE atomic call, ONE compile. files = JSON array [{\"assetPath\":\"Assets/...cs\",\"content\":\"...\"}] (or project path of a hand-written .json for batches over the call limit). Enforced before any write: no Play Mode; paths .cs under Assets/ or project-local embedded package (shaders: shader-update-or-create); no duplicates; Worlds: a BRAND-NEW UdonSharpBehaviour is refused (use create-usharp-batch first; overwriting existing is fine). History snapshots (.conduit/history), rollback on I/O failure, BOMs preserved, identical entries skipped (all identical: no compile). U# watcher suppressed, one import batch, read hashes recorded so udon-batch-edit works at once. BLOCKS through compile/reload, returns per-file evidence and report; do NOT reimport or poll.";

                case "create-usharp-batch":
                    return "MANDATORY for SEVERAL new UdonSharp behaviours: one folder plus comma-separated names, ONE atomic call, ONE compile. E.g. create-usharp-batch Assets/MyPack/Runtime | OvenDoor, OvenTimer. A name may be a full Assets/... or Packages/<embedded-id>/... path, overriding the folder. All validated first: existing, unwritable path, invalid class name or batch collision refuses everything; mid-batch failure rolls back. One behaviour or relink: create-usharp. Assets/ or project-local embedded packages only. BLOCKS through compile/reload, returns evidence and report; do NOT poll. U# watcher suppressed then restored.";

                case "assets-importer-get":
                    return "Read IMPORTER settings (textureType, spriteMode, compression, maxTextureSize, mips), unreachable via assets-modify/assets-get-data. Any imported asset (texture, model, audio, font). Printed names are exactly what assets-importer-modify accepts: call FIRST rather than guess or edit .meta.";

                case "assets-importer-modify":
                    return "Write IMPORTER settings and reimport, e.g. PNG to UI sprite: assets-importer-modify Assets/Icons/Foo.png | {\"m_TextureType\": 8, \"m_SpriteMode\": 1, \"m_AlphaIsTransparency\": 1}. Serialized names (m_TextureType); .meta spelling (textureType) accepted. PNG imports as m_TextureType 0, unusable by uGUI Image; assets-modify writes the Texture2D, not the importer. All parsed before writing; unknown name refuses all and lists names. Returns before/after. Call assets-importer-get first.";

                case "udon-batch-edit":
                    return "STOP, READ FIRST. Send the edits ARRAY ITSELF, each item exactly an Edit call: file_path, old_string, new_string, replace_all. Rejected as malformed = YOUR escaping is wrong (array sent as string, unescaped quote/backslash/control char), never size: fix and resend the SAME batch whole here. NEVER work around this tool: no script building the batch, no string holding the array, no splitting into several calls, no shell/python file edit (an agent did and the owner had to clean up). For batches over your harness's per-call limit only, pass the project path of a .json array written by hand (never script-generated), still one call; the tool has NO size limit. MANDATORY for editing existing .cs (never filesystem tools): N exact replacements over N files, atomic, ONE compile. C# only (shaders: shader-batch-edit, works in Play Mode). report: full (default, line-numbered diffs) or summary (one line per edit; use for long batches; file-history <path> | <pre-edit revision> | diff shows changes); history lines, compile report and refusals are the same. Enforced: files under Assets/ or project-local embedded package (registry/cache/external refused); each read via script-read this session (partial is enough) and unchanged; old_string byte-exact (line endings tolerated), unique unless replace_all; old==new and overlaps refused; ONE failure refuses ALL, naming edit index and lines. Can't create files (create-usharp / script-update-or-create). Versions kept in .conduit/history (file-history/file-restore; history failure only warns). BLOCKS through compile/reload, returns evidence and report; do NOT poll. U# watcher suppressed then restored.";

                // Editor-lifecycle verbs - keyword-rich notes so tool search surfaces them by intent
                // (e.g. "compile", "console errors", "save scene"), not just exact verb names. Without a
                // note the generated MCP tool description is bare boilerplate and ranks poorly among 100+ tools.
                case "status":
                    return "Editor lifecycle: compiling, importing, in/entering play, idle, or pending U# link. Poll ONLY after a compile no verb started (filesystem edit, focus auto-refresh). NOT after refresh, domain-refresh, create-usharp, delete-usharp, .cs/.dll/.asmdef reimport or .cs assets-delete: they block and return the report; polling just queues and times out.";

                case "play":
                case "stop":
                case "toggleplay":
                    return "Enter/leave Play Mode. Returns only after the EnteredPlayMode/EnteredEditMode callback (across reload) with final status; no separate state poll.";

                case "pause":
                case "resume":
                case "togglepause":
                    return "Pause/resume Play Mode. Returns after the Paused/Unpaused callback with final status; refused outside Play Mode; no separate poll.";

                case "editor-application-set-state":
                    return "Action-form editor lifecycle control accepting play, stop, pause, resume, or unpause. It uses the same deferred settled-state response as the dedicated lifecycle verbs, so do not issue a separate state poll after it.";

                case "assets-prefab-close":
                    return "Close the active Prefab Mode stage without a modal. The optional save flag defaults to true; pass false explicitly to discard stage changes. A failed save aborts the close and returns the error.";

                case "assets-prefab-save":
                    return "Save the active Prefab Mode stage through Unity's full stage lifecycle, including clearing its internal dirty state so a later close does not open a save-confirmation modal.";

                case "reimport":
                    return "Compile/import for what auto-refresh misses (.dll, .asmdef, native plugin, FIRST import of a file added under Assets/ outside the editor): name one touched .cs/.dll/.asmdef. NOT needed after udon-batch-edit. Use once instead of assets-refresh/refresh: one U# reimport recompiles all U#, no plugin/asset reload. NOT reliable for new serialized fields missing from reflection (domain-refresh). No separate import verb: naming an unknown file/folder imports it synchronously. Reply read back from AssetDatabase: type, name, guid, new or known.";

                case "editor-window-list":
                    return "Open editor windows with screen rects. Gives exact type names for clicking and converts screenshot positions to window-local ones for editor-window-click.";

                case "editor-window-click":
                    return "PRESS a button in any editor window BY LABEL ('Connect', 'Apply'), no screenshot/coordinates: real MouseDown/Up, window hit testing decides. Ambiguous label refused with candidates; append #index. 'x y' also accepted if position known.";

                case "editor-window-overlays":
                    return "List a Scene view's OVERLAYS (Tools, Tool Settings, View Options, Grid and Snap, Orientation, AI Navigation, Light Settings, Physics Debug): id, name, shown/collapsed/floating. Separate from IMGUI and element tree, so absent from editor-window-controls unless displayed.";

                case "editor-window-overlay-set":
                    return "Show, hide, collapse or float a Scene view overlay. Reports before/after. Hidden overlays keep settings.";

                case "scene-tool-state":
                    return "Scene view tool/snap state: active tool (Move/Rotate/Scale/Rect/Transform), pivot mode/rotation, handle position/rotation, grid snap and move/rotate/scale increments, grid and gizmos visibility. From editor state, not overlays.";

                case "editor-window-controls":
                    return "LIST controls in an editor window (buttons, labels, foldouts, help boxes) with labels, GUIStyle, rects. IMGUI windows (inspectors, custom tools) via draw instructions: no screenshot. Find what's clickable, then editor-window-click by label.";

                case "editor-window-key":
                    return "Send a key press (with optional shift/ctrl/alt/cmd modifiers) to an open editor window, for text fields, list navigation, and window shortcut keys. Pair with editor-window-click to focus a field first.";

                case "editor-window-close":
                    return "CLOSE an editor window (same selector as editor-window-list/controls). Closing a DOCKED TAB is not reversible: removed from the SAVED layout, user must re-place it (result says if docked). Close only windows you opened; test on a floating utility panel, never the user's docked layout. Unsaved windows refused (modal prompt would block). Reports type/title; says STILL OPEN if close failed (checked by instance id).";

                case "delete-usharp":
                    return "Delete a UdonSharp behaviour: .cs AND its UdonSharpProgramAsset (matched by sourceCsScript, not name). BLOCKS through compile/reload, reports both. Plain C# or non-script: assets-delete.";

                case "assets-prefab-unpack":
                    return "Unpack a scene prefab INSTANCE into plain GameObjects (to derive a variant by direct editing). Modes: outermost (default, nested stay linked) or completely. Child target resolves to instance root; refused if not an instance or Prefab Mode open. Reports source prefab, mode, nested instances still linked.";

                case "domain-refresh":
                    return "Script domain reload without full asset refresh. Use when component reflection misses newly added serialized fields. Refused in Play Mode; answers after reload.";

                case "find-by-component":
                    return "Find by component: every GameObject (incl. inactive) in one scene with that type (short/full name). scene required (name, path or scene-list-opened index; loaded; ambiguous refused with candidates). In Prefab Mode searches the prefab stage and says so. Use instead of dumping scene-tree.";

                case "set-reference":
                    return "Set or clear ('null') a component's serialized Object field to a scene object/component or asset (Assets/...), via SerializedProperty + U# proxy sync so scene-local and sub-asset (sprite) refs persist. Not UnityEvents, value fields or arrays.";

                case "unity-event-get":
                    return "Read a UnityEvent field (e.g. Button.m_OnClick) via SerializedProperty: each persistent call's target, method, mode, call state, args. Trust this over EditorJsonUtility.";

                case "unity-event-set-string":
                    return "Set one persistent UnityEvent string listener, e.g. Button.m_OnClick -> UdonBehaviour.SendCustomEvent(\"_EventName\"). Explicit listener component selector so Udon targets aren't silently wrong.";

                case "assets-refresh":
                case "refresh":
                    return "HEAVY full AssetDatabase.Refresh (reloads native plugins, reimports stale). BLOCKS through compile/reload, returns report; no status poll. Not for normal script edits, even multi-file (use 'reimport <touched-script>'); only for external filesystem changes or broad add/delete.";

                case "console-get-logs":
                    return "Read recent Unity Console log entries - errors, warnings, exceptions, and messages. Use to check for compile errors or runtime output after a change.";

                case "console-clear-logs":
                    return "Clear all Unity Console log entries.";

                case "save-assets":
                    return "Save all modified (dirty) assets to disk (AssetDatabase.SaveAssets). Persist asset/material/prefab changes.";

                case "scene-save":
                    return "Save the open scene(s) to disk. Persist scene hierarchy and GameObject edits.";

                case "save-scenes":
                    return "Save ONE scene (required: name, path or scene-list-opened index; loaded, has path; ambiguous refused with candidates), others untouched. Reports Unity's save result. scene-save with no argument saves all.";

                case "gameobject-tree":
                    return "One GameObject and descendants as recursive JSON (no throwaway script). Whole scene: scene-tree. Add 'names' for an indented name-only tree when you want structure; JSON carries full transform/metadata per node.";

                case "scene-tree":
                    return "One scene's hierarchy. scene required (name, path or scene-list-opened index; loaded; ambiguous refused with candidates). Rows: path, active, transform, components. 'names': indented name-only, one per row, '[off]' inactive, says children hidden by depth. Optional maxDepth (default 12), any order: 'scene-tree VehicleTest 4 names'.";

                case "assets-get-data":
                    return "Read an asset's serialized data/contents by asset path, GUID, or instance ID.";

                // Animator authoring family. Notes are keyword-rich (animator controller, state
                // machine, blend tree, animation clip, avatar mask, NPC locomotion) so intent
                // searches surface the right verb among 140+ tools.
                case "animator-create":
                    return "Create an AnimatorController for Animators (NPCs, props, UI). Entry to animator-* family: parameters, layers, masks, states, sub-state machines, transitions, blend trees. Assign with set-reference.";

                case "animator-get":
                    return "COMPLETE AnimatorController graph as JSON: parameters, layers (weight/blending/mask/ikPass), recursive state machines, states, motions, blend trees, transitions with conditions. The honest read-back (assets-get-data can't traverse it).";

                case "animator-parameter-set":
                    return "Add a controller parameter (float/int/bool/trigger) or update an existing one's default value. Type changes are refused (they silently break conditions/blend trees referencing the parameter).";

                case "animator-layer-set":
                    return "Add or configure a layer by name: defaultWeight, blendingMode (Override/Additive), avatarMask, ikPass, syncedLayerIndex. Handles copy-on-read array; reports old -> new.";

                case "animator-mask-create":
                    return "Create an AvatarMask (.mask) asset for partial-body animation layers (e.g. upper-body-only NPC gestures). Configure humanoid body parts and generic transform paths inline or later with animator-mask-set.";

                case "animator-state-set":
                    return "Add/update a state (sub-state machines as SM/State): motion, speed(+parameter), mirror(+parameter), cycleOffset(+parameter), timeParameter, writeDefaultValues, ikOnFeet, tag, position, makeDefault. Parameter modifiers validated first.";

                case "animator-transition-add":
                    return "Add transition: state->state/SM/Exit, AnyState->state/SM, Entry->state/SM, SM->state/SM/Exit. Options JSON: conditions (validated incl. mode vs type), exit time, duration, offset, interruption. Edit with animator-transition-set/-remove (from | to[#index]).";

                case "animator-blendtree-set":
                    return "Build a blend tree (1D, 2D directional/cartesian, Direct) as a state's motion (NPC locomotion). Children: clips or nested trees with thresholds/positions/timeScale/mirror; blend parameters must be Floats. Persisted as controller sub-assets.";

                case "animation-clip-create":
                    return "Create an AnimationClip (.anim) asset; optional settings JSON (frameRate, loopTime, mirror, events) applies in the same call. Author curves with animation-clip-set-curve.";

                case "animation-clip-set-curve":
                    return "Set, replace or remove ONE AnimationClip curve: float (position/rotation/scale, blend shapes, material floats, m_IsActive) or object refs (sprite/material swaps, keys carry \"reference\" asset paths). null keys removes. targetPath relative to Animator root.";

                case "animation-clip-get":
                    return "Read an AnimationClip's authoring view as JSON: frameRate, length, loop settings, every float and object-reference curve binding with key counts, and animation events.";

                case "animator-transition-set":
                    return "Change ONE transition's settings by from/to state names; several between a pair: append #N to destination (Idle#1), else ambiguous is refused. optionsJson: only fields to change. Read current values with animator-get.";

                case "animator-transition-remove":
                    return "Delete ONE existing transition, addressed exactly as animator-transition-set addresses it, including the #N destination suffix when several transitions share a destination.";

                case "assets-material-set-shader":
                    return "Move a material to another shader (name or path); only route, assets-modify can't reach m_Shader. Reports textures carried, DROPPED (no slot), empty new slots, and stale keywords the new shader ignores (renders flat though wired). Optional comma-separated keyword list replaces keywords.";

                case "assets-material-set-texture":
                    return "Assign a Texture/RenderTexture to a material's named texture property (e.g. _VideoTex). Targeted import, no full refresh.";

                case "assets-prefab-instantiate":
                    return "Instantiate a prefab, LINKED, into the required loaded scene (name, path, index). parent must be in that scene else refused, nothing created; accepts root, scene, none, null, empty for root; keeps prefab LOCAL pose. position: 3 numbers, applied as WORLD after parenting (set-position is LOCAL). Returns JSON with instance id.";

                case "animation-clip-sample":
                    return "Pose an AnimationClip on a live object at a time, no play mode; reports each driven binding's value. Pose stays (capture with scene-view-frame/screenshot-scene), resample freely. WARNS on curve paths the object lacks. Leaves ANIMATION MODE, where other edits get reverted: exit with animation-clip-sample-stop.";

                case "animation-clip-sample-stop":
                    return "Leave animation mode, restoring posed values (says if nothing was posed). Call when done sampling: edits made meanwhile get reverted.";

                case "type-find":
                    return "Check a type EXISTS before assuming not: bare call lists loaded types containing the fragment, with assembly. After a pipe, on one type: constants (const/static with values, private too; null static is an answer), enum (members with numbers, decodes serialized ints), members (public instance), all. Nested types use +, e.g. VRC.SDKBase.Networking+SyncType.";

                case "udon-program":
                    return "What an UdonSharp behaviour COMPILED TO (Udon assembly). After a pipe: summary (default), exports, methods, externs, symbols, raw. Use EXTERNS when behaviour differs from source: engine calls per method. A method in methods but not exports can't be raised by Udon (a fake entry point). Target: scene object, program .asset or .cs. Cached per compile; never compiled is reported.";

                case "udon-program-audit":
                    return "Every UdonSharp behaviour in the required loaded scene: entry points, extern and method counts, flags PER-FRAME entries (_update, _lateUpdate, _fixedUpdate, _postLateUpdate), from compiled assembly. Finds real frame cost (dispatched even if empty). Optional case-insensitive type filter.";

                case "udon-exposure":
                    return "Authoritative answer to whether Udon can call something, from SDK node definitions (no compile probes); covers events (Event_OnPlayerJoined), types (Type_...), methods. Lists definitions containing the fragment. Registry strips dots from type names; dotted type-find output also matches. Names are exact extern spellings as udon-program prints. No match = not exposed under that name. Also enumerates: | types (overview: types with definition counts, events by name), | dump <path> (sorted baseline), | diff <path> (added/removed vs baseline; dump once per SDK version). Empty fragment with a section = whole registry.";

                case "scene-view-pick":
                    return "Raycast through a scene view pixel: nearest hit path, world point, normal, distance. TOP-LEFT pixel origin like screenshot-scene; pass image size if it differs from live view. Tests colliders AND meshes (says which); triggers crossed and reported, not picked. Syncs physics first. Turns a screenshot spot into a world position.";

                case "gameobject-component-add":
                    return "Add a component of a given type to a GameObject in the scene.";

                case "reparent-object":
                    return "Reparent a scene object, or to root (root, scene, none, null, /, empty). parent: instance id, /Root/Child, unambiguous name or SceneName:/Root/Child across loaded scenes. KEEPS WORLD position (local numbers change; set-position writes LOCAL). Refuses self/own child; ambiguous lists matches. Reports old and new path.";

                case "gameobject-set-parent":
                    return "The same operation as reparent-object, through the same handler and with the same rules for parent, world position and refusals. See that verb.";

                case "gameobject-remove-missing-scripts":
                    return "Remove MonoBehaviours with unresolved scripts from target and children (Unity refuses to save such prefabs; gameobject-component-destroy can't reach them). Reports count per object, or that none found.";

                case "set-position":
                case "set-rotation":
                case "set-scale":
                    return "Write one transform vector (3 numbers) on a scene object (instance id, path, name, SceneName:/Path; ambiguous refused). LOCAL values (localPosition/localEulerAngles degrees/localScale), offsets from parent, unlike assets-prefab-instantiate (WORLD position); reparent-object keeps WORLD pose. Reports local before/after, plus world position after set-position.";

                case "head":
                    return "Console entries from the OLDEST end, in full with stack traces, each tagged #n. The counterpart to tail: use it when the first thing that went wrong matters more than the last, since a cascade's real cause is at the top.";

                case "tail":
                    return "Console entries from the NEWEST end, in full with stack traces, each tagged #n. The usual first read after a change; head is the counterpart when the first failure matters more than the last.";

                case "summary":
                    return "Console counts by severity with the most recent entries condensed to one line each, for deciding whether anything needs reading in full before spending a tail on it.";

                case "select":
                    return "Select an asset in the Project window and ping it, so the next screenshot or manual look lands on the right thing. Changes the editor selection; it does not open or modify the asset.";

                case "screenshot-scene":
                    return "Capture the SCENE view (editor camera, gizmos) to png; reports path. screenshot-game is the play counterpart. With scene-view-pick, pixel -> world position.";

                case "screenshot-game":
                    return "Capture the GAME view to png; reports path and camera. scene required (name, path, index): its MainCamera else first enabled one, independent of active scene. Needs game view rendering (edit mode: what it shows).";

                case "game-view-click":
                    return "Send a synthetic mouse click at a pixel of the game view, for driving runtime UI in play mode. Coordinates are game-view pixels, not screen pixels.";

                case "game-view-focus":
                    return "Give the game view keyboard focus inside the editor, as clicking it would. game-view-key does not need it: it posts to the game view's own window.";

                case "scene-view-state":
                    return "Read the scene view camera's current pivot, rotation, size and projection, which is what every other scene-view verb moves. Read this before and after a move rather than assuming where the camera ended up.";

                case "scene-view-pivot":
                    return "Move the point the scene view camera orbits around, in world coordinates. The camera keeps its direction and distance, so this slides the whole view.";

                case "scene-view-rotation":
                    return "Set the scene view camera's orientation as Euler degrees, keeping its pivot and distance.";

                case "scene-view-size":
                    return "Set the scene view's size value, which is how far the camera sits from its pivot - larger pulls back. scene-view-state reads the current one.";

                case "scene-view-pan":
                    return "Slide the scene view camera across its own right and up axes, moving the pivot with it.";

                case "scene-view-orbit":
                    return "Turn the scene view camera around its pivot by a yaw and a pitch in degrees, keeping its distance.";

                case "scene-view-zoom":
                    return "Multiply the scene view's distance from its pivot by a factor: below 1 moves in, above 1 pulls out.";

                case "scene-view-move":
                    return "Fly the scene view camera along its own right, up and forward axes, taking the pivot with it.";

                case "scene-view-frame":
                    return "Point the scene view at one object and pull back far enough to fit it, the same as pressing F on it. The fastest way to get a named object on screen before a screenshot.";

                case "scene-view-align":
                    return "Snap the scene view to a straight-on axis view - front, back, left, right, top, bottom - or back to the angled iso view, keeping the current pivot.";

                case "find-object":
                    return "Resolve one scene object (id, path, name, SceneName:/Root/Child or SceneName:Name, all loaded scenes): path, scene, id. Ambiguous refused listing [id] Scene:/path. Gets a stable id and confirms a name is unique.";

                case "create-empty":
                    return "Create an empty GameObject (Transform only) in the required loaded scene (ambiguous refused), optional parent (id, path, name, SceneName:/Path, root/scene/none/null) which must be in that scene, else refused.";

                case "rename-object":
                    return "Rename a scene object (target as find-object). Names are DATA, written exactly with case. Changes its scene path.";

                case "set-sibling-index":
                    return "Move one object up or down among its siblings under the same parent, which is what decides draw order for UI and the order children appear in the hierarchy. Index 0 is first.";

                case "vrc-menu":
                    return "Read or drive ClientSim's in-play VRChat menu: status reports whether it is open, open and close move it, and accept-warning dismisses the warning panel that otherwise swallows the next input. Play mode only.";

                case "vrc-input":
                    return "Press one input in play mode: jump, run, use, grab, drop, crouch, prone, menu, release-mouse. Phase down, up or press; hold = down then up later. ClientSim isn't the VRChat client: only proves the handler runs (conduit-testing.md).";

                case "vrc-stance":
                    return "Put the local player into standing, crouching or prone in play mode, which is what changes their eye height and what a height-gated trigger sees.";

                case "vrc-drive":
                    return "Walk the local player in play mode: forward/strafe axes, turnDegPerSec, optional seconds (auto-stop; else held until vrc-drive-stop).";

                case "vrc-teleport":
                    return "Put the local player at a WORLD position in play mode, optionally facing a yaw in degrees. The instant way to reach a far part of a world without driving there.";

                case "vrc-look":
                    return "Aim the local player's view at an ABSOLUTE yaw and pitch in degrees. vrc-look-delta is the relative form; ClientSim clamps pitch to its own limit rather than the client's (conduit-vrc-input.md).";

                case "vrc-look-delta":
                    return "Turn the local player's view BY a yaw and pitch in degrees from where it currently points, which is the shape to use when nudging aim rather than setting it.";

                case "vrc-look-at":
                    return "Aim the local player's view at a scene object or a world point, so a test does not have to work out the angles. Takes a target the same way other verbs do, or three numbers as a point.";

                case "animation-clip-set":
                    return "Change an AnimationClip's settings (frame rate, loop time, loop pose, wrap), not curves (animation-clip-set-curve). Only named JSON fields change.";

                case "animator-parameter-remove":
                    return "Delete one parameter from an AnimatorController by name. Conditions on transitions that referenced it do not follow it out, so read the graph back with animator-get afterwards.";

                case "animator-layer-remove":
                    return "Delete one layer from an AnimatorController, by name or by index, taking its state machine with it. Layer indexes shift afterwards, so address later layers by NAME rather than by a number read before the removal.";

                case "animator-mask-set":
                    return "Write an AvatarMask's settings: which humanoid body parts it allows and which transform paths it includes. The mask is what decides how much of a layer's animation actually reaches the rig.";

                case "animator-state-remove":
                    return "Delete one state from a layer's state machine, addressed by its path within that machine. Transitions into and out of it go with it.";

                case "animator-statemachine-set":
                    return "Create or update a sub state machine inside a layer, addressed by its path. Sub machines are how a large graph stays readable; animator-state-set puts states inside one.";

                case "animator-statemachine-remove":
                    return "Delete one sub state machine from a layer, by path, taking the states and transitions inside it with it.";

                case "assets-copy":
                    return "Duplicate an asset THROUGH the editor (own guid, proper import); outside copies cause duplicate guids and broken refs.";

                case "assets-create-folder":
                    return "Create one project folder under an existing parent, registered with the asset database rather than just made on disk.";

                case "assets-delete":
                    return "Delete asset/folder via editor (clears .meta). BLOCKS through compile for compiled paths. Contents unreadable afterwards: read first if needed.";

                case "assets-find":
                    return "Search assets with Unity filter syntax (name word, t:Material, l:Label), optional folder; returns paths. Same as the Project window.";

                case "assets-find-built-in":
                    return "List BUILT-IN assets (default materials, meshes, fonts); no project path, so assets-find can't see them.";

                case "assets-material-create":
                    return "Create a new material asset on the named shader. assets-material-set-shader retargets an existing one and assets-material-set-texture fills its texture slots.";

                case "assets-modify":
                    return "Write named serialized fields on an asset; unnamed keep values. NOT material shader or shader properties: use assets-material-set-shader / -set-texture (this verb can't warn).";

                case "assets-move":
                    return "Move or rename an asset THROUGH the editor, which carries its guid so every existing reference follows it. Moving the file outside Unity instead breaks every reference to it.";

                case "assets-prefab-create":
                    return "Save a scene object as a new prefab, object becomes linked instance. Edit via assets-prefab-open, not the instance (overrides only).";

                case "assets-prefab-open":
                    return "Open a prefab in PREFAB MODE, given either the asset path or a scene instance of it. This is the only place prefab edits reach the asset itself; close with assets-prefab-close, which saves by default.";

                case "assets-shader-get-data":
                    return "A shader's real property table (name, kind, default), what material writes must match; don't guess _MainTex.";

                case "assets-shader-list-all":
                    return "List every shader loaded in the project with its name as materials reference it, optionally filtered. Use it to find the exact shader name assets-material-create and assets-material-set-shader expect.";

                case "object-get-data":
                    return "One object's serialized data as JSON (asset, GameObject, or id: a component id reads the component). Nested refs return instanceID 0, untrustworthy: read with gameobject-component-get (conduit-bridge-authoring.md).";

                case "object-modify":
                    return "Write named serialized properties on any object, same writer as gameobject-component-modify: refs from instanceID/guid/path; reports before/after per field, warns on changed fields not named.";

                case "file-history":
                    return "Read Conduit's source version history (read-only, creates nothing). No revision: newest-first time, operation, client, job id, hashes; revision: verified content or view=diff vs current. currentSha256 guards file-restore. Covers .cs/.shader/.hlsl/.cginc/.compute in Assets and project-local embedded Packages. state: before-attempted-write vs after-write (bytes saved, not compile success); isCurrent marks matches. One ZIP/Deflate pack per source (not Git); legacy loose snapshots readable, migrate keeping ids; identical consecutive versions reused. Stored in .conduit/history; invalid UTF-8 as contentBase64. Defaults versionsPerFile=20, maxBytes=268435456 (.conduit/history/settings.json), oldest pruned first; window slider up to 1024 MiB, not below current usage.";

                case "file-restore":
                    return "Restore a file-history revision to its existing path, exact bytes, .meta kept. Requires expectedCurrentSha256; refuses changed target, corrupt snapshot, unsupported/deleted/redirected/registry/cache/external path or identical no-op, before writing. Any retained version. Current and restored bytes both captured (history failure only warns). Atomic then import: C# blocks through compile, refused in Play Mode; shaders work in Play Mode and return the compiler verdict like shader-batch-edit.";

                case "script-read":
                    return "Read a C#/shader source, optional line range, numbered. A partial read satisfies udon-batch-edit/shader-batch-edit read-before-edit; read just the region.";

                case "shader-update-or-create":
                    return "Create/overwrite a .shader/.hlsl/.cginc/.compute and import; WORKS IN PLAY MODE (hot-reload). Creates folders, saves versions in .conduit/history (file-history/file-restore), identical bytes not written. Returns the compiler VERDICT (Unity prints nothing on success): every reached shader (for an include, all users) compiled in every pass/stage/kernel, no keywords and each tested keyword, errors/warnings by file, line, variant; ShaderLab parse errors and unused includes are said. Final: do NOT reimport or read console. Partial change: shader-batch-edit.";

                case "shader-batch-edit":
                    return "MANDATORY to edit existing .shader/.hlsl/.cginc/.compute (never filesystem tools). Same payload/rules as udon-batch-edit: edits array of {file_path, old_string, new_string, replace_all} (or hand-written .json path for oversize batches), files script-read this session and unchanged (partial ok), byte-exact unique match unless replace_all, one failure refuses all. Versions saved in .conduit/history. WORKS IN PLAY MODE (hot-reload, no domain reload). Returns per-edit evidence and compiler VERDICT: every reached shader (include: all users) in every pass/stage/kernel, no keywords and each tested keyword, by file, line, variant; ShaderLab errors and unused includes said. Final: no reimport or console read. C#: udon-batch-edit.";

                case "script-delete":
                    return "Delete a C# script and its .meta through the editor. BLOCKS through the resulting compile, and any component still referencing it becomes a missing script that only gameobject-remove-missing-scripts can clear.";

                case "scene-create":
                    return "Create a new scene asset at a project path and open it. For a VRChat world the new scene still needs its descriptor and spawn set up before it will build (conduit-assets-prefabs.md).";

                case "scene-get-data":
                    return "One loaded scene's settings and root hierarchy as JSON to a depth, with per-object values (scene-tree is lighter). Unloaded or ambiguous refused (candidates listed).";

                case "scene-open":
                    return "Open a scene: single (default, closes others), additive (multi-scene), unloaded (in Hierarchy, not loaded; already there is reported, not reopened).";

                case "scene-set-active":
                    return "Set ACTIVE scene (decides lighting settings, not where creations land: they take scene). Already active is reported; unloaded refused. Unloading the active scene moves the role: re-check after scene-unload.";

                case "scene-unload":
                    return "Unload one scene: keep (default, Unity Unload Scene, stays greyed) or remove. Refuses the only loaded scene. Unsaved: untouched unless changes=save (failed save closes nothing) or discard.";

                case "game-view-key":
                    return "Press/hold/release a key in the running game as UnityEngine.Input reads it (e.g. game-view-key W 3). Windows editor, play mode; posts to the game view window, works without focus. press (default): hold seconds (0 = shortest readable, 2 frames), auto-release, returns at once; down holds till up. UnityEngine.KeyCode names, any case: letters, digits, F1-F15, arrows, editing keys, Space, Return, Escape, Tab, Backspace, L/R Shift/Control, keypad, punctuation; Alt refused. Keys released on play end and before reload.";

                case "gameobject-create":
                    return "Create a GameObject (empty or Cube, Sphere, Capsule, Cylinder, Plane, Quad) in the required loaded scene, optional parent in same scene else refused. primitive/parent as named args.";

                case "gameobject-destroy":
                    return "Destroy one scene object and everything under it. Registered with undo, so editor-undo can revert it, unlike asset deletion.";

                case "gameobject-duplicate":
                    return "Copy one scene object with its children and components, as Ctrl+D does, placing the copy beside the original under the same parent. gameobject-duplicate-multi makes several at once.";

                case "gameobject-find":
                    return "Resolve and report one scene object (id, path, name, SceneName:/Path; ambiguous refused), same lookup as all targets. Confirms uniqueness.";

                case "gameobject-modify":
                    return "Change ONE property: name, tag, layer, active, position, rotation, scale. position/rotation are WORLD, scale local; reports before/after in world and local. Layer by name or index; user layers 22-31 by NUMBER (VRChat restores reserved names; conduit-layers.md).";

                case "gameobject-component-get":
                    return "A component's serialized values as JSON with object REFERENCES resolved: the reliable way to read refs.";

                case "gameobject-component-destroy":
                    return "Remove one component from a scene object. A component whose script no longer resolves cannot be reached here and needs gameobject-remove-missing-scripts instead.";

                case "gameobject-component-list-all":
                    return "List every component TYPE the editor can add, optionally filtered by name. Use it to find the exact type name gameobject-component-add expects before guessing at a spelling.";

                case "editor-selection-set":
                    return "Set the editor's selection to one object, which is what the inspector shows and what a manual look or screenshot will be about. Does not modify the object.";

                case "editor-tag-add":
                    return "Define a new tag in project settings. A duplicate, or an empty name, is a SILENT no-op rather than an error, so read editor-tag-list back rather than trusting the call to have added one.";

                case "editor-tag-remove":
                    return "Delete a tag (repeat with confirm). Carriers become Untagged, unlisted: to CHANGE a tag use editor-tag-rename, never remove+add.";

                case "editor-tag-rename":
                    return "Rename a tag in place; objects follow (stored as table entry). Safe way; remove-then-add silently untags.";

                case "editor-layer-set":
                    return "Name a layer slot (index or current name); confirm required if occupied (changes every mask's meaning). VRChat restores its reserved layers (conduit-layers.md).";

                case "editor-layer-remove":
                    return "Clear a layer slot's name, repeated with confirm. Objects on that layer STAY on that layer number - only the name goes - and a mask built from the name afterwards silently resolves to layer 31.";

                case "editor-undo":
                    return "Undo Unity's top entry: first NAMES it, acts only when repeated with confirm (can't inspect after). Stack shared with editor, so top is often not ours; group label set at open, not reflecting merges. Asset/file ops aren't undoable: undo after a script write reverts what came BEFORE.";

                case "editor-redo":
                    return "Re-apply the last reverted undo group, naming it first and changing nothing until repeated with confirm. The same partial coverage applies as for editor-undo.";

                case "reflection-method-find":
                    return "List a type's CONSTRUCTORS and METHODS by reflection: params, static, public, OBSOLETE (with obsoleteMessage naming replacement, since callers never see the warning), return. Includes statics and all constructors type-find omits; constructors named '.ctor' (memberName filters), returnType = produced type. Read real call shape before coding.";

                case "type-get-json-schema":
                    return "Emit a JSON schema for a type's serializable fields, which is the shape a modify verb's JSON payload has to match for that type.";

                case "package-add":
                    return "Add a package by registry name or URL to the manifest. BLOCKS through download/import/compile; result is the verdict. package-search for exact names.";

                case "package-list":
                    return "List the packages this project actually resolved, with versions and where each came from. Pass offline to read the cached manifest without contacting the registry.";

                case "package-remove":
                    return "Remove a package from the project manifest by name. BLOCKS through the resulting compile, and anything in the project still referencing its types will fail to compile afterwards.";

                case "package-search":
                    return "Search the Unity registry for packages matching a query, reporting each one's exact name and latest version. The name it returns is what package-add expects.";

                case "screenshot-camera":
                    return "Render a camera to png. scene required; cameraName (refused if no enabled one) else MainCamera/first enabled, named in reply. No play mode, views undisturbed.";

                case "screenshot-isolated":
                    return "Render ONE object on its own to a png, with everything else hidden, so its shape and materials can be looked at without the rest of the scene in the way.";

                case "screenshot-window":
                    return "Capture an editor window (Inspector, Project, custom tool) to png as drawn. <window>: type/title per editor-window-list. Default Temp/Conduit/Screenshots/<Type>.png, absolute path returned, not imported. Repainted from own buffer: correct even behind other apps; editor pixel scale, includes tab strip. Docked window behind another tab refused. Costs image tokens: prefer editor-window-controls for labels/rects.";

                case "profiler-enable-module":
                    return "Toggle a Profiler module by display name; reports state before and read back. Already set is said; unknown refused with names; unconfirmed reported not applied. Opens Profiler window if none (says so). Off module records nothing (empty, not zero): GPU Usage must be on for GPU time in profiler-frames.";

                case "profiler-list-modules":
                    return "List the Profiler window's modules in its own order with each one's active state as the window reads it back. These are the names profiler-enable-module takes. Opens the Profiler window when none is open, and says so.";

                case "profiler-frames":
                    return "Per-frame figures from buffered frames. cpuMs: whole frame incl. editor. mainWorkMs/renderWorkMs: shippable main/render self time, minus editor, profiler (Profiler.*, GPUProfiler.*) and waits (Idle, WaitForJobGroupID, Semaphore.WaitForSignal, Gfx.WaitForGfxCommandsFromMainThread, etc): judge cost by these. gpuMs null without GPU sample (GPU Usage off, newest 1-2 frames); that module adds ~0.8 ms render work, counted as overhead. Also batches, SetPass, draws, triangles, vertices, shadow casters, GC bytes. mean/median/sd/n per figure, rows per frame unless rows=none. count (default 30, max 1000), from: frame number or profiler-mark label, - = newest. counters section picks counters (none; see profiler-counters), threads section picks threads (profiler-threads); missing figure warned. Long ranges take a moment (readMs). Compare stretches with profiler-compare, not means by eye.";

                case "profiler-compare":
                    return "Is the difference between buffered ranges A and B real? Range start..end (frame or mark label); join with + (a1..a2+a3..a4) to interleave states so slow drift hits both sides (A/A check needed on moving scenes). what: figures (default, as profiler-frames, counters/threads sections), markers (per-thread self time, main+render, biggest differences, how many provable), all. Consecutive frames correlate (spikes, GC), so ranges split into blockFrames blocks (default 10); 95% interval of B-A from block means (Welch). distinguishable only if it excludes zero, whatever means say. Buffered, non-overlapping; record in one play session, alternate if possible; validate with A/A (should be indistinguishable). Judge by mainWorkMs, renderWorkMs, gpuMs, not cpuMs.";

                case "profiler-mark":
                    return "Label the newest buffered frame so profiler-frames/compare/markers/marker-timeline take label..label. Mark each state start/end. Reused label moves (old named). Labels last the editor session, survive reload, die when frame leaves buffer (profiler-marks). Letters, digits, . _ -, never a number.";

                case "profiler-marks":
                    return "List the profiler-mark labels with their frames and whether each frame is still buffered (action list, the default), or remove them all (action clear).";

                case "profiler-threads":
                    return "Threads of a buffered frame. No filter: main/render with indices, groups with counts (numbered workers merged). Name/group fragment lists index, name, group; * all. frame: number/label, - = newest. Names feed profiler-frames/compare/markers/marker-timeline; indices feed profiler-frame-hierarchy.";

                case "profiler-counters":
                    return "Counters in a buffered frame (~160: memory, physics, rendering, file, audio). No filter: categories with counts; name/category fragment or * lists raw values (ns, bytes). frame: number/label/-. Names feed profiler-frames/compare counters section.";

                case "profiler-markers":
                    return "Total every marker over a range on one thread (default Main Thread), mean per frame: self/total CPU and GPU ms (GPU zero without GPU Usage), garbage, calls, draws, worst frame self ms, frame count. Editor/profiler/wait markers excluded (noiseSelfMsPerFrame); Conduit's own (ItsRenji Conduit) too (conduitSelfMsPerFrame, conduitGcBytesPerFrame; main thread only while profileEditor on). range start..end; sort self/total/gpu/gc/calls/draws/max; filter = name contains. scope editor: editor work by marker (update hooks, repaints; game = noise), only recorded with profileEditor on (profiler-settings).";

                case "profiler-marker-timeline":
                    return "One marker frame by frame on a thread (default Main Thread): self time and garbage mean/median/spread/worst/count, default 10 worst frames each plus gaps between heaviest-garbage frames (periodic bursts show); rows all/none. Missing marker counts zero. Exact name; similar names listed if absent.";

                case "profiler-settings":
                    return "Read profiler settings: frameCount, deepProfiling, allocationCallstacks (GC alloc stacks), profileEditor (editor work broken down vs one EditorLoop, separating editor cost), memory record mode, enabled/recording, buffered range. JSON writes frameCount (300-2000), deepProfiling, allocationCallstacks, profileEditor; all validated first, unknown key refuses all, deepProfiling refused in play, read back with mismatch warnings.";

                case "profiler-isolate":
                    return "Cost of one object in play mode: toggles what (whole object default, renderers, or one component type in next section) off/on, waits until frames stop trending (profiler-wait-settled test), records, restores and reads back, compares like profiler-compare (diff = cost as found, 95% intervals, figures and markers). Default 3 cycles, 90 frames/phase. Starts recording if off, gpu enables GPU Usage; both restored. Phase still trending after 30 s ends unmeasured. Reply when done or via job_status. One run at a time; other changes pollute.";

                case "profiler-wait-settled":
                    return "Wait until frames stop trending; returns time taken and settled frame. Settled = positive evidence: two newest windows (each >=1 s and 3 blocks) differ under 5% on main and render work (block medians, 95% intervals). Provable difference = trending; too wide = inconclusive, windows grow to 2 then 4 s; indistinguishable alone isn't accepted. Use after changes, before profiler-mark. Recording must be on; changes nothing. settled false: still trending at maxSeconds (default 30, max 300).";

                case "profiler-memory-objects":
                    return "Memory of all loaded objects of given types (default Texture, Mesh, AudioClip, Material, AnimationClip, Shader, Font; any type, comma-separated): count, editor-only share, largest with origin (project asset path, scene/runtime, or hidden editor object absent from builds).";

                case "frame-debugger-capture":
                    return "Frame Debugger capture of one frame: counts by type, drawn objects (top 40 paths + rest) with events/draws, draws by top two hierarchy levels (byGroup, e.g. /Systems/Traffic), render passes, and for first details draw events (filter = name fragment): shader, pass, light mode, vertex/index/instance counts, render target, batch-break reason (counted). Needs editor in front and window, play paused: on Windows it records foreground, brings editor up, opens window unfocused, pauses, captures, resumes, restores Frame Debugger state, closes its window, returns foreground, reporting each. Elsewhere editor must already be front. Replies when done; each detail needs its own rendered frame.";

                case "editor-focus":
                    return "front: bring editor to OS foreground, recording previous window; restore: give it back. Unity renders nothing in background (stale canvases/Inspector/window shots): front, capture, restore. Reports before/after. Windows only.";

                case "profiler-get-rendering-stats":
                    return "Live stats of last drawn frame: batches, draws, SetPass, triangles, vertices, shadow casters, static/dynamic/instanced batches, RT changes/count, visible skinned meshes, texture memory, screen size, editor active, graphics device. Updates only while editor renders (front: editor-focus). For stretches: profiler-frames.";

                case "profiler-select-frame":
                    return "Select a buffered frame in the Profiler window (like clicking). Reports selection before/after (-1 = following newest) and counters. Frame numbers = window's Frame labels, as all profiler verbs.";

                case "profiler-save-data":
                    return "Write the captured profiler frames to a file, so a recording survives a domain reload or can be compared against a later one.";

                case "profiler-load-data":
                    return "Load a previously saved profiler capture back into the profiler window, replacing what is held. The way to compare a recording against one taken earlier.";

#if CONDUIT_PROBUILDER
                case "probuilder-shape-create":
                    return "One parametric ProBuilder shape in the required loaded scene. optionsJson: shape params plus name, parent (same scene), position, pivot (center/corner); all have defaults. cube/prism: size; cylinder: radius, height, sides, heightCuts; arch: angle, radius, width, depth, radialCuts; etc. Marked lightmap STATIC by default (non-static silently missing from bake); static false for moving geometry. Returns path, id, counts, static flags.";

                case "probuilder-mesh-get":
                    return "ProBuilder mesh structure: face/vertex/triangle counts, selection; faces section: index, submesh, smoothing group, auto UV; colors section: per-face colors in the form probuilder-vertex-color-set TAKES (from linear). Face INDEXES address all verbs and shift on add/remove: re-read after edits.";

                case "probuilder-select":
                    return "Set selected faces (all, none, or indexes by comma/space), used by face verbs without explicit list. Same selection as ProBuilder toolbar.";

                case "probuilder-face-extrude":
                    return "Extrude faces by distance (local units, negative = inward). faces: all, selected (default), index list. method: vertex-normal (default, as Extrude Faces, stays connected), face-normal (own direction, connected), individual (own direction, split apart). Returns added and counts.";

                case "probuilder-face-delete":
                    return "Delete faces (all, selected default, list), leaving holes uncapped. Refuses deleting all (use gameobject-destroy).";

                case "probuilder-subdivide":
                    return "Subdivide faces by edge midpoints (denser mesh before shaping). faces defaults to ALL.";

                case "probuilder-uv-set":
                    return "Set face AUTO UV: only named settingsJson fields: scale, offset (2 numbers), rotation (deg), fill (Fit/Stretch/Tile), anchor (None + 9 positions), useWorldSpace, flipU, flipV, swapUV. Validated before writing. MANUAL-UV faces skipped and counted (probuilder-uv-project makes faces manual).";

                case "probuilder-uv-project":
                    return "Re-project face UVs (fixes stretching after extrude/rotate): box (nearest axis, general), sphere (around center), planar. Writes coordinates: UV0 faces become manual, so probuilder-uv-set can't reach them (project first, then hand-adjust). channel default uv0; uv2 = LIGHTMAP (no manual flag; probuilder-lightmap-uvs regenerates).";

                case "probuilder-uv-split":
                    return "Split vertices' UVs into own island (Split UVs), so moving them doesn't drag neighbors. vertices default selection. UVs only.";

                case "probuilder-uv-collapse":
                    return "Collapse the named vertices' UVs onto ONE coordinate - the UV editor's Collapse UVs. vertices defaults to the current selection. It edits UVs only; positions do not move.";

                case "probuilder-uv-sew":
                    return "Sew close UVs into one island (Sew UVs). distance in UV space (0-1); open seam needs a LARGER distance, not another call. vertices default selection. UVs only.";

                case "probuilder-uv-stitch":
                    return "Auto Stitch one face's UVs to another's along their shared edge (two face indexes that SHARE AN EDGE); failure passed on as refusal. UVs only.";

                case "probuilder-uv-flip":
                    return "Flip U/V of vertices' UVs around the selected UVs' bounds center (stays in place), split first like the editor action. vertices default selection. UVs only.";

                case "probuilder-uv-transform":
                    return "Move/rotate/scale UVs (editor gizmo; Conduit's math, ProBuilder ApplyUVs). settingsJson: offsetU, offsetV, rotation (deg), scaleU, scaleV, all default no-op; empty request REFUSED. Scale/rotate about selected UV bounds center, offset last. Shared UVs move together unless split first. Reads back, reports how many held.";

                case "probuilder-uv-mode":
                    return "Switch faces AUTO/MANUAL UVs. Decides if edits SURVIVE: auto recomputes on every refresh, so returning to auto DISCARDS hand edits; manual blocks probuilder-uv-set. Reports manual count before/after. faces default selection.";

                case "probuilder-uv-fit":
                    return "Fit vertices' UVs into 0-1 square (recover drifted islands). Under 3 vertices REFUSED. vertices default selection. Reads back how many held (auto-UV would regenerate). UVs only.";

                case "probuilder-face-material":
                    return "Assign material to faces. Each distinct material = submesh = DRAW CALL (slot count reported; keep low to batch, conduit-rendering-cost.md).";

                case "probuilder-smoothing-set":
                    return "Faces into a smoothing group: same NON-ZERO group shades continuous, 0 = hard edges. Shading only: confirm by screenshot.";

                case "probuilder-grow-selection":
                    return "Grow face selection to touching faces; optional angle (deg) limits spread (flat panel stays within corner).";

                case "probuilder-select-loop":
                    return "Select FACE loop (end to end) or ring (across) through given/selected faces. Edge versions (probuilder-select-edge-loop/-ring) are DIFFERENT operations.";

                case "probuilder-select-edge-loop":
                    return "Select edge loop through edges: pairs '0-1, 2-3' or 'faces:0,1', default current. reach whole (default) or iterative (neighbors only, step outward). Needs matching topology; none on triangulated surfaces is reported. Sets edge selection; no geometry change.";

                case "probuilder-select-edge-ring":
                    return "Select edge ring CROSSING edges (parallel band an edge loop cuts). Same grammar/reach as probuilder-select-edge-loop. Sets edge selection; no geometry change.";

                case "probuilder-select-flood":
                    return "Spread the selection across every face reachable without crossing an edge sharper than the angle, which is how one continuous surface gets picked out of a shape. The default angle is 30 degrees.";

                case "probuilder-bevel-edges":
                    return "Bevel edges by amount (local units). edges: selected (default), pairs '0-1, 2-3', or 'faces:0,1' (all their edges). Too-wide amount refused, reported unchanged.";

                case "probuilder-insert-edge-loop":
                    return "Insert edge loop around the ring of named edges (controlled division on box/cylinder, follows topology). New edges selected. Rings only across quads; triangle fan changes nothing.";

                case "probuilder-fill-hole":
                    return "Cap open holes (closed loops of OPEN edges). vertices = search area, default ALL (caps every hole); probuilder-select-hole previews. Winding from loop, unordered fallback; uncappable counted.";

                case "probuilder-select-hole":
                    return "List open holes (edges as pairs) and select them, no geometry change; shows what fill-hole caps / extrude-edges can pull. vertices default all.";

                case "probuilder-set-collider":
                    return "Make solid collision: adds MeshCollider if none, isTrigger false, ProBuilder collider tint. No ColliderBehaviour (plain C#, STRIPPED on VRChat upload): turn Renderer off yourself before upload.";

                case "probuilder-set-trigger":
                    return "Make trigger: MeshCollider if none, isTrigger true, forced CONVEX (concave triggers silently never fire), trigger tint. No TriggerBehaviour (STRIPPED on upload): turn Renderer off yourself before upload.";

                case "probuilder-cut":
                    return "Cut a face along a path (Cut tool; ProBuilder classifies points and rebuilds). points 'x y z, ...' LOCAL, 2+, after the pipe. Repeat first point to cut a CLOSED shape (shape plus surrounding ring). face: selection, exactly one. Edge points cut between (AddedOnEdge); interior paths get connected to face vertices. Reply shows point classification. Face indexes shift: re-read.";

                case "probuilder-insert-vertex-in-face":
                    return "Add a vertex INSIDE one face (re-triangulated; Cut does this per click, repeat to walk a cut). point: 3 LOCAL numbers. Keep the extra edges (merging faces breaks geometry). Point off face changes nothing.";

                case "probuilder-insert-vertex-on-edge":
                    return "Split an edge (pair 0-1) at a LOCAL point; reports landed (projected) position. Even spacing/many edges: probuilder-subdivide-edges.";

                case "probuilder-select-material":
                    return "Select all faces using a material (before retexture or draw-call cut); returns indexes. Unused material leaves selection. No geometry change.";

                case "probuilder-vertex-color-set":
                    return "Paint vertex color (prototyping zones). color: #rrggbb, #rrggbbaa, name, 'r g b' 0-1, or clear (drops array). Faces write own vertices (crisp edge); 'vertices:0,1' / 'edges:0-1' also write coincident twins (blends). elements default whole mesh. Linear projects store linear. Visible only with a vertex-color shader; reply names the material.";

                case "probuilder-select-vertex-color":
                    return "Select faces with ANY vertex color found on the named ones (8-bit compare, <1/255 equal). No color array is reported (assign with probuilder-vertex-color-set). No geometry change.";

                case "probuilder-select-smoothing-group":
                    return "Select faces sharing smoothing group with named ones; ungrouped match nothing, and says so (probuilder-smoothing-set groups). No geometry change.";

                case "probuilder-offset-elements":
                    return "Move vertices behind elements (vertex list, 'faces:0,1', 'edges:0-1, 2-3') by 3 LOCAL numbers. Indexes hold; collision doesn't follow (probuilder-colliders-rebuild).";

                case "probuilder-shrink-selection":
                    return "Shrink face selection by dropping perimeter faces. No geometry change. Would empty it: refused, kept.";

                case "probuilder-face-merge":
                    return "Merge 2+ faces into one n-gon (simplify dense surfaces); probuilder-triangulate if triangles needed.";

                case "probuilder-face-detach":
                    return "MOVE faces off (Detach Faces). to: gameobject (default, separate object) or submesh. Detaching every face to object refused. Indexes shift on both.";

                case "probuilder-face-duplicate":
                    return "COPY faces (Duplicate Faces). to: gameobject (default) or submesh. To give a one-sided surface a back: probuilder-face-duplicate-flip.";

                case "probuilder-face-duplicate-flip":
                    return "Add in-place copy of faces with normals REVERSED (one-sided walls/banners visible from behind). No new object or submesh.";

                case "probuilder-extrude-edges":
                    return "Extrude OPEN edges (plane grows wall, hole gains rim). edges: selected (default) or pairs '0-1, 2-3'. asGroup (default true, connected skirt), allowNonManifold (default false; needed for edge between two faces). Unextrudable leaves mesh unchanged and says so.";

                case "probuilder-subdivide-edges":
                    return "Add vertices ALONG edges, shape unchanged (grip for extrude/bevel/loop). subdivisions default 1, max 32. edges: selected or pairs '0-1, 2-3'.";

                case "probuilder-collapse-vertices":
                    return "Merge vertices into ONE. to: center (default) or first. Needs 2+; returns surviving index.";

                case "probuilder-connect-vertices":
                    return "New edge across a face between its vertices, splitting it. Must share face, not already joined; else unchanged and says so.";

                case "probuilder-flip-face-edge":
                    return "Flip the diagonal of a QUAD (fixes crease/shading), no vertex moves. Triangles/n-gons count as unflipped.";

                case "probuilder-flip-normals":
                    return "Reverse the winding of faces, the fix for geometry that renders inside out or is invisible from the side you are standing on. Counts do not change, so judge the result from a screenshot rather than from the report.";

                case "probuilder-conform-normals":
                    return "Make neighbor faces agree with the majority facing direction (fix inverted parts). Default WHOLE mesh.";

                case "probuilder-recalculate-normals":
                    return "Recompute normals and tangents (fix shading). Smoothing groups decide soft edges: set first with probuilder-smoothing-set.";

                case "probuilder-to-quads":
                    return "Pair triangles into quads (better to edit/subdivide); unpaired left. Default whole mesh.";

                case "probuilder-triangulate":
                    return "Split faces into triangles (some exporters/ops need it). Not reversed by to-quads: keep a quad version if editing.";

                case "probuilder-vert-weld":
                    return "Weld vertices within a radius (closes extrude/detach seams). Reports before/after, or nothing close. Default whole mesh.";

                case "probuilder-vert-split":
                    return "Separate vertices that currently share a position, which is what lets two faces move apart at a shared corner. The opposite of probuilder-vert-weld.";

                case "probuilder-vert-translate":
                    return "Move vertices by LOCAL offset; face selection implies its vertices. Judge by screenshot (counts unchanged). Exact position: probuilder-vert-set-position.";

                case "probuilder-vert-set-position":
                    return "Move vertex to EXACT position (writes whole COINCIDENT GROUP, count reported, avoids tearing). space local (default) or world. Different positions named: REFUSED (use probuilder-collapse-vertices). Indexes hold.";

                case "probuilder-xray":
                    return "Read/set ProBuilder X-Ray (fades hidden handles). No arg reads. EDITOR-WIDE, no target, persisted preference. Only affects scene view while handles drawn, never mesh/build.";

                case "probuilder-edge-bridge":
                    return "Bridge two OPEN edges (each 'a,b' vertex indexes from probuilder-mesh-get) with a face. Edge with faces both sides refused.";

                case "probuilder-edge-connect":
                    return "Edge loops through chosen faces via edge midpoints (probuilder-subdivide on a few faces).";

                case "probuilder-set-pivot":
                    return "Move pivot: center, selection (selected faces' middle), or 3 WORLD numbers. Geometry stays put; only rotation/scaling change.";

                case "probuilder-freeze-transform":
                    return "Bake transform scale into mesh (localScale 1, same look). Non-uniform renderer scale skews lighting and breaks batching: freeze before bake/upload.";

                case "probuilder-lightmap-uvs":
                    return "Rebuild mesh for shipping and by default GENERATE LIGHTMAP UVS (no UV2 = skipped by bake even if static; need both). Reports UV2 count. nolightmap skips UVs.";

                case "probuilder-colliders-rebuild":
                    return "Rebuild colliders to match geometry (edits don't update them: walk-through walls). Says if no collider.";

                case "probuilder-cleanup":
                    return "Remove degenerate triangles and unused vertices, which accumulate through extruding, merging and deleting. Reports the counts removed, and says nothing needed removing rather than claiming a clean-up that did nothing.";

                case "probuilder-validate":
                    return "Read-only mesh faults: degenerate triangles, non-contiguous faces, material slots/null first, lightmap UVs, GI contribution. Run before bake/upload: catches no UV2 / non-static (render fine, unlit).";

                case "probuilder-merge-objects":
                    return "Merge ProBuilder objects into the first (fewer draw calls); splits past vertex limit, reports count. SOURCES remain: gameobject-destroy once verified.";

                case "probuilder-mirror-objects":
                    return "Mirror across axes (e.g. -1 1 1 = X). duplicate (default, copy) or inplace. Winding corrected: check by screenshot.";

                case "probuilder-export":
                    return "Export mesh, scene object stays editable. mesh (default)/prefab: project asset, auto path. obj (with .mtl), ply (vertex colors), stl-ascii/stl-binary (triangles only, binary much smaller) need path. Inside project imported, outside not (reply says). No save dialog.";

                case "probuilder-strip":
                    return "Strip ProBuilder components to plain MeshFilter/Renderer: renders and builds, NO probuilder verb reaches it again. Only when finished; for reusable copy use probuilder-export.";

                case "probuilder-bezier-create":
                    return "Bezier tube (pipe, cable, handrail, tunnel) in the required loaded scene. points 'x y z, ...' LOCAL, 2+, after pipe. Tangents computed to pass THROUGH points (BezierShape keeps them, tweak via gameobject-component-get/-modify). radius 0.5, columns 16 (min 3), rows 8, smooth true, closeLoop false, material, static, parent (same scene), position. No lightmap UVs: probuilder-lightmap-uvs before bake.";

                case "probuilder-poly-create":
                    return "Extrude a FOOTPRINT (L-rooms, floor plans) in the required loaded scene: name, outline 'x y z, ...' after pipe, extrude depth (default 1), flipNormals, holes (ARRAY of point strings, cut through: doors, windows), material path, static. Collinear/self-intersecting outline or hole outside it: refused. With holes, validate reports the two caps non-contiguous (expected). No lightmap UVs: probuilder-lightmap-uvs.";

                case "probuilder-ize":
                    return "Convert ordinary mesh (import/primitive) to editable ProBuilder in place. quads (default true), smoothing (from normals, true), smoothingAngle (deg, 1). Refuses existing ProBuilder or non tri/quad topology. Source ASSET untouched (new mesh); lightmap UVs lost: probuilder-lightmap-uvs.";

                case "probuilder-fit-to-size":
                    return "Scale GEOMETRY to exact bounds (e.g. '4 3 0.2'), not transform (distorts children/colliders). Shape-tool objects: sets authored size and regenerates; zero X/Z clamped 0.001; reports MEASURED. Then probuilder-colliders-rebuild.";

                case "probuilder-lightmap-static":
                    return "ContributeGI static on (default)/off. Without it renders but SKIPPED by bake (probuilder-validate finds it). shape-create already sets it; for others (e.g. probuilder-ize). Says if unchanged, warns if no lightmap UVs.";

#endif

                case "entry":
                    return "Console entries IN FULL by number ('entry 12', 'entry 3,7 12'). Numbers from summary/head/tail/grep, absolute (#1 oldest) until console cleared. Triage first, pay stack traces only where needed. Out of range reported individually.";

                case "grep":
                    return "Console entries whose MESSAGE contains text (case-insensitive, ignores stack frames), one numbered line each. Full: 'entry <n>'.";

                case "gameobject-duplicate-multi":
                    return "Duplicate one GameObject N times like Ctrl+D (prefab links, overrides kept), each from the ORIGINAL. Returns all with instance ids, leaves them selected. Max 512.";

                case "gameobject-component-modify":
                    return "Modify serialized component fields from flat {\"field\": value} JSON via SerializedProperty: MonoBehaviours, U# proxies AND native components (Collider.m_IsTrigger, Rigidbody, RectTransform). Object refs from instanceID/guid/path; ref ARRAYS from JSON array (e.g. {\\\"_craftRoots\\\": [{\\\"instanceID\\\":123}, \\\"Assets/Thing.prefab\\\", null]}), all resolved first so one bad element applies nothing; value arrays likewise. Each field read back: set (old -> new), already-at-value or not applied; warns on unknown and unnamed changed fields; 'nothing changed' means it. NOT UnityEvents (unity-event-set-string) or dotted paths.";

                case "menu":
                    return "Execute a Unity Editor menu item by its path (e.g. 'File/Save Project', 'Assets/Reimport').";

                case "assets-replace-references":
                    return "Repoint every reference from one asset to another in the required loaded scene (or open prefab stage). Old asset + sub-assets count as one; each field gets the matching representation (e.g. baked Sprite to PNG Sprite sub-asset). All resolved first: any unsatisfiable field refuses all, naming what's offered. Preview with assets-find-references.";

                case "assets-orphans":
                    return "Report-only: assets under a folder no scanned file references by GUID. NEVER deletes or calls safe: WIP is legitimately unassigned; Resources/runtime paths and scenes (roots) reported out of scope. scanRoot narrows the sweep.";

                case "assets-find-references":
                    return "Reverse references: GameObjects in the required loaded scene (or open prefab stage) whose components use an asset (material, sprite, mesh, clip, script), with component and field. Answers 'what uses this' without scene dumps or GUID grep.";

                case "gameobject-component-list":
                    return "Components ON one GameObject (type, instance id, enabled); -list-all lists types project-wide. Check before gameobject-component-get/-modify/set-reference.";

                // Spike-hunting workflow: record-start (bracket a reproduction) -> record-stop (find the spike
                // frames + GC/draw-call profile) -> frame-hierarchy (attribute the worst frame to a script).
                // Notes are keyword-rich so a search for "frame spike", "lag", "stutter", "GC", "draw calls",
                // or "which script is slow" surfaces them among the many bridge tools.
                case "profiler-start":
                    return "Enable Unity profiling and open the Profiler window. Answer it with profiler-stop when the measurement is done.";

                case "profiler-stop":
                    return "Disable Unity profiling AND turn the Profiler window's Record off, reporting both states as read back. Record must not be left on: the editor layout saves it and turns recording back on every time Unity opens.";

                case "profiler-get-status":
                    return "Read whether profiling is enabled ('enabled') and whether the Profiler window's Record is on ('recording'), plus binary-log and play-mode context. Both must read false before a measurement is reported as finished.";

                case "profiler-record-start":
                    return "Rolling per-frame capture for SPIKES/hitches/stutter/lag: main ms, GC alloc, draws, batches, tris, verts in ring buffer (default 2000, read only by profiler-record-stop summary; marks, compare and per-frame reads only see Profiler history, historyFrames <= 2000). Turns Profiler window Record on, remembers prior state. Play mode, call, REPRODUCE, then profiler-record-stop. Counters advance only in play.";

                case "profiler-record-stop":
                    return "Stop capture, restore profiler/Record state; main-thread distribution (mean/median/p95/p99/max, fps) and worst SPIKE frames with GC alloc and draws/geometry (GC vs rendering). Frames stay readable; attribute with profiler-frame-hierarchy.";

                case "profiler-frame-hierarchy":
                    return "Attribute a spike to a SCRIPT/marker: picks worst recent frame by REAL cost (self time minus EditorLoop, Mono.JIT, Profiler.*, GPUProfiler.*, vsync/gfx waits Idle, WaitForJobGroupID, Semaphore.WaitForSignal, Gfx.WaitForGfxCommandsFromMainThread; anything under EditorLoop filed there). Returns real markers by self time with GC bytes and calls, realCostMs vs frameTimeMs, excludedMarkers. Needs buffer (profiler-start/record-start) and recent repro. [topN] (max 1000; realMarkerCount, topNReturned) [threadIndex] (0 = main, see profiler-threads) [frame] (that one instead).";

                default:
                    return null;
            }
        }

        /// <summary>
        /// Renders the effective command list as human-readable help text.
        /// </summary>
        /// <returns>Formatted command help text.</returns>
        private static string RenderHelp()
        {
            var sb = new StringBuilder();
            sb.Append("Commands (").Append(ProjectKindLabel()).Append("):");
            foreach (string sig in EffectiveCommandSignatures())
            {
                sb.Append(Environment.NewLine).Append("  ").Append(sig);
                int space = sig.IndexOf(' ');
                string note = CommandNote(space < 0 ? sig : sig.Substring(0, space));
                if (note != null)
                {
                    sb.Append(Environment.NewLine).Append("      -> ").Append(note);
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Renders the effective command list as machine-discoverable JSON.
        /// </summary>
        /// <returns>JSON array of command verbs, arguments, and optional notes.</returns>
        private static string RenderCommandsJson()
        {
            var signatures = EffectiveCommandSignatures();
            var sb = new StringBuilder();
            sb.Append('[');
            for (int i = 0; i < signatures.Count; i++)
            {
                string sig = signatures[i];
                int space = sig.IndexOf(' ');
                string v = space < 0 ? sig : sig.Substring(0, space);
                string a = space < 0 ? string.Empty : sig.Substring(space + 1);
                if (i > 0) sb.Append(',');
                sb.Append("{\"verb\":\"").Append(JsonEscape(v)).Append("\",\"args\":\"").Append(JsonEscape(a)).Append('"');
                string note = CommandNote(v);
                if (note != null)
                {
                    sb.Append(",\"note\":\"").Append(JsonEscape(note)).Append('"');
                }
                sb.Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

    }
}
