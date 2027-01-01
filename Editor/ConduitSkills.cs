/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Installs the Conduit conventions as agent SKILLS beside the MCP server entry.
    ///
    /// Why skills and not just the injected instructions: the MCP `instructions` field is paid for by
    /// EVERY session in every project, and some clients cut it short, so only the router belongs there, and
    /// the router is itself installed as a skill for them. A skill costs nothing until the
    /// agent's own harness matches its description and loads it, which also removes the weakest link in
    /// the old design - an instruction telling the agent to go and read a file, which agents skip.
    ///
    /// Each generated SKILL.md INLINES its whole subject document rather than referencing it. A skill body
    /// that says "now read conduit-udonsharp.md" reintroduces exactly the compliance step the skill was
    /// meant to remove, so the trigger must BE the load.
    /// </summary>
    internal static class ConduitSkills
    {
        #region Subject Table

        /// <summary>One reference file sliced verbatim from a subject document by exact level-2 headings.</summary>
        private sealed class ReferenceSplit
        {
            /// <summary>File name written under the skill's references/ folder, e.g. "language-limits.md".</summary>
            public string FileName;

            /// <summary>Concise trigger shown in the generated SKILL.md reference index.</summary>
            public string WhenToRead;

            /// <summary>Exact level-2 markdown headings ("## ...") extracted verbatim into this file.</summary>
            public string[] Headings;
        }

        /// <summary>One installable skill: the source document and the frontmatter that triggers it.</summary>
        private sealed class Subject
        {
            /// <summary>Skill folder and frontmatter name, e.g. "conduit-udonsharp".</summary>
            public string Name;

            /// <summary>Source document file name inside the Conduit folder.</summary>
            public string File;

            /// <summary>Compact trigger-first frontmatter description (120-160 chars) for SKILL.md.</summary>
            public string Description;

            /// <summary>Full verbose description written into the index document (conduit-instructions.md).</summary>
            public string IndexDescription;

            /// <summary>
            /// Level-3 heading written into the index document immediately before this subject's row, or null
            /// when the row continues the group above it. The index skill is split on these headings.
            /// </summary>
            public string IndexGroup;

            /// <summary>
            /// Optional verbatim heading splits extracted into references/*.md so large skills stay under
            /// harness read caps without removing or rewriting a single line of documentation.
            /// </summary>
            public ReferenceSplit[] Splits;
        }

        /// <summary>
        /// Every document shipped as a skill. <see cref="Subject.Description"/> stays compact and
        /// trigger-first so the whole set fits comfortably inside every harness's skill-list budget, while
        /// <see cref="Subject.IndexDescription"/> preserves the full routing detail in conduit-instructions.md.
        /// The index document is the first entry and has no row of its own, because it holds the rows.
        /// </summary>
        private static readonly Subject[] Subjects =
        {
            new Subject
            {
                Name             = "conduit-instructions",
                File             = "conduit-instructions.md",
                Description      = "Use when starting any Conduit or Unity work, and again after compaction: hard stops, which conduit skill owns a subject, and tool discovery.",
                Splits           = new[]
                {
                    new ReferenceSplit
                    {
                        FileName   = "hard-stops.md",
                        WhenToRead = "Always before any Conduit edit, and again after compaction (enforced by Conduit doc-gate hook)",
                        Headings   = new[]
                        {
                            "## Hard stops",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "subjects-code-and-world.md",
                        WhenToRead = "When it is not clear which skill owns the work, or before writing to these documents",
                        Headings   = new[]
                        {
                            "### Code, Udon and world-building subjects",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "subjects-rendering-and-tooling.md",
                        WhenToRead = "When it is not clear which skill owns the work, or before writing to these documents",
                        Headings   = new[]
                        {
                            "### Rendering, media, testing, asset, editor and Conduit subjects",
                        },
                    },
                },
            },
            new Subject
            {
                Name             = "conduit-code-style",
                File             = "conduit-code-style.md",
                IndexGroup       = "### Code, Udon and world-building subjects",
                Description      = "Use when writing or editing any C#, UdonSharp, shader, or editor code: style, XML docs, naming, layout, and gated logging. Not for read-only Q&A.",
                IndexDescription = "House code style for this Unity project: correctness and hygiene, XML documentation "
                                 + "requirements, naming, file layout and structure, and gated logging. Use when writing or "
                                 + "editing ANY C#, UdonSharp, shader, or editor code here, however small the change. Do not "
                                 + "use for questions that do not change code.",
            },
            new Subject
            {
                Name             = "conduit-project-workflow",
                File             = "conduit-project-workflow.md",
                Description      = "Use when building a scene or asset system, writing an editor builder, or fixing a mesh that stays still while its object moves. Not single-file edits.",
                IndexDescription = "How to scope and carry out a change in this project: surgical edits, reuse before adding, "
                                 + "prefab-ready hierarchy, behaviour placement, why nothing that moves may be static, editor "
                                 + "builders, and how to verify visually with the scene view. Use when planning a scene or asset "
                                 + "system that spans several objects, writing an editor builder, or fixing a mesh that stays "
                                 + "still while its object moves. Do not use for a single-file code edit.",
            },
            new Subject
            {
                Name             = "conduit-compile-console",
                File             = "conduit-compile-console.md",
                Description      = "Use when a compile fails, console errors look stale or unclear, the editor seems busy, or choosing a compile trigger. Not needed after a clean verb reply.",
                IndexDescription = "Compiling and reading the Unity console through Conduit: the end-of-change flow, why "
                                 + "on-screen errors are usually stale, which verbs block and must not be polled, and what "
                                 + "each compile trigger is for. Use when a compile fails, console errors look stale or unclear, "
                                 + "the editor seems busy, or choosing a compile trigger. Do not use for authoring code, or after "
                                 + "a verb whose reply already reports a clean compile.",
                Splits           = new[]
                {
                    new ReferenceSplit
                    {
                        FileName   = "busy-editor-and-verbs.md",
                        WhenToRead = "Checking a busy editor via /health, polling status after non-bridge work, filtering expected ClientSim noise, or per-verb compile specifics",
                        Headings   = new[]
                        {
                            "## Reading a busy editor: `/health`, never `status` and never the log",
                            "## `status` is the wait loop for non-bridge-triggered work only",
                            "## Expected ClientSim noise - messages that are NOT your bug",
                            "## Per-verb specifics",
                        },
                    },
                },
            },
            new Subject
            {
                Name             = "conduit-udonsharp",
                File             = "conduit-udonsharp.md",
                Description      = "Use when writing, editing, or debugging UdonSharp behaviours, U# limits, VRCUrl, persistence, or Udon APIs on VRC_ components. Not sync (conduit-networking).",
                IndexDescription = "UdonSharp behaviour rules: creating behaviours, adding U# components, proxy versus backing "
                                 + "UdonBehaviour traps, language limits such as blocked static fields and compile-time field "
                                 + "initializers, runtime textures, VRCUrl and string-download rate limits, persistence, and "
                                 + "THE UDON SURFACE OF THE VRC_ WORLD COMPONENTS - what a behaviour can actually call on a "
                                 + "pickup, an object sync or the player's camera. Use when writing or editing an UdonSharp "
                                 + "behaviour, adding a U# component, debugging one, or asking what Udon can call on a world "
                                 + "component. Do not use for sync, ownership or network events, which are conduit-networking, "
                                 + "or for authoring those components in the scene, which is conduit-world-components.",
                Splits           = new[]
                {
                    new ReferenceSplit
                    {
                        FileName   = "language-limits-core.md",
                        WhenToRead = "Always before writing or editing any runtime UdonSharp script (enforced by Conduit doc-gate hook)",
                        Headings   = new[]
                        {
                            "## Language and structure limits",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "language-limits-events-compiler.md",
                        WhenToRead = "Always before writing or editing any runtime UdonSharp script: Udon event surface and compiler refusal table (enforced by Conduit doc-gate hook)",
                        Headings   = new[]
                        {
                            "### The event surface, and reading it rather than remembering it",
                            "### What the compiler actually refuses, and what it does not",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "urls-and-textures.md",
                        WhenToRead = "Using VRCUrl, VRCStringDownloader, VRCImageDownloader, or runtime Texture2D/materials",
                        Headings   = new[]
                        {
                            "## URLs and string loading",
                            "## Runtime textures and materials",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "persistence.md",
                        WhenToRead = "Using PlayerData, PlayerObject persistence, VRCEnablePersistence, or OnPlayerRestored",
                        Headings   = new[]
                        {
                            "## Persistence",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "world-components-api.md",
                        WhenToRead = "Calling Udon APIs on VRC_Pickup, VRCObjectSync, VRCStation, mirrors, portals, or camera components",
                        Headings   = new[]
                        {
                            "## World components from Udon",
                        },
                    },
                },
            },
            new Subject
            {
                Name             = "conduit-networking",
                File             = "conduit-networking.md",
                Description      = "Use when syncing variables, transferring ownership, sending network events, NetworkCallable, or fixing multi-player/late-joiner bugs. Not U# syntax rules.",
                IndexDescription = "VRChat instance networking: choosing a sync mode and its byte budget, the syncable type "
                                 + "list, ownership transfer and why SetOwner arbitrates nothing, OnOwnershipRequest running "
                                 + "on both clients at once, what a late joiner actually receives and the side-effect replay "
                                 + "that causes, network events and the underscore and NetworkCallable security model, and "
                                 + "instantiation. Use when syncing a variable, transferring ownership, sending a network "
                                 + "event, or fixing a world that misbehaves only with a second player. Do not use for "
                                 + "UdonSharp language rules, which are conduit-udonsharp.",
                Splits           = new[]
                {
                    new ReferenceSplit
                    {
                        FileName   = "ownership.md",
                        WhenToRead = "Checking or transferring ownership (Networking.SetOwner, IsOwner, GetOwner, OnOwnershipRequest, OnOwnershipTransferred)",
                        Headings   = new[]
                        {
                            "## Ownership",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "serialization-late-joiners.md",
                        WhenToRead = "Using [UdonSynced], RequestSerialization, OnPreSerialization, OnDeserialization, late-joiner state, or silent sync failures",
                        Headings   = new[]
                        {
                            "## Serialization, and what a late joiner actually receives",
                            "## What fails silently, and how to tell which one you hit",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "network-events-security.md",
                        WhenToRead = "Sending or receiving a network event (SendCustomNetworkEvent, [NetworkCallable]), adding a public method that is not a VRChat override, or verifying who sent something",
                        Headings   = new[]
                        {
                            "## Network events",
                            "## Every unprefixed entry point is public to the instance",
                            "## Carrying state that has to know WHO wrote it",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "ids-and-pools.md",
                        WhenToRead = "Working with Network IDs, VRCInstantiate, or VRCObjectPool",
                        Headings   = new[]
                        {
                            "## Network IDs, and the utility nobody runs",
                            "## Instantiation and object pools",
                        },
                    },
                },
            },
            new Subject
            {
                Name             = "conduit-vrctween",
                File             = "conduit-vrctween.md",
                Description      = "Use when animating transforms, UI, materials, audio, or values over time with VRCTween instead of Update Lerps. Not AnimatorClips/Controllers.",
                IndexDescription = "VRCTween, Udon's native tweening: the complete creation API across Transform, UI, "
                                 + "Renderer, audio and virtual values, VRCTweenHandle state and control, ease and loop types, "
                                 + "callbacks and timescale, ChangeEndValue reuse, validation behaviour, the networking "
                                 + "pattern, and why DOTween ships in the SDK but is not callable from Udon. Use when animating "
                                 + "anything over time, or before hand-rolling a Lerp in Update. Do not use for AnimationClips "
                                 + "and AnimatorControllers, which are conduit-animator.",
                Splits           = new[]
                {
                    new ReferenceSplit
                    {
                        FileName   = "creation-api.md",
                        WhenToRead = "Creating any VRCTween call or controlling a VRCTweenHandle",
                        Headings   = new[]
                        {
                            "## 3. Complete creation API",
                            "## 4. VRCTweenHandle",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "callbacks-easing-loops.md",
                        WhenToRead = "Using a tween callback, loop, path, timescale, From, speed-based motion or ChangeEndValue, comparing ease types, or a tween that was refused. Not needed for a plain tween with a known ease",
                        Headings   = new[]
                        {
                            "## 5. Callbacks and lifecycle details",
                            "## 6. Update timing and timescale",
                            "## 7. Ease types",
                            "## 8. Loops, paths, From, and speed-based motion",
                            "## 9. ChangeEndValue and tween reuse",
                            "## 10. Exact validation behaviour",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "patterns-and-traps.md",
                        WhenToRead = "Networking tweens, practical recipes, common traps, DOTween gaps, Udon Graph, or upgrade checklist",
                        Headings   = new[]
                        {
                            "## 11. Networking pattern",
                            "## 12. Practical patterns",
                            "## 13. Common traps",
                            "## 14. Features DOTween has that VRCTween does not expose",
                            "## 15. Udon Graph",
                            "## 16. Upgrade checklist",
                        },
                    },
                },
            },
            new Subject
            {
                Name             = "conduit-audio",
                File             = "conduit-audio.md",
                Description      = "Use when adding or tuning world audio, VRC_SpatialAudioSource, voice zones, avatar audio, clip Load Type, or Steam Audio vs ONSP. Not bundled video.",
                IndexDescription = "World audio: why Unity Play Mode spatializes through the old ONSP backend while VRChat "
                                 + "ships Steam Audio, pairing an AudioSource with VRC_SpatialAudioSource without letting its "
                                 + "louder defaults through, the voice setters and their matching getters that let a voice zone "
                                 + "save and restore instead of guessing, the set-only avatar-audio family, why there is no "
                                 + "world-wide voice block on the scene descriptor at all, what Load Type costs a clip before "
                                 + "it plays, and the in-client Audio Sources debug page. Use when adding or tuning audio, "
                                 + "importing a clip, writing a voice zone, or judging how a world sounds. Do not use for "
                                 + "bundled video, which is conduit-video.",
            },
            new Subject
            {
                Name             = "conduit-vrchat-ui",
                File             = "conduit-vrchat-ui.md",
                Description      = "Use when building or fixing world-space uGUI canvases, HUDs, text, masks, ScrollRects, buttons, or VRCUrlInputField. Not UI Toolkit inspectors (conduit-editors).",
                IndexDescription = "uGUI INSIDE A WORLD - what a player sees and touches on a canvas: the setup a canvas needs "
                                 + "before it responds at all, creating and reparenting canvas objects, text and font traps, "
                                 + "masks and stencil copies, ScrollRect sizing, button and hover states, input-field "
                                 + "behaviour including VRCUrlInputField, and showing another camera's view behind a "
                                 + "head-following HUD: the layer split between that camera and the player's own screen camera, "
                                 + "whose culling mask, field of view and aspect Udon can read and set. Use when building or "
                                 + "fixing world-space UI, a HUD over a camera view, or when a "
                                 + "control renders correctly and does nothing. Do not use for an INSPECTOR built with UI "
                                 + "Toolkit, which is conduit-inspector-examples and conduit-editors - \"UI\" names two "
                                 + "unrelated things in this project - nor for driving a control in play mode, which is "
                                 + "conduit-vrc-input.",
                Splits           = new[]
                {
                    new ReferenceSplit
                    {
                        FileName   = "text-and-masks.md",
                        WhenToRead = "Working with TMP_Text, fonts, Mask, RectMask2D, or UI materials",
                        Headings   = new[]
                        {
                            "## Text",
                            "## Masks and materials",
                        },
                    },
                    new ReferenceSplit
                    {
                        FileName   = "controls-and-inputs.md",
                        WhenToRead = "Building or fixing ScrollRects, Buttons, InputFields, or VRCUrlInputField",
                        Headings   = new[]
                        {
                            "## ScrollRects",
                            "## Buttons",
                            "## Input fields",
                        },
                    },
                },
            },
            new Subject
            {
                Name             = "conduit-build-validation",
                File             = "conduit-build-validation.md",
                Description      = "Use when answering VRChat Build Panel questions, before pressing Auto Fix, checking the 100 MB Android cap, or uploading worlds. Not runtime U# code.",
                IndexDescription = "VRChat Build Panel validations, and shipping a world: the three SDK severities and "
                                 + "which of them blocks a build, why an Auto Fix button is only a callback and carries no "
                                 + "safety contract, the shipped fixes that rewrite project-wide settings or authored audio "
                                 + "and materials, the 100 MB Android ceiling and the absence of any world performance "
                                 + "ranking, and why an existing instance keeps running the old build after an upload. Use "
                                 + "when answering a Build Panel question, before pressing Auto Fix, or when uploading. Do "
                                 + "not use for runtime behaviour code.",
            },
            new Subject
            {
                Name             = "conduit-player",
                File             = "conduit-player.md",
                Description      = "Use when using VRCPlayerApi: identity flags, movement/velocity, tracking anchors, player tags, PlayerObject, stations, or drones. Not audio or ownership.",
                IndexDescription = "The VRCPlayerApi surface: which identity flags are evaluated per-client and must never "
                                 + "be synced, movement setters and the matching getters that let a zone restore what it "
                                 + "found, why hand-mounted objects anchor to tracking data rather than avatar bones, "
                                 + "player tags being local-only with an unreadable bulk query, language, reaching into "
                                 + "another player's PlayerObject, the per-player events beyond join and leave, why a station "
                                 + "tells you neither WHO sits in it nor WHETHER anyone does, and the drone API a world can actually "
                                 + "drive. Use when reading a player property, changing movement or velocity, handling a "
                                 + "station or a drone, or treating players differently from one another. Do not use for voice "
                                 + "and avatar audio, which are conduit-audio, or for ownership, which is conduit-networking.",
            },
            new Subject
            {
                Name             = "conduit-world-components",
                File             = "conduit-world-components.md",
                Description      = "Use when authoring VRC_ components (pickups, stations, mirrors, portals, dolly, capacity, whitelisted Unity components, avatar raycasts). Not Udon scripting.",
                IndexDescription = "Authoring the VRC_ world components: why a non-whitelisted component silently does nothing "
                                 + "and Cloth is disabled on Android, why Maximum capacity is a hard limit while Recommended "
                                 + "only hides the instance from listings, what a pickup and a station each need beside them "
                                 + "to work at all, why a mirror costs four times the rendering in VR, portals having to sit at "
                                 + "the scene root, the camera dolly and its Collect Paths and Points step, placement zones, "
                                 + "billboards and velocity trackers, and why avatar-side "
                                 + "raycasts make your collider and layer setup a contract with other people's avatars. Use "
                                 + "when adding or configuring a VRC_ component, or before claiming a Unity component works in "
                                 + "a world. Do not use for their Udon scripting surfaces, which are conduit-udonsharp, "
                                 + "conduit-player and conduit-dynamics.",
            },
            new Subject
            {
                Name             = "conduit-layers",
                File             = "conduit-layers.md",
                Description      = "Use when defining tags or layers, writing LayerMasks, checking reserved VRChat layers, user layers 22-31, or collision matrix. Not collider sizing.",
                IndexDescription = "Tags and layers, layer masks and the collision matrix: defining a tag or naming a layer "
                                 + "slot and why overwriting an occupied one needs an explicit confirm, which layers VRChat "
                                 + "reserves and restores at upload, why user layers 22-31 must be referenced by number rather "
                                 + "than name, and how a failed name lookup silently produces a mask pointing at layer 31. Use "
                                 + "when defining a tag or layer, assigning one, writing a layer mask, or changing collision. "
                                 + "Do not use for sizing or placing the collider itself, which is conduit-scene-geometry.",
            },
            new Subject
            {
                Name             = "conduit-dynamics",
                File             = "conduit-dynamics.md",
                Description      = "Use when adding or scripting VRChat Contacts, PhysBones, or VRC Constraints (ApplyConfigurationChanges, CalculateProximity, sources). Not Unity colliders.",
                IndexDescription = "VRChat Dynamics in worlds: why every runtime field write needs "
                                 + "ApplyConfigurationChanges before it takes effect, Contacts having only enter and exit "
                                 + "events with CalculateProximity for held state, the silent 16-tag ceiling, PhysBone grab "
                                 + "and pose events and the absence of collider callbacks, and the six VRC Constraints with "
                                 + "their real Udon surface including the source helper methods that replace the Sources list, "
                                 + "and what Advanced Proximity Parameters and Material Contacts do and do not give Udon. Use "
                                 + "when adding a "
                                 + "Contact, PhysBone or VRC Constraint, or before concluding one cannot do something. Do not "
                                 + "use for plain Unity colliders and triggers, which are conduit-scene-geometry.",
            },
            new Subject
            {
                Name             = "conduit-scene-geometry",
                File             = "conduit-scene-geometry.md",
                Description      = "Use when sizing or placing colliders, triggers, or bounds against mesh geometry (localAABB, imported root rotation, dead triggers). Not uGUI.",
                IndexDescription = "Measuring and placing colliders, trigger volumes and bounds against model geometry: "
                                 + "reading a mesh's localAABB, applying an imported model's root rotation so local height does "
                                 + "not become world depth, and diagnosing a trigger volume that never fires. Use when sizing or "
                                 + "positioning a collider or trigger, or when a volume is not detecting what is inside it. Do not "
                                 + "use for UI RectTransform layout, which is conduit-vrchat-ui.",
            },
            new Subject
            {
                Name             = "conduit-probuilder",
                File             = "conduit-probuilder.md",
                Description      = "Use when modelling or editing world meshes with Conduit's probuilder-* verbs: shifting face indices, lightmap UVs, and static flags. Not render cost.",
                IndexDescription = "Modelling world geometry with ProBuilder through Conduit's probuilder-* verbs: that what "
                                 + "it authors ships as an ordinary mesh and works in a VRChat world with no export or "
                                 + "conversion, that face indexes shift after every operation that adds or removes faces, and "
                                 + "that a shape needs BOTH generated lightmap UVs and the static flags before it bakes while "
                                 + "neither failure is visible. Use when building or editing world geometry in the editor, or "
                                 + "when asked whether ProBuilder works in a world. Do not use for what a mesh costs to render, "
                                 + "which is conduit-rendering-cost, or for sizing a collider against geometry, which is "
                                 + "conduit-scene-geometry.",
            },
            new Subject
            {
                Name             = "conduit-physics-navigation-and-navmesh",
                File             = "conduit-physics-navigation-and-navmesh.md",
                Description      = "Use before writing Udon pathing, steering, grounding, Physics casts/overlaps, or NavMesh code: all 15 Physics query families and 28 AI/NavMesh types.",
                IndexDescription = "Which physics-query, navigation, AI and NavMesh APIs Udon actually exposes: every "
                                 + "physics cast, overlap, volume-check and depenetration family in plain, All and "
                                 + "NonAlloc forms (CapsuleCast, BoxCast, SphereCast, OverlapSphereNonAlloc, "
                                 + "ComputePenetration, ClosestPoint), plus all 28 AI and NavMesh types including "
                                 + "runtime navmesh data, query filters and triangulation, and how to re-derive the list "
                                 + "after an SDK update. Use before writing anything that paths, steers, grounds itself "
                                 + "or probes the world (NavMesh or NavMesh-free), or before concluding a Physics or "
                                 + "NavMesh API is unavailable to Udon. Do not use for pickup and player input handling, "
                                 + "which is conduit-vrc-input, or for collider sizing, which is conduit-scene-geometry.",
            },
            new Subject
            {
                Name             = "conduit-performance",
                File             = "conduit-performance.md",
                Description      = "Use before writing Update loops, cross-behaviour calls, or batch loops in Udon: cost model, public method tax, partial classes, Stopwatch slicing.",
                IndexDescription = "Udon's cost model and writing for it: why Udon runs orders of magnitude slower than "
                                 + "plain C#, how every public method taxes that behaviour's event dispatch, partial classes "
                                 + "splitting a large behaviour across files at zero runtime cost, why a disabled component "
                                 + "beats an Update that returns early, slicing heavy work across frames with Stopwatch, and "
                                 + "the string-keyed APIs that fail silently. Use before writing an Update, a cross-behaviour "
                                 + "call, or anything that processes many items. Do not use for sync bandwidth, which is "
                                 + "conduit-networking, or for what the SCENE costs to render, which is "
                                 + "conduit-rendering-cost.",
            },
            new Subject
            {
                Name             = "conduit-shaders",
                File             = "conduit-shaders.md",
                IndexGroup       = "### Rendering, media, testing, asset, editor and Conduit subjects",
                Description      = "Use when writing or editing .shader, .hlsl, or .cginc files, or checking Quest shader limits (SHADER_API_MOBILE, GrabPass, HDR bloom). Not ShaderGUI.",
                IndexDescription = "Shader authoring and what the Quest platform actually restricts: why lowering "
                                 + "#pragma target for mobile is wrong, guarding GrabPass and screen-space effects with "
                                 + "SHADER_API_MOBILE instead, and the bar for claiming a platform limitation at all. Use when "
                                 + "writing or editing a .shader, .hlsl or .cginc, choosing a shader model or blend mode, or "
                                 + "before warning that a shader feature will not work on Quest. Do not use for material asset "
                                 + "wiring, which is conduit-assets-prefabs, or for ShaderGUI layout, which is conduit-editors.",
            },
            new Subject
            {
                Name             = "conduit-lighting",
                File             = "conduit-lighting.md",
                Description      = "Use when baking world lighting, placing light/reflection probes, tuning PC vs Android lightmaps, baked AO, or diagnosing dark avatars/seams. Not shaders.",
                IndexDescription = "Baking a world's lighting and the PC versus Android split: why baked ambient occlusion is "
                                 + "the only AO a Quest world gets, the per-platform lightmap resolution, size, bounce and "
                                 + "reflection-probe settings, why every dynamic object including the players is unlit without "
                                 + "light probes and where those probes belong in three dimensions, and how to read a blurry "
                                 + "bake, a seam or a dark avatar. Use when baking, placing probes, or judging what a world's "
                                 + "lighting costs on Quest. Do not use for shader authoring, which is conduit-shaders, or for "
                                 + "the Android size ceiling, which is conduit-build-validation.",
            },
            new Subject
            {
                Name             = "conduit-rendering-cost",
                File             = "conduit-rendering-cost.md",
                Description      = "Use when profiling or reducing world render cost: Built-in pipeline, batching, GPU instancing, occlusion culling, LOD, and Android budgets. Not Udon CPU.",
                IndexDescription = "What a world costs to RENDER and how to cut it: measuring with Conduit's own profiler "
                                 + "verbs and why Deep Profile answers which call rather than how expensive, why a VRChat "
                                 + "world is Built-in pipeline so no URP or SRP Batcher advice applies at all, static "
                                 + "batching and GPU instancing and why the material is the batch boundary, occlusion "
                                 + "culling including the transparent-occluder trap and the OcclusionPortal Udon can open "
                                 + "at runtime, LOD being authoring-only because LODGroup is not exposed to Udon, and the "
                                 + "ASTC and triangle budgets for Android. Use when a world runs badly, or before changing "
                                 + "batching, culling, LOD or texture settings. Do not use for Udon's own cost, which is "
                                 + "conduit-performance, for the bake, which is conduit-lighting, or for shader cost, which "
                                 + "is conduit-shaders.",
            },
            new Subject
            {
                Name             = "conduit-video",
                File             = "conduit-video.md",
                Description      = "Use when adding bundled VideoClips, cropping grid videos with RawImage.uvRect, or encoding VP8/alpha animations. Not URL-streamed video players.",
                IndexDescription = "Bundled video in a world: what Udon can and cannot do with VideoPlayer, showing many "
                                 + "animations from ONE decoder by cropping a grid video with RawImage.uvRect, why that beats a "
                                 + "sprite flipbook on size, and the VP8 and alpha rules for encoding it. Use when adding video, "
                                 + "animating a UI element, or choosing between video and a flipbook. Do not use for URL-streamed "
                                 + "video players, which are conduit-video-players.",
            },
            new Subject
            {
                Name             = "conduit-video-players",
                File             = "conduit-video-players.md",
                Description      = "Use when building or fixing URL video players (BaseVRCVideoPlayer, AVPro, synced PlayURL, OnVideoReady seek, server clock, retries). Not bundled clips.",
                IndexDescription = "URL video players: why BaseVRCVideoPlayer is the ONLY player type Udon can call so "
                                 + "resolution, autoplay and AVPro's speaker are Inspector-only, which parts of VRChat's "
                                 + "built-in resync are actually exposed, why PlayURL never propagates so every client must "
                                 + "play from synced state, why a seek before OnVideoReady is ignored, syncing a server clock "
                                 + "stamp instead of a position and why the milliseconds call wraps, which VideoError values "
                                 + "are worth retrying, and stabilising AVPro's flickering texture. Use when building or "
                                 + "fixing a player that streams a VRCUrl, or when choosing between the two players. Do not "
                                 + "use for bundled VideoClips, which are conduit-video.",
            },
            new Subject
            {
                Name             = "conduit-testing",
                File             = "conduit-testing.md",
                Description      = "Use when planning how to verify networked worlds: ClientSim limits, multi-client Build and Test/Reload, 3-client late-joiner tests, client logs.",
                IndexDescription = "Verifying a world actually works: why ClientSim cannot validate networking at all and "
                                 + "where it actively lies, using Build and Test with several real clients, the Build and "
                                 + "Reload fast loop that reuses the running client, the three-client late-joiner procedure "
                                 + "that catches most sync bugs, and where the VRChat client writes its own log. Use when "
                                 + "planning how to verify a networked behaviour or before claiming one works. Do not use for "
                                 + "compiling and reading the console, which is conduit-compile-console.",
            },
            new Subject
            {
                Name             = "conduit-vrc-input",
                File             = "conduit-vrc-input.md",
                Description      = "Use when driving the player, grabbing or placing pickups, or testing gimmicks in Play Mode via the bridge (auto-hold, offsets, ClientSim reads).",
                IndexDescription = "Driving the player and handling pickups in play mode through the bridge: pickup auto-hold, "
                                 + "measuring a hold offset and computing a placement, and which ClientSim reads cannot be "
                                 + "trusted. Use when driving the player, grabbing or placing a pickup, or exercising a world "
                                 + "gimmick in play mode. Do not use for editing scenes or code outside play mode.",
            },
            new Subject
            {
                Name             = "conduit-assets-prefabs",
                File             = "conduit-assets-prefabs.md",
                Description      = "Use when moving, renaming, or deleting assets, editing prefabs in Prefab Mode, unpacking prefabs, creating scenes, or editing unitypackages.",
                IndexDescription = "Assets, prefabs and scenes: why asset moves must go through the editor, editing prefabs in "
                                 + "Prefab Mode rather than through a scene instance, prefab linkage and unpack modes, standing "
                                 + "up a new world scene, and hand-editing a unitypackage. Use when moving, renaming or deleting "
                                 + "an asset, editing a prefab, or creating a scene. Do not use for code-only edits.",
            },
            new Subject
            {
                Name             = "conduit-editors",
                File             = "conduit-editors.md",
                Description      = "Use when writing or editing custom inspectors, ShaderGUIs, or editor scripts, or deciding if a script needs one: when to ask, namespaces, folders, and async tools.",
                IndexDescription = "Custom inspectors and editor tooling for this project: whether a behaviour gets a custom "
                                 + "inspector at all and when to ask the user, editor namespaces and folders, keeping the editor "
                                 + "responsive during long work, and the ShaderGUI duplicate-header rule. Use when the user wants "
                                 + "a custom inspector, or when writing or editing one, a ShaderGUI, or any editor script. Do not "
                                 + "use for runtime behaviour code, or for a behaviour that keeps Unity's default inspector.",
            },
            new Subject
            {
                Name             = "conduit-inspector-examples",
                File             = "conduit-inspector-examples.md",
                Description      = "Use when the user wants an inspector built with Conduit's optional UI Toolkit framework, or the project already uses it: attributes, examples, solved traps.",
                IndexDescription = "The OPTIONAL UI Toolkit inspector framework shipped in Conduit's Examples folder and the ten "
                                 + "demo behaviours that exercise every attribute in it, with a reference listing each attribute "
                                 + "and its arguments, how to start a product's own copy, an index saying which example draws "
                                 + "which control, and the UI Toolkit traps they already solved: deferred repaint, USS tie-breaks, "
                                 + "tinting an opaque sprite, IMGUI-backed controls, loading an asset by GUID, and progress that "
                                 + "survives a panel rebuild. Use once the user wants an inspector built with it, or in a project "
                                 + "that already uses it, BEFORE writing any control, grouping, validation, picker, preview or "
                                 + "collection UI. Do not use for a behaviour that keeps Unity's default inspector, or for the "
                                 + "project's editor CONVENTIONS - whether to build one, namespaces, folders, ShaderGUI - which "
                                 + "are conduit-editors.",
                Splits           = new[]
                {
                    new ReferenceSplit
                    {
                        FileName   = "attribute-reference.md",
                        WhenToRead = "Putting any attribute on a field, writing the editor class, or copying the framework into a product. Read it instead of the framework source",
                        Headings   = new[]
                        {
                            "## Attribute reference",
                            "## Starting a product's inspector from the framework",
                        },
                    },
                },
            },
            new Subject
            {
                Name             = "conduit-diagnostics",
                File             = "conduit-diagnostics.md",
                Description      = "Use when diagnosing an unobserved bug, when a first fix failed, or before non-trivial design work: mandatory diagnostic and design checkpoints.",
                IndexDescription = "The mandatory diagnostic and design sequences for this project, each producing named "
                                 + "checkpoints in your output. Use when diagnosing a bug whose cause you did not directly "
                                 + "observe, when a first fix failed, or before building anything non-trivial. Do not use for a "
                                 + "change whose mechanism you have already observed.",
            },
            new Subject
            {
                Name             = "conduit-creator-economy",
                File             = "conduit-creator-economy.md",
                Description      = "Use when working with VRChat Creator Economy in Udon: VRC.Economy members, ownership/purchase callbacks, ListProductOwners, UdonProduct, listing IDs.",
                IndexDescription = "VRChat Creator Economy through Udon: which VRC.Economy members are actually exposed, "
                                 + "ownership and purchase callbacks, supporter boards via ListProductOwners, authoring the "
                                 + "UdonProduct asset, and the listing-id versus product-id trap. Use when touching products, "
                                 + "listings, purchases, or ownership. Do not use for general UI or networking work.",
            },
            new Subject
            {
                Name             = "conduit-animator",
                File             = "conduit-animator.md",
                Description      = "Use when creating or editing AnimatorControllers, AvatarMasks, or AnimationClips via Conduit verbs: full-graph read-back, parameter/blend-tree traps.",
                IndexDescription = "Authoring AnimatorControllers, AvatarMasks and AnimationClips through Conduit's native verbs "
                                 + "instead of throwaway editor scripts, and the traps their signatures cannot tell you: the "
                                 + "only full-graph read-back, why a parameter's type cannot be changed in place, float equality "
                                 + "conditions that never fire, blend-tree thresholds silently recomputed on assignment, and "
                                 + "layer and parameter arrays that come back as copies. Use when creating or editing an "
                                 + "animator, mask, or animation clip. Do not use for runtime animation code, or to look up a "
                                 + "verb's payload, which the catalogue publishes.",
            },
            new Subject
            {
                Name             = "conduit-bridge-authoring",
                File             = "conduit-bridge-authoring.md",
                Description      = "Use when adding or modifying Conduit bridge commands or the MCP server: command contracts, blocking verbs, domain reload survival, value/ref writing.",
                IndexDescription = "The RULES for writing Conduit's own code, and nothing describing what that code "
                                 + "currently does: the contract every command must meet, how a blocking verb answers and "
                                 + "survives a domain reload, how work outliving its own call reports back, the traps in "
                                 + "writing values and references, and how a change reaches a connected client. Use when "
                                 + "adding or changing a Conduit bridge command or the MCP server. Do not use to look up "
                                 + "what an existing verb accepts, which the catalogue publishes from the verb's own "
                                 + "signature, or how a class works, which is that class's summary.",
                Splits           = new[]
                {
                    new ReferenceSplit
                    {
                        FileName   = "async-values-and-deployment.md",
                        WhenToRead = "Reporting async work outliving its call, writing serialized values/references, deploying a bridge change, or editor-side traps",
                        Headings   = new[]
                        {
                            "## Reporting work that outlives its own call",
                            "## Writing values and references",
                            "## Deploying a bridge change",
                            "## Editor-side traps",
                        },
                    },
                },
            },
            new Subject
            {
                Name             = "conduit-todo",
                File             = "conduit-todo.md",
                Description      = "Use when picking up work on Conduit itself or hitting a known open bridge bug, undiagnosed condition, or wanted verb. Not project work.",
                IndexDescription = "The Conduit backlog, and ONLY what is unfinished: open bridge bugs, undiagnosed "
                                 + "conditions, unanswered questions, and wanted verbs. Use when picking up work on Conduit "
                                 + "itself, or when one of the known open conditions appears while working. Do not use for "
                                 + "ordinary project work.",
            },
            new Subject
            {
                Name             = "conduit-doc-style",
                File             = "conduit-doc-style.md",
                Description      = "Use when adding to, editing, or reorganising any conduit-*.md convention doc: index vs subject scope, bullet rules, and retiring entries.",
                IndexDescription = "House rules for writing the Conduit convention documents themselves: what belongs in the "
                                 + "index versus a subject file, bullet length, keeping the discriminator and cutting "
                                 + "the narration, and deleting resolved entries. Use when adding to, editing, or reorganising "
                                 + "any conduit-*.md file. Do not use when merely reading them.",
            },
            new Subject
            {
                Name             = "conduit-guide",
                File             = "conduit-guide.md",
                Description      = "Use when explaining or troubleshooting Conduit: ItsRenji/Conduit window, connecting AI clients/harnesses, skills auto-sync, hooks, and file history. Not code.",
                IndexDescription = "User and setup guide for the Conduit Unity window: opening ItsRenji/Conduit, connecting "
                                 + "Claude Desktop, Cursor, Antigravity, Codex, and OpenCode, what each card button and "
                                 + "status chip means, where skills and hooks live, how automatic skill/hook syncing works, "
                                 + "configuring the File History storage budget, and troubleshooting connection or sync "
                                 + "issues. Use when helping a user set up, operate, or troubleshoot Conduit. Do not use "
                                 + "for authoring Conduit bridge code, which is conduit-bridge-authoring.",
            },
        };

        #endregion

        #region Paths

        /// <summary>Cached result of locating Conduit's own folder, which cannot move while the editor runs.</summary>
        private static string _conduitRoot;

        /// <summary>
        /// Conduit's own folder, found from THIS script rather than written down. A written-in
        /// `Assets/&lt;vendor&gt;/&lt;product&gt;/...` is correct on exactly one machine: the folder can be renamed,
        /// moved, or shipped as a package under `Packages/`, and every one of those leaves a hardcoded path
        /// pointing at nothing while the code still compiles. Located once and cached.
        /// </summary>
        /// <returns>Project-relative path to Conduit's root folder, or an empty string when it cannot be found.</returns>
        internal static string ConduitRoot()
        {
            if (!string.IsNullOrEmpty(_conduitRoot)) return _conduitRoot;

            foreach (string guid in AssetDatabase.FindAssets("ConduitSkills t:MonoScript"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith("/ConduitSkills.cs", StringComparison.Ordinal)) continue;

                // <root>/Editor/ConduitSkills.cs, so walk up out of Editor/ to reach the product root.
                string editorFolder = Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(editorFolder)) continue;

                string root = Path.GetDirectoryName(editorFolder);
                if (string.IsNullOrEmpty(root)) continue;

                _conduitRoot = root.Replace('\\', '/');
                return _conduitRoot;
            }

            return string.Empty;
        }

        /// <summary>The index document every client is pointed at, wherever Conduit is installed.</summary>
        /// <returns>Project-relative path to the index document.</returns>
        internal static string IndexDocumentPath()
        {
            string root = ConduitRoot();
            return root.Length == 0 ? string.Empty : root + "/Docs/" + INDEX_FILE;
        }

        /// <summary>
        /// Where the subject documents live. Every Subject.File and INDEX_FILE is a bare name resolved
        /// against this, so the documents can be relocated by changing this one method.
        /// </summary>
        /// <returns>Project-relative path to Conduit's Docs folder.</returns>
        private static string DocsRoot()
        {
            return Path.Combine(ConduitRoot(), "Docs").Replace('\\', '/');
        }

        /// <summary>
        /// Where a client discovers project-scoped skills. Project-scoped deliberately: the MCP entry is
        /// already registered per project (the server is named after it), and these documents are edited
        /// per project, so a user-global install would make several Unity projects overwrite one another.
        /// </summary>
        /// <param name="client">Client display name as shown on the window's cards.</param>
        /// <returns>Absolute skills folder for that client, or null when the client has no skill support.</returns>
        internal static string SkillsRoot(string client)
        {
            string project = Directory.GetCurrentDirectory().Replace('\\', '/');
            switch (client)
            {
                case "Claude Desktop": return project + "/.claude/skills";
                case "Codex":          return project + "/.codex/skills";

                // Cursor reads .claude/skills and .codex/skills as a compatibility fallback, so it would
                // work without this entry - but it is given its OWN native folder so each client's install
                // and removal stay independent. Sharing a folder would mean removing one client silently
                // stripped another's skills.
                case "Cursor":         return project + "/.cursor/skills";

                // Same reasoning as Cursor, and it reads .claude/skills and .agents/skills as well, so it
                // would find the documents without this entry. Its own folder keeps each client's install and
                // removal independent, and it means a project with only this client installed never has a
                // .claude folder created in it for a client the owner does not have.
                case "OpenCode":       return project + "/.opencode/skills";

                // Antigravity loads global MCP servers across EVERY workspace and cannot switch workspace
                // mid-session, so installing skills in the Unity project's .agents/skills leaves them invisible
                // whenever the user works from another workspace. Installing into ~/.gemini/config/skills makes
                // Conduit's skills discoverable in every workspace alongside the MCP servers.
                case "Antigravity":
                    return Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".gemini", "config", "skills").Replace('\\', '/');

                default: return null;
            }
        }

        /// <summary>Whether this client supports skills at all, and therefore gets the skill half of Connect.</summary>
        /// <param name="client">Client display name.</param>
        /// <returns>True when a skills folder is defined for the client.</returns>
        internal static bool Supported(string client)
        {
            return SkillsRoot(client) != null;
        }

        /// <summary>Folder holding prebuilt skills that ship inside the package rather than being generated.</summary>
        /// <returns>Project-relative path to Conduit's vendored skills folder.</returns>
        private static string VendoredRoot()
        {
            return Path.Combine(ConduitRoot(), "Skills").Replace('\\', '/');
        }

        /// <summary>
        /// Whether a skill name is one Conduit itself installs, subject or vendored. It answers from the
        /// registration table rather than from a name pattern, because the client's skills folder also holds
        /// the user's own skills and a prefix guess would eventually reach one of those.
        /// </summary>
        /// <param name="name">Skill folder and frontmatter name.</param>
        /// <returns>True only for a name this Conduit installs.</returns>
        internal static bool IsConduitSkillName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;

            foreach (Subject subject in Subjects)
            {
                if (string.Equals(subject.Name, name, StringComparison.Ordinal)) return true;
            }

            foreach (string vendored in VendoredNames())
            {
                if (string.Equals(vendored, name, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        /// <summary>
        /// Names of the vendored skill folders actually present. A folder only counts when it holds a
        /// SKILL.md, so a loose note sitting beside them is never installed as if it were a skill. Returns
        /// nothing when the vendored root does not exist, which is the ordinary case.
        /// </summary>
        /// <returns>Folder names under the vendored root that contain a SKILL.md.</returns>
        private static string[] VendoredNames()
        {
            string root = VendoredRoot();
            if (!Directory.Exists(root))
            {
                return new string[0];
            }

            var names = new List<string>();
            foreach (string directory in Directory.GetDirectories(root))
            {
                if (File.Exists(Path.Combine(directory, "SKILL.md")))
                {
                    names.Add(Path.GetFileName(directory));
                }
            }

            return names.ToArray();
        }

        /// <summary>
        /// Copies a skill tree, skipping Unity's `.meta` sidecars. Those exist because the source lives
        /// under Assets/; they are meaningless to an agent and would just be noise in the skills folder.
        /// </summary>
        /// <param name="source">Folder to copy from.</param>
        /// <param name="target">Folder to copy into; created when missing.</param>
        private static void CopyTree(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source))
            {
                // .meta and .asset are Unity bookkeeping for the copy that lives under Assets/. Neither
                // means anything to an agent reading the skill, and a UdonSharpProgramAsset outside the
                // project is inert, so copying them would only add noise.
                if (IsUnityBookkeeping(file))
                {
                    continue;
                }

                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
            }

            foreach (string directory in Directory.GetDirectories(source))
            {
                CopyTree(directory, Path.Combine(target, Path.GetFileName(directory)));
            }
        }

        /// <summary>
        /// Whether a file is Unity's own bookkeeping rather than skill content. `.meta` sidecars and
        /// `.asset` program assets exist only because the source tree lives under Assets/; Unity rewrites
        /// both on import, and neither is useful once copied out.
        /// </summary>
        /// <param name="path">File path to test.</param>
        /// <returns>True for a file that should be neither copied nor counted when detecting staleness.</returns>
        private static bool IsUnityBookkeeping(string path)
        {
            return path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Most recent write time anywhere in a tree, used to detect a vendored skill going stale.</summary>
        /// <param name="directory">Folder to scan recursively.</param>
        /// <returns>The newest UTC write time found, or DateTime.MinValue for a missing folder.</returns>
        private static DateTime NewestWrite(string directory)
        {
            if (!Directory.Exists(directory))
            {
                return DateTime.MinValue;
            }

            DateTime newest = DateTime.MinValue;
            foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            {
                // Unity rewrites .meta and .asset files on import, so counting them would mark a skill
                // stale forever: linking a program asset touches an .asset AFTER the copy was made, and
                // neither file is part of what the skill actually delivers.
                if (IsUnityBookkeeping(file))
                {
                    continue;
                }

                DateTime written = File.GetLastWriteTimeUtc(file);
                if (written > newest)
                {
                    newest = written;
                }
            }

            return newest;
        }

        #endregion

        #region Install / Remove

        /// <summary>
        /// Whether every shipped subject is present for this client. Reports false when any single skill is
        /// missing so a partially installed set does not read as connected.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>True only when all subjects that have a source document are installed.</returns>
        internal static bool IsInstalled(string client)
        {
            string root = SkillsRoot(client);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return false;
            }

            foreach (Subject subject in Subjects)
            {
                if (!File.Exists(Path.Combine(DocsRoot(), subject.File)))
                {
                    continue;
                }

                if (!File.Exists(Path.Combine(root, subject.Name, "SKILL.md")))
                {
                    return false;
                }

                if (subject.Splits != null)
                {
                    foreach (ReferenceSplit split in subject.Splits)
                    {
                        if (!File.Exists(Path.Combine(root, subject.Name, "references", split.FileName)))
                        {
                            return false;
                        }
                    }
                }
            }

            foreach (string name in VendoredNames())
            {
                if (!File.Exists(Path.Combine(root, name, "SKILL.md")))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether this client has ANY Conduit skill installed, which is what marks it as a client the
        /// user opted in. Deliberately distinct from <see cref="IsInstalled"/>, which additionally demands
        /// that EVERY shipped subject is present: adding a new subject to the table makes that false, and
        /// gating the auto-sync on it would stop the sync for the whole client - including the subjects
        /// already installed - until somebody pressed the window button.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>True when at least one Conduit skill is already installed for the client.</returns>
        internal static bool HasAnyInstalled(string client)
        {
            string root = SkillsRoot(client);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return false;
            }

            foreach (Subject subject in Subjects)
            {
                if (File.Exists(Path.Combine(root, subject.Name, "SKILL.md"))) return true;
            }

            foreach (string name in VendoredNames())
            {
                if (File.Exists(Path.Combine(root, name, "SKILL.md"))) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether the installed skills differ from what this Conduit would generate now, so the window can
        /// tell the user to re-install rather than silently serving a stale copy - the exact drift a
        /// copy-on-install design has to answer for. Content is compared rather than write times, because a
        /// description or a "Read when" line lives in this class and changing one moves no document's date.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>True when the recorded revision or any file Conduit ships alongside the skills differs.</returns>
        internal static bool IsStale(string client)
        {
            string root = SkillsRoot(client);
            if (string.IsNullOrEmpty(root) || !IsInstalled(client))
            {
                return false;
            }

            if (!string.Equals(ReadManifestRevision(root), GeneratedRevision(), StringComparison.Ordinal))
            {
                return true;
            }

            if (ConduitAntigravityGate.IsStale(client))
            {
                return true;
            }

            foreach (string name in VendoredNames())
            {
                // Compared tree against tree, not against the copied SKILL.md: File.Copy PRESERVES the
                // source write time, so a freshly copied SKILL.md is never newer than its source and any
                // sibling document edited after it would read as permanently stale.
                string target = Path.Combine(root, name);
                if (Directory.Exists(target)
                    && NewestWrite(Path.Combine(VendoredRoot(), name)) > NewestWrite(target))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Revision computed last, or null before the first computation in this domain.</summary>
        private static string _generatedRevision;

        /// <summary>Write times and sizes of the documents <see cref="_generatedRevision"/> was computed from.</summary>
        private static string _generatedStamp;

        /// <summary>
        /// Digest of every skill file this Conduit would generate now, plus the subject block it would write
        /// into the index document. The window asks on a timer, so the digest is only recomputed when a
        /// document's write time or size moves; a change to this class always arrives through a domain reload,
        /// which clears it.
        /// </summary>
        /// <returns>Full lowercase hex SHA-256.</returns>
        private static string GeneratedRevision()
        {
            string docs = DocsRoot();
            var stamp = new StringBuilder();
            foreach (Subject subject in Subjects)
            {
                var info = new FileInfo(Path.Combine(docs, subject.File));
                if (info.Exists) stamp.Append(info.LastWriteTimeUtc.Ticks).Append(':').Append(info.Length);
                stamp.Append('|');
            }

            string current = stamp.ToString();
            if (_generatedRevision != null && string.Equals(current, _generatedStamp, StringComparison.Ordinal))
            {
                return _generatedRevision;
            }

            var content = new StringBuilder(BuildSubjectDescriptions());
            foreach (Subject subject in Subjects)
            {
                string source = Path.Combine(docs, subject.File);
                if (!File.Exists(source)) continue;

                foreach (KeyValuePair<string, string> file in BuildSubjectSkill(subject, ReadSource(source)))
                {
                    content.Append('\n').Append(subject.Name).Append('/').Append(file.Key).Append('\n').Append(file.Value);
                }
            }

            using (var sha = SHA256.Create())
            {
                var hex = new StringBuilder(64);
                foreach (byte value in sha.ComputeHash(Encoding.UTF8.GetBytes(content.ToString())))
                {
                    hex.Append(value.ToString("x2"));
                }

                _generatedRevision = hex.ToString();
            }

            _generatedStamp = current;
            return _generatedRevision;
        }

        /// <summary>Opening marker of the generated subject block inside the index document.</summary>
        private const string INDEX_BEGIN = "<!-- CONDUIT-SUBJECTS:BEGIN -->";

        /// <summary>Closing marker of the generated subject block inside the index document.</summary>
        private const string INDEX_END = "<!-- CONDUIT-SUBJECTS:END -->";

        /// <summary>The router document, served as server instructions and installed as the first skill.</summary>
        private const string INDEX_FILE = "conduit-instructions.md";

        /// <summary>
        /// Rewrites the generated subject block in the index document from <see cref="Subjects"/>.
        /// <para>
        /// The index carries the FULL descriptions rather than a terse trigger list, because it is the one
        /// document every agent is sent back to after a compaction. A skill's own description cannot route
        /// an agent to a skill it has not realised it needs - skills fire by matching that description - so
        /// the only place a "which file owns this?" question can be answered is here. Keeping the terse
        /// table here instead is what let a console-noise rule get filed against the play-mode input
        /// document.
        /// </para>
        /// </summary>
        /// <returns>The file name when it changed, otherwise null.</returns>
        private static string SyncIndexDocument()
        {
            string path = Path.Combine(DocsRoot(), INDEX_FILE);
            if (!File.Exists(path)) return null;

            string text = File.ReadAllText(path).Replace("\r\n", "\n");
            int begin = text.IndexOf(INDEX_BEGIN, StringComparison.Ordinal);
            int end = text.IndexOf(INDEX_END, StringComparison.Ordinal);
            if (begin < 0 || end < 0 || end < begin) return null;

            string rebuilt = text.Substring(0, begin + INDEX_BEGIN.Length)
                             + "\n\n" + BuildSubjectDescriptions() + "\n"
                             + text.Substring(end);

            if (rebuilt == text) return null;

            File.WriteAllText(path, rebuilt, new UTF8Encoding(false));
            return INDEX_FILE;
        }

        /// <summary>Builds the verbose per-subject descriptions written into the index document.</summary>
        /// <returns>Markdown bullet lists under their group headings, one entry per subject.</returns>
        private static string BuildSubjectDescriptions()
        {
            var builder = new StringBuilder();
            foreach (Subject subject in Subjects)
            {
                // The index is registered so it installs as a skill, but it cannot route a reader to itself.
                if (string.Equals(subject.File, INDEX_FILE, StringComparison.Ordinal)) continue;

                if (!string.IsNullOrEmpty(subject.IndexGroup))
                {
                    if (builder.Length > 0) builder.Append('\n');
                    builder.Append(subject.IndexGroup).Append("\n\n");
                }

                builder.Append("- **`").Append(subject.File).Append("`** - ")
                       .Append(subject.IndexDescription).Append('\n');
            }

            return builder.ToString().TrimEnd();
        }

        /// <summary>
        /// Record of the skill folders Conduit last installed for a client, kept beside them so it survives
        /// anything that clears the project's Library folder.
        /// </summary>
        private const string MANIFEST_FILE = ".conduit-skills";

        /// <summary>
        /// Start of the record line holding the revision the skills were generated at. A Conduit that predates
        /// it rewrites the record without the line, which reads here as an install owed.
        /// </summary>
        private const string MANIFEST_REVISION = "revision=";

        /// <summary>
        /// The skill names Conduit recorded installing for a client last time.
        /// <para>
        /// A retired subject is no longer in <see cref="Subjects"/>, so it is indistinguishable by name from
        /// a skill the user wrote themselves - both are simply absent from the table. This record is the only
        /// thing that separates them, which is why the prune deletes from it rather than from the folder.
        /// </para>
        /// </summary>
        /// <param name="root">The client's skills folder.</param>
        /// <returns>Recorded names, or an empty array when no record exists.</returns>
        private static string[] ReadManifest(string root)
        {
            string path = Path.Combine(root, MANIFEST_FILE);
            if (!File.Exists(path))
            {
                return new string[0];
            }

            try
            {
                var names = new List<string>();
                foreach (string line in File.ReadAllLines(path, new UTF8Encoding(false)))
                {
                    string name = line.Trim();
                    if (name.Length == 0 || name.StartsWith(MANIFEST_REVISION, StringComparison.Ordinal)) continue;
                    names.Add(name);
                }

                return names.ToArray();
            }
            catch (Exception)
            {
                // An unreadable record must not take the install down with it, and treating it as empty is
                // the safe direction: nothing is pruned rather than the wrong thing being pruned.
                return new string[0];
            }
        }

        /// <summary>Reads the revision a client's skills were last generated at.</summary>
        /// <param name="root">The client's skills folder.</param>
        /// <returns>The recorded revision, or null when there is no readable one.</returns>
        private static string ReadManifestRevision(string root)
        {
            string path = Path.Combine(root, MANIFEST_FILE);
            if (!File.Exists(path)) return null;

            try
            {
                foreach (string line in File.ReadAllLines(path, new UTF8Encoding(false)))
                {
                    if (!line.StartsWith(MANIFEST_REVISION, StringComparison.Ordinal)) continue;
                    return line.Substring(MANIFEST_REVISION.Length).Trim();
                }
            }
            catch (Exception)
            {
                // Unreadable counts as unknown, so the next sync installs again instead of trusting it.
            }

            return null;
        }

        /// <summary>Records the skill names just installed and their revision, replacing any previous record.</summary>
        /// <param name="root">The client's skills folder.</param>
        /// <param name="names">Names written by this install.</param>
        private static void WriteManifest(string root, List<string> names)
        {
            try
            {
                File.WriteAllText(
                    Path.Combine(root, MANIFEST_FILE),
                    string.Join("\n", names.ToArray()) + "\n" + MANIFEST_REVISION + GeneratedRevision() + "\n",
                    new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // Failing to record leaves the next install unable to prune and owed again, which costs a
                // stale folder and a repeat. Failing the whole install would cost the client every skill.
            }
        }

        /// <summary>
        /// Whether a client's record disagrees with what Conduit currently ships, so an install is owed.
        /// <para>
        /// Retiring a subject moves no other document's write time and leaves every remaining skill present,
        /// so neither staleness nor completeness notices it. Without this test the install that would prune
        /// the retired folder is never reached, and a missing record is reported too so the first install
        /// after this became a rule writes one to prune against later.
        /// </para>
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>True when the record is absent, or names a skill no longer shipped.</returns>
        internal static bool ManifestOutOfDate(string client)
        {
            string root = SkillsRoot(client);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return false;
            }

            if (!File.Exists(Path.Combine(root, MANIFEST_FILE)))
            {
                return true;
            }

            foreach (string name in ReadManifest(root))
            {
                if (!IsConduitSkillName(name)) return true;
            }

            return false;
        }

        /// <summary>
        /// Writes one skill per subject document into the client's project-scoped skills folder, replacing
        /// any previous copy. Returns a report naming what was written and what was skipped, rather than a
        /// blanket success the caller cannot act on.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>A human-readable summary of the install.</returns>
        internal static string Install(string client)
        {
            string root = SkillsRoot(client);
            if (string.IsNullOrEmpty(root))
            {
                return client + " has no known skills folder; MCP was configured but no skills were installed.";
            }

            // The index is regenerated from the same array that produces the skills, so the router and the
            // skill descriptions cannot drift apart and adding a subject stays a single registration. It is
            // itself installed as a skill below, so it is rebuilt before any document is copied.
            string indexChanged = SyncIndexDocument();

            string docs = DocsRoot();
            var written = new List<string>();
            var missing = new List<string>();

            foreach (Subject subject in Subjects)
            {
                string source = Path.Combine(docs, subject.File);
                if (!File.Exists(source))
                {
                    missing.Add(subject.File);
                    continue;
                }

                string folder = Path.Combine(root, subject.Name);
                Directory.CreateDirectory(folder);

                WriteSubjectSkill(folder, subject, ReadSource(source));
                written.Add(subject.Name);
            }

            // Vendored skills are copied wholesale rather than generated: they are third-party reference
            // trees with their own SKILL.md and references/ layout, and inlining a 60 KB reference file into
            // one skill would load it in full on every trigger. Rules get inlined; a library gets browsed.
            foreach (string name in VendoredNames())
            {
                string target = Path.Combine(root, name);
                if (Directory.Exists(target))
                {
                    Directory.Delete(target, true);
                }

                CopyTree(Path.Combine(VendoredRoot(), name), target);
                written.Add(name);
            }

            // A subject dropped from the table, or a vendored folder deleted, otherwise leaves its installed
            // copy in place forever: the install only ever writes, so the removal direction never self-heals
            // the way an addition does. Only a name Conduit itself recorded installing is eligible, because
            // the user's own skills live in this same folder and are absent from the table for the same
            // reason a retired subject is.
            var pruned = new List<string>();
            foreach (string name in ReadManifest(root))
            {
                if (written.Contains(name)) continue;

                string folder = Path.Combine(root, name);
                if (!Directory.Exists(folder)) continue;

                try
                {
                    Directory.Delete(folder, true);
                    string meta = folder + ".meta";
                    if (File.Exists(meta)) File.Delete(meta);
                    pruned.Add(name);
                }
                catch (Exception)
                {
                    // A folder held open elsewhere is reported as still present rather than as removed.
                }
            }

            WriteManifest(root, written);

            string report = "Installed " + written.Count + " skill(s) to " + root;
            if (pruned.Count > 0)
            {
                report += "; removed " + pruned.Count + " retired skill(s): " + string.Join(", ", pruned.ToArray());
            }

            if (missing.Count > 0)
            {
                report += " (skipped, document not found: " + string.Join(", ", missing.ToArray()) + ")";
            }

            if (indexChanged != null)
            {
                report += "; regenerated the subject block in " + indexChanged;
            }

            // Antigravity skills ship with the global doc-gate hook in ~/.gemini/config/hooks.json so
            // agents are mechanically required to read the conventions in full (and re-read after compaction).
            string gateNote = ConduitAntigravityGate.Install(client);
            if (!string.IsNullOrEmpty(gateNote))
            {
                report += "; " + gateNote;
            }

            return report + ".";
        }

        /// <summary>
        /// Removes only the skills this window generated, leaving any hand-made skills in the same folder
        /// untouched, and prunes the folder afterwards only when it is genuinely empty.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>A human-readable summary of the removal.</returns>
        internal static string Remove(string client)
        {
            // Antigravity's skills live in ~/.gemini/config/skills and are shared across every connected
            // Unity project. Keep them in place while any other Conduit entry remains in mcp_config.json.
            if (ConduitAntigravityGate.Handles(client))
            {
                string countError;
                int remaining = ConduitAntigravitySidecar.RemainingConnectedProjectCount(out countError);
                if (countError != null)
                {
                    return "Kept shared Antigravity skills: " + countError + ".";
                }

                if (remaining > 0)
                {
                    return "Kept shared Antigravity skills because " + remaining + " other project"
                        + (remaining == 1 ? " is" : "s are") + " still connected.";
                }
            }

            string root = SkillsRoot(client);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return "No skills folder to clean for " + client + ".";
            }

            var names = new List<string>();
            foreach (Subject subject in Subjects)
            {
                names.Add(subject.Name);
            }

            names.AddRange(VendoredNames());

            int removed = 0;
            foreach (string name in names)
            {
                string folder = Path.Combine(root, name);
                if (!Directory.Exists(folder))
                {
                    continue;
                }

                Directory.Delete(folder, true);
                string meta = folder + ".meta";
                if (File.Exists(meta))
                {
                    File.Delete(meta);
                }

                removed++;
            }

            // The record goes with the skills it describes, and it has to go before the emptiness test below
            // or it would keep an otherwise empty folder alive.
            string manifest = Path.Combine(root, MANIFEST_FILE);
            if (File.Exists(manifest))
            {
                try { File.Delete(manifest); }
                catch (Exception) { /* Leaves a stale record; the folder check below then keeps the folder. */ }
            }

            if (Directory.Exists(root) && Directory.GetFileSystemEntries(root).Length == 0)
            {
                Directory.Delete(root);
            }

            return "Removed " + removed + " Conduit skill(s) from " + root + ".";
        }

        #endregion

        #region Helpers

        /// <summary>Reads a source document the way every generated skill expects it.</summary>
        /// <param name="path">Path of an existing document.</param>
        /// <returns>LF-normalized, trimmed document text.</returns>
        private static string ReadSource(string path)
        {
            return File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd();
        }

        /// <summary>
        /// Writes a subject skill's generated files, pruning stale reference files from earlier installs.
        /// </summary>
        /// <param name="folder">Target skill folder.</param>
        /// <param name="subject">Subject registration entry.</param>
        /// <param name="rawSource">LF-normalized, trimmed source document text.</param>
        private static void WriteSubjectSkill(string folder, Subject subject, string rawSource)
        {
            var utf8 = new UTF8Encoding(false);
            string refsDir = Path.Combine(folder, "references");
            bool isSplit = subject.Splits != null && subject.Splits.Length > 0;

            if (isSplit) Directory.CreateDirectory(refsDir);
            else if (Directory.Exists(refsDir)) Directory.Delete(refsDir, true);

            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> file in BuildSubjectSkill(subject, rawSource))
            {
                File.WriteAllText(Path.Combine(folder, file.Key), file.Value, utf8);
                written.Add(Path.GetFileName(file.Key));
            }

            if (!isSplit) return;

            foreach (string existing in Directory.GetFiles(refsDir, "*.md"))
            {
                if (!written.Contains(Path.GetFileName(existing)))
                {
                    File.Delete(existing);
                }
            }
        }

        /// <summary>
        /// Builds a subject skill's SKILL.md and any lossless references/*.md files sliced by exact headings,
        /// without touching the disk, so an install and a staleness check agree on what is current.
        /// </summary>
        /// <param name="subject">Subject registration entry.</param>
        /// <param name="rawSource">LF-normalized, trimmed source document text.</param>
        /// <returns>File path relative to the skill folder, paired with its full text.</returns>
        private static List<KeyValuePair<string, string>> BuildSubjectSkill(Subject subject, string rawSource)
        {
            var files = new List<KeyValuePair<string, string>>();
            var builder = new StringBuilder();
            builder.Append("---\n");
            builder.Append("name: ").Append(subject.Name).Append('\n');
            builder.Append("description: ").Append(Quote(subject.Description)).Append('\n');
            builder.Append("metadata:\n");
            builder.Append("  author: ItsRenji\n");
            builder.Append("  tags: [unity, vrchat, conduit]\n");
            builder.Append("---\n\n");

            // The source is described rather than named: the index file's own name puts the word
            // "instructions" inside an HTML comment, which skill security scanners report as hidden ones.
            builder.Append("<!-- GENERATED by the Conduit window from the Docs file of the same name.");
            builder.Append(" Edit that document, then press Connect again to regenerate. -->\n\n");

            if (subject.Splits == null || subject.Splits.Length == 0)
            {
                builder.Append(rawSource).Append('\n');
                files.Add(new KeyValuePair<string, string>("SKILL.md", builder.ToString()));
                return files;
            }

            var extractedHeadings = new HashSet<string>(StringComparer.Ordinal);
            foreach (ReferenceSplit split in subject.Splits)
            {
                foreach (string heading in split.Headings)
                {
                    extractedHeadings.Add(heading);
                }
            }

            string preamble;
            List<KeyValuePair<string, string>> sections = SplitMarkdownSections(rawSource, extractedHeadings, out preamble);

            var sectionByHeading = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> pair in sections)
            {
                sectionByHeading[pair.Key] = pair.Value;
            }

            foreach (ReferenceSplit split in subject.Splits)
            {
                var refBuilder = new StringBuilder();
                foreach (string heading in split.Headings)
                {
                    string sectionBody;
                    if (!sectionByHeading.TryGetValue(heading, out sectionBody))
                    {
                        Debug.LogError(
                            "[ConduitSkills] Split heading '" + heading + "' not found in " + subject.File
                            + " while generating " + subject.Name + "/references/" + split.FileName + ".");
                        continue;
                    }

                    if (refBuilder.Length > 0) refBuilder.Append('\n');
                    refBuilder.Append(sectionBody);
                }

                files.Add(new KeyValuePair<string, string>(
                    "references/" + split.FileName, refBuilder.ToString().TrimEnd() + "\n"));
            }

            if (preamble.Length > 0)
            {
                builder.Append(preamble.TrimEnd()).Append("\n\n");
            }

            builder.Append("## Reference files\n\n");
            builder.Append("Detailed sections from `").Append(subject.File)
                   .Append("` are split verbatim into `references/` to stay within harness read caps (enforced by Conduit's doc-gate hook):\n\n");
            builder.Append("| File | Read when | Sections |\n| --- | --- | --- |\n");
            foreach (ReferenceSplit split in subject.Splits)
            {
                var strippedHeadings = new string[split.Headings.Length];
                for (int i = 0; i < split.Headings.Length; i++)
                {
                    string h = split.Headings[i];
                    if (h.StartsWith("### ", StringComparison.Ordinal)) strippedHeadings[i] = h.Substring(4);
                    else if (h.StartsWith("## ", StringComparison.Ordinal)) strippedHeadings[i] = h.Substring(3);
                    else strippedHeadings[i] = h;
                }

                builder.Append("| `references/").Append(split.FileName).Append("` | ")
                       .Append(split.WhenToRead).Append(" | ")
                       .Append(string.Join("; ", strippedHeadings)).Append(" |\n");
            }

            foreach (KeyValuePair<string, string> pair in sections)
            {
                if (extractedHeadings.Contains(pair.Key)) continue;
                builder.Append('\n').Append(pair.Value.TrimEnd()).Append('\n');
            }

            files.Add(new KeyValuePair<string, string>("SKILL.md", builder.ToString().TrimEnd() + "\n"));
            return files;
        }

        /// <summary>
        /// Splits a markdown document into its preamble and exact heading sections without modifying a single
        /// character of section content. Always splits on "## " lines, and also splits on any "### " line
        /// explicitly named in <paramref name="splitHeadings"/>.
        /// </summary>
        /// <param name="text">LF-normalized markdown document.</param>
        /// <param name="splitHeadings">Set of headings targeted by ReferenceSplit rules.</param>
        /// <param name="preamble">Receives everything before the first "## " line.</param>
        /// <returns>Ordered list of (heading line, full verbatim section text) pairs.</returns>
        private static List<KeyValuePair<string, string>> SplitMarkdownSections(
            string text,
            HashSet<string> splitHeadings,
            out string preamble)
        {
            string[] lines = text.Split('\n');
            var preambleBuilder = new StringBuilder();
            var sections = new List<KeyValuePair<string, string>>();

            string currentHeading = null;
            var currentBody = new StringBuilder();

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                bool isBoundary = line.StartsWith("## ", StringComparison.Ordinal)
                    || (currentHeading != null
                        && line.StartsWith("### ", StringComparison.Ordinal)
                        && splitHeadings != null
                        && splitHeadings.Contains(line));

                if (isBoundary)
                {
                    if (currentHeading != null)
                    {
                        sections.Add(new KeyValuePair<string, string>(currentHeading, currentBody.ToString()));
                        currentBody.Length = 0;
                    }

                    currentHeading = line;
                    currentBody.Append(line).Append('\n');
                }
                else if (currentHeading == null)
                {
                    preambleBuilder.Append(line).Append('\n');
                }
                else
                {
                    currentBody.Append(line).Append('\n');
                }
            }

            if (currentHeading != null)
            {
                sections.Add(new KeyValuePair<string, string>(currentHeading, currentBody.ToString()));
            }

            preamble = preambleBuilder.ToString();
            return sections;
        }

        /// <summary>
        /// Emits a YAML double-quoted scalar. Descriptions are long single-line prose, and a bare scalar
        /// containing a colon would silently truncate the frontmatter and stop the skill triggering at all.
        /// </summary>
        /// <param name="value">The description text to quote.</param>
        /// <returns>A safely quoted YAML scalar.</returns>
        private static string Quote(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        #endregion
    }
}
