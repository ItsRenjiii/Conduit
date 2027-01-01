/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Installs the Conduit conventions as agent SKILLS beside the MCP server entry.
    ///
    /// Why skills and not just the injected instructions: the MCP `instructions` field is paid for by
    /// EVERY session in every project, so only the router belongs there. A skill costs nothing until the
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
            /// Optional verbatim heading splits extracted into references/*.md so large skills stay under
            /// harness read caps without removing or rewriting a single line of documentation.
            /// </summary>
            public ReferenceSplit[] Splits;
        }

        /// <summary>
        /// Every subject document shipped as a skill. <see cref="Subject.Description"/> stays compact and
        /// trigger-first so all 33 skills fit comfortably inside every harness's skill-list budget, while
        /// <see cref="Subject.IndexDescription"/> preserves the full routing detail in conduit-instructions.md.
        /// </summary>
        private static readonly Subject[] Subjects =
        {
            new Subject
            {
                Name             = "conduit-code-style",
                File             = "conduit-code-style.md",
                Description      = "Any C#, UdonSharp, shader or editor code edit: style, XML docs, naming, layout, logging. Not read-only Q&A.",
                IndexDescription = "Code style: correctness, hygiene, XML docs, naming, layout, gated logging. Use for ANY C#, UdonSharp, shader or editor code change, however small. Not for questions changing no code.",
            },
            new Subject
            {
                Name             = "conduit-project-workflow",
                File             = "conduit-project-workflow.md",
                Description      = "Multi-step scene, prefab or asset change: scoping, reuse, hierarchy, editor builders, visual checks. Not single-file.",
                IndexDescription = "Scoping/doing a change: surgical edits, reuse first, prefab-ready hierarchy, behaviour placement, editor builders, scene-view verification. Use when starting multi-step scene, prefab or asset changes. Not single-file code edits.",
            },
            new Subject
            {
                Name             = "conduit-compile-console",
                File             = "conduit-compile-console.md",
                Description      = "Compiling, Unity console, errors, finishing edits: blocking verbs, stale errors. Not code style.",
                IndexDescription = "Compiling and console via Conduit: end-of-change flow, stale errors, blocking verbs, compile triggers. Use to compile, read console, interpret post-edit errors or finish a change. Not authoring code.",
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
                Description      = "UdonSharp behaviours, U# limits, VRCUrl, persistence, Udon APIs on VRC_ components. Not sync (conduit-networking).",
                IndexDescription = "UdonSharp rules: creating behaviours, adding U# components, proxy vs backing UdonBehaviour, language limits (static fields, field initializers), runtime textures, VRCUrl/string-download limits, persistence, Udon surface of VRC_ components (pickup, object sync, player camera). Use to write/edit/debug U# or ask what Udon can call on a component. Not sync/ownership/events (conduit-networking) or scene authoring of components (conduit-world-components).",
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
                Description      = "Sync, ownership, network events, NetworkCallable, multi-player/late-joiner bugs. Not U# syntax.",
                IndexDescription = "Networking: sync modes and byte budget, syncable types, ownership transfer (SetOwner arbitrates nothing, OnOwnershipRequest runs on both), late joiners and replayed side effects, network events, underscore/NetworkCallable security, instantiation. Use to sync, transfer ownership, send events, fix second-player bugs. Not U# language rules (conduit-udonsharp).",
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
                        WhenToRead = "Using SendCustomNetworkEvent, [NetworkCallable], underscore-prefixed methods, or sender identity verification",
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
                Description      = "Animating transforms, UI, materials, audio or values with VRCTween, not Update Lerps. Not Animator clips.",
                IndexDescription = "VRCTween: creation API (Transform, UI, Renderer, audio, virtual values), VRCTweenHandle, ease/loop, callbacks, timescale, ChangeEndValue reuse, validation, networking, DOTween not Udon-callable. Use to animate over time or before a Lerp in Update. Not AnimationClips/Controllers (conduit-animator).",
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
                        WhenToRead = "Using VRCTween callbacks, update timing/timescale, ease types, loops/paths, ChangeEndValue, or validation behaviour",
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
                Description      = "World audio, VRC_SpatialAudioSource, voice zones, avatar audio, clip Load Type, Steam Audio vs ONSP. Not video.",
                IndexDescription = "World audio: Play Mode ONSP vs VRChat Steam Audio, AudioSource + VRC_SpatialAudioSource without louder defaults, voice setters/getters for voice zones, set-only avatar audio, no world-wide voice block, Load Type cost, in-client Audio Sources debug page. Use to add/tune audio, import clips, write voice zones, judge sound. Not bundled video (conduit-video).",
            },
            new Subject
            {
                Name             = "conduit-vrchat-ui",
                File             = "conduit-vrchat-ui.md",
                Description      = "World uGUI canvases, HUDs, text, masks, ScrollRects, buttons, VRCUrlInputField. Not UI Toolkit (conduit-editors).",
                IndexDescription = "World uGUI: canvas setup to respond, creating/reparenting objects, text/font traps, masks and stencil copies, ScrollRect sizing, button/hover states, input fields incl. VRCUrlInputField, second camera behind head-following HUD (layer split vs screen camera; its culling mask, FOV, aspect Udon-accessible). Use for world UI, HUD, or controls rendering but dead. Not UI Toolkit inspectors (conduit-inspector-examples, conduit-editors) or play-mode driving (conduit-vrc-input).",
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
                Description      = "VRChat Build Panel, Auto Fix, 100 MB Android cap, uploading worlds. Not runtime U#.",
                IndexDescription = "Build Panel and shipping: three SDK severities and which block, Auto Fix has no safety contract, fixes rewriting project settings or audio/materials, 100 MB Android cap, no world performance rank, instances keep old build after upload. Use for Build Panel questions, before Auto Fix, uploading. Not runtime code.",
            },
            new Subject
            {
                Name             = "conduit-player",
                File             = "conduit-player.md",
                Description      = "VRCPlayerApi: identity, movement, tracking, player tags, PlayerObject, stations, drones. Not audio/ownership.",
                IndexDescription = "VRCPlayerApi: per-client identity flags (never sync), movement setters/getters for restore, hand-mounted objects use tracking data not bones, local-only player tags, unreadable bulk query, language, others' PlayerObject, extra player events, stations don't tell who/whether occupied, drone API. Use for player properties, movement, stations, drones, per-player treatment. Not voice/avatar audio (conduit-audio) or ownership (conduit-networking).",
            },
            new Subject
            {
                Name             = "conduit-world-components",
                File             = "conduit-world-components.md",
                Description      = "Authoring VRC_ components (pickup, station, mirror, portal, dolly, capacity, whitelist, avatar raycasts). Not Udon.",
                IndexDescription = "Authoring VRC_ components: non-whitelisted silently inert (Cloth off on Android), Maximum capacity hard vs Recommended hides, pickup/station requirements, mirror 4x VR cost, portals at scene root, camera dolly Collect Paths and Points, placement zones, billboards, velocity trackers, avatar raycasts vs your colliders/layers. Use to add/configure VRC_ components or before claiming a Unity component works. Not their Udon APIs (conduit-udonsharp, conduit-player, conduit-dynamics).",
            },
            new Subject
            {
                Name             = "conduit-layers",
                File             = "conduit-layers.md",
                Description      = "Tags, layers, LayerMasks, reserved VRChat layers, user layers 22-31, collision matrix. Not collider sizing.",
                IndexDescription = "Tags, layers, masks, collision matrix: defining, overwrite confirm, VRChat-reserved layers restored at upload, user layers 22-31 by number, failed name lookup masks layer 31. Use to define/assign tags or layers, write masks, change collision. Not collider sizing/placing (conduit-scene-geometry).",
            },
            new Subject
            {
                Name             = "conduit-dynamics",
                File             = "conduit-dynamics.md",
                Description      = "VRChat Contacts, PhysBones, VRC Constraints (ApplyConfigurationChanges, proximity, sources). Not Unity colliders.",
                IndexDescription = "VRChat Dynamics: ApplyConfigurationChanges after runtime writes, Contacts enter/exit only (CalculateProximity for held), silent 16-tag cap, PhysBone grab/pose events, no collider callbacks, six VRC Constraints and Udon source helpers replacing Sources, Advanced Proximity Parameters/Material Contacts for Udon. Use to add Contacts, PhysBones, Constraints or before concluding impossible. Not Unity colliders/triggers (conduit-scene-geometry).",
            },
            new Subject
            {
                Name             = "conduit-scene-geometry",
                File             = "conduit-scene-geometry.md",
                Description      = "Sizing/placing colliders, triggers, bounds against mesh (localAABB, root rotation, dead triggers). Not uGUI.",
                IndexDescription = "Fitting colliders, triggers, bounds to geometry: mesh localAABB, imported root rotation, dead trigger diagnosis. Use to size/position them or debug detection. Not uGUI RectTransform (conduit-vrchat-ui).",
            },
            new Subject
            {
                Name             = "conduit-probuilder",
                File             = "conduit-probuilder.md",
                Description      = "Modelling world meshes with probuilder-* verbs: face indices, lightmap UVs, static flags. Not render cost.",
                IndexDescription = "ProBuilder via probuilder-*: output is ordinary mesh working in VRChat, face indexes shift after add/remove, baking needs lightmap UVs AND static flags (silent otherwise). Use to build/edit world geometry or ask if ProBuilder works. Not render cost (conduit-rendering-cost) or collider sizing (conduit-scene-geometry).",
            },
            new Subject
            {
                Name             = "conduit-navmesh",
                File             = "conduit-navmesh.md",
                Description      = "Before assuming a NavMesh, AI or physics cast API is missing in Udon. Not collider sizing.",
                IndexDescription = "Udon-exposed NavMesh/AI/physics queries: 28 AI/NavMesh types (runtime navmesh data, query filters, triangulation), all casts (plain, All, NonAlloc), re-deriving after SDK update. Use before deeming these unavailable or hand-rolling them. Not pickup/input (conduit-vrc-input) or collider sizing (conduit-scene-geometry).",
            },
            new Subject
            {
                Name             = "conduit-performance",
                File             = "conduit-performance.md",
                Description      = "Before Udon Update, cross-behaviour or batch loops: cost model, public method tax, frame slicing.",
                IndexDescription = "Udon cost: orders of magnitude slower than C#, public methods tax event dispatch, partial classes free, disable beats early-return Update, Stopwatch frame slicing, silently failing string APIs. Use before an Update, cross-behaviour call or bulk processing. Not sync bandwidth (conduit-networking) or render cost (conduit-rendering-cost).",
            },
            new Subject
            {
                Name             = "conduit-shaders",
                File             = "conduit-shaders.md",
                Description      = ".shader/.hlsl/.cginc edits, Quest shader limits (SHADER_API_MOBILE, GrabPass, HDR bloom). Not ShaderGUI.",
                IndexDescription = "Shaders and Quest limits: don't lower #pragma target for mobile, guard GrabPass/screen-space with SHADER_API_MOBILE, bar for claiming a limitation. Use for .shader/.hlsl/.cginc, shader model, blend mode, or before Quest warnings. Not material wiring (conduit-assets-prefabs) or ShaderGUI (conduit-editors).",
            },
            new Subject
            {
                Name             = "conduit-lighting",
                File             = "conduit-lighting.md",
                Description      = "Light baking, light/reflection probes, PC vs Android lightmaps, baked AO, dark avatars/seams. Not shaders.",
                IndexDescription = "Lighting bake, PC vs Android: baked AO only on Quest, per-platform lightmap resolution/size/bounces/reflection probes, dynamics and players unlit without light probes (3D placement), blurry bake/seam/dark avatar. Use to bake, place probes, judge Quest cost. Not shaders (conduit-shaders) or Android size cap (conduit-build-validation).",
            },
            new Subject
            {
                Name             = "conduit-rendering-cost",
                File             = "conduit-rendering-cost.md",
                Description      = "Profiling/reducing render cost: batching, instancing, occlusion, LOD, Android budgets. Not Udon CPU.",
                IndexDescription = "Render cost: Conduit profiler verbs (Deep Profile says which call, not cost), Built-in pipeline (no URP/SRP Batcher advice), static batching, GPU instancing, material = batch boundary, occlusion culling (transparent occluders, runtime OcclusionPortal), LOD authoring-only (LODGroup not in Udon), ASTC/triangle Android budgets. Use for slow worlds or before changing batching, culling, LOD, textures. Not Udon cost (conduit-performance), bake (conduit-lighting), shader cost (conduit-shaders).",
            },
            new Subject
            {
                Name             = "conduit-video",
                File             = "conduit-video.md",
                Description      = "Bundled VideoClips, grid video cropping (RawImage.uvRect), VP8/alpha. Not URL players.",
                IndexDescription = "Bundled video: Udon VideoPlayer limits, many animations from ONE decoder by cropping a grid video (RawImage.uvRect), smaller than sprite flipbook, VP8/alpha encoding. Use to add video, animate UI, or choose video vs flipbook. Not URL players (conduit-video-players).",
            },
            new Subject
            {
                Name             = "conduit-video-players",
                File             = "conduit-video-players.md",
                Description      = "URL video players (BaseVRCVideoPlayer, AVPro, synced PlayURL, seek, server clock, retries). Not bundled clips.",
                IndexDescription = "URL players: BaseVRCVideoPlayer only Udon type (resolution, autoplay, AVPro speaker Inspector-only), exposed resync parts, PlayURL doesn't propagate (play from synced state), seek before OnVideoReady ignored, sync server clock stamp (milliseconds wraps), retryable VideoErrors, AVPro flicker. Use for VRCUrl streaming players or choosing between the two. Not bundled VideoClips (conduit-video).",
            },
            new Subject
            {
                Name             = "conduit-testing",
                File             = "conduit-testing.md",
                Description      = "Verifying networked worlds: ClientSim limits, multi-client Build and Test, late-joiner tests, client logs.",
                IndexDescription = "Verifying worlds: ClientSim can't validate networking (misleads), Build and Test multi-client, Build and Reload loop, 3-client late-joiner test, client log location. Use to plan/claim network verification. Not compile/console (conduit-compile-console).",
            },
            new Subject
            {
                Name             = "conduit-vrc-input",
                File             = "conduit-vrc-input.md",
                Description      = "Play Mode: driving the player, grabbing/placing pickups, testing gimmicks via the bridge.",
                IndexDescription = "Play-mode player driving and pickups via bridge: auto-hold, hold offset, placement, untrustworthy ClientSim reads. Use to drive the player, grab/place pickups, exercise gimmicks. Not editing outside play mode.",
            },
            new Subject
            {
                Name             = "conduit-assets-prefabs",
                File             = "conduit-assets-prefabs.md",
                Description      = "Moving/renaming/deleting assets, Prefab Mode edits, unpacking, new scenes, unitypackages.",
                IndexDescription = "Assets, prefabs, scenes: moves via editor, Prefab Mode edits, linkage/unpack modes, new world scene, hand-editing unitypackage. Use to move/rename/delete assets, edit prefabs, create scenes. Not code-only edits.",
            },
            new Subject
            {
                Name             = "conduit-editors",
                File             = "conduit-editors.md",
                Description      = "Use when writing or editing custom inspectors, ShaderGUIs, or editor scripts: mandatory branded editors, namespaces, folders, and HelpBoxes.",
                IndexDescription = "Inspectors/editor tooling: mandatory branded editor per behaviour, namespaces/folders, HelpBox, ShaderGUI duplicate header. Use for custom inspector, ShaderGUI, editor scripts. Not runtime code.",
            },
            new Subject
            {
                Name             = "conduit-inspector-examples",
                File             = "conduit-inspector-examples.md",
                Description      = "Before any UI Toolkit inspector control, picker, preview or collection UI: shipped examples and traps.",
                IndexDescription = "Shipped UI Toolkit inspector framework: 10 demos covering every attribute, control index, solved traps (deferred repaint, USS ties, tinting opaque sprite, IMGUI controls, load by GUID, progress surviving rebuild). Use BEFORE writing any inspector control, grouping, validation, picker, preview or collection UI. Not editor CONVENTIONS (conduit-editors).",
            },
            new Subject
            {
                Name             = "conduit-diagnostics",
                File             = "conduit-diagnostics.md",
                Description      = "Unobserved bug, failed first fix, or non-trivial design: mandatory diagnostic/design checkpoints.",
                IndexDescription = "Mandatory diagnostic/design sequences with named checkpoints in output. Use for unobserved bug causes, failed first fix, before non-trivial builds. Not for already observed mechanisms.",
            },
            new Subject
            {
                Name             = "conduit-creator-economy",
                File             = "conduit-creator-economy.md",
                Description      = "Creator Economy in Udon: VRC.Economy, purchases, ownership callbacks, UdonProduct, listing IDs.",
                IndexDescription = "Creator Economy in Udon: exposed VRC.Economy members, ownership/purchase callbacks, supporter boards (ListProductOwners), UdonProduct authoring, listing-id vs product-id. Use for products, listings, purchases, ownership. Not general UI/networking.",
            },
            new Subject
            {
                Name             = "conduit-animator",
                File             = "conduit-animator.md",
                Description      = "AnimatorControllers, AvatarMasks, AnimationClips via Conduit verbs: read-back, parameter/blend traps.",
                IndexDescription = "AnimatorControllers, AvatarMasks, AnimationClips via native verbs: sole full-graph read-back, parameter type not editable, float equality never fires, blend thresholds recomputed on assign, layer/parameter arrays are copies. Use to create/edit animators, masks, clips. Not runtime animation code or verb payloads (catalogue).",
            },
            new Subject
            {
                Name             = "conduit-bridge-authoring",
                File             = "conduit-bridge-authoring.md",
                Description      = "Adding/changing Conduit bridge commands or MCP server: contracts, blocking verbs, reloads, value writes.",
                IndexDescription = "RULES for Conduit's code: command contract, blocking verbs across domain reload, async reporting, value/reference write traps, deploying to clients. Use to add/change a bridge command or MCP server. Not verb arguments (catalogue) or class internals (summaries).",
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
                Description      = "Work on Conduit itself or a known open bridge bug, condition or wanted verb. Not project work.",
                IndexDescription = "Conduit backlog, unfinished only: open bugs, undiagnosed conditions, unanswered questions, wanted verbs. Use when working on Conduit or hitting a known condition. Not project work.",
            },
            new Subject
            {
                Name             = "conduit-doc-style",
                File             = "conduit-doc-style.md",
                Description      = "Editing any conduit-*.md: index vs subject scope, bullet rules, retiring entries.",
                IndexDescription = "How to write conduit-*.md: index vs subject file, bullet length, discriminator over narration, deleting resolved entries. Use when editing them, not reading.",
            },
            new Subject
            {
                Name             = "conduit-guide",
                File             = "conduit-guide.md",
                Description      = "Explaining/troubleshooting the Conduit window: client connections, skill sync, hooks, file history. Not code.",
                IndexDescription = "User setup of the Conduit window (ItsRenji/Conduit): connecting Claude Desktop, Cursor, Antigravity, Codex, OpenCode, buttons/chips, skills and hooks location and auto-sync, File History budget, troubleshooting. Use to help users operate Conduit. Not bridge code (conduit-bridge-authoring).",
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
        /// Whether an installed skill is older than the document it was generated from, so the window can
        /// tell the user to re-install after the conventions are edited rather than silently serving a
        /// stale copy - the exact drift a copy-on-install design has to answer for.
        /// </summary>
        /// <param name="client">Client display name.</param>
        /// <returns>True when at least one source document is newer than its generated skill.</returns>
        internal static bool IsStale(string client)
        {
            string root = SkillsRoot(client);
            if (string.IsNullOrEmpty(root) || !IsInstalled(client))
            {
                return false;
            }

            foreach (Subject subject in Subjects)
            {
                string source = Path.Combine(DocsRoot(), subject.File);
                string target = Path.Combine(root, subject.Name, "SKILL.md");
                if (!File.Exists(source) || !File.Exists(target)) continue;

                DateTime sourceWritten = File.GetLastWriteTimeUtc(source);
                if (sourceWritten > File.GetLastWriteTimeUtc(target))
                {
                    return true;
                }

                if (subject.Splits != null)
                {
                    foreach (ReferenceSplit split in subject.Splits)
                    {
                        string refTarget = Path.Combine(root, subject.Name, "references", split.FileName);
                        if (!File.Exists(refTarget) || sourceWritten > File.GetLastWriteTimeUtc(refTarget))
                        {
                            return true;
                        }
                    }
                }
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

        /// <summary>Opening marker of the generated subject block inside the index document.</summary>
        private const string INDEX_BEGIN = "<!-- CONDUIT-SUBJECTS:BEGIN -->";

        /// <summary>Closing marker of the generated subject block inside the index document.</summary>
        private const string INDEX_END = "<!-- CONDUIT-SUBJECTS:END -->";

        /// <summary>The router document, which is injected into every agent's prompt.</summary>
        private const string INDEX_FILE = "conduit-instructions.md";

        /// <summary>
        /// Rewrites the generated subject block in the index document from <see cref="Subjects"/>.
        /// <para>
        /// The index carries the FULL descriptions rather than a terse trigger list, because it is the one
        /// document guaranteed to be in context after a compaction. A skill's own description cannot route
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
        /// <returns>Markdown bullet list, one entry per subject.</returns>
        private static string BuildSubjectDescriptions()
        {
            var builder = new StringBuilder();
            foreach (Subject subject in Subjects)
            {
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
                    if (name.Length > 0) names.Add(name);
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

        /// <summary>Records the skill names just installed, replacing any previous record.</summary>
        /// <param name="root">The client's skills folder.</param>
        /// <param name="names">Names written by this install.</param>
        private static void WriteManifest(string root, List<string> names)
        {
            try
            {
                File.WriteAllText(
                    Path.Combine(root, MANIFEST_FILE),
                    string.Join("\n", names.ToArray()) + "\n",
                    new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // Failing to record leaves the next install unable to prune, which costs a stale folder.
                // Failing the whole install over it would cost the client every skill it came for.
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

                string rawSource = File.ReadAllText(source).Replace("\r\n", "\n").TrimEnd();
                WriteSubjectSkill(folder, subject, rawSource);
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

            // The index is regenerated from the same array that produced the skills, so the router and the
            // skill descriptions cannot drift apart and adding a subject stays a single registration.
            string indexChanged = SyncIndexDocument();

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

        /// <summary>
        /// Writes a subject skill's SKILL.md and any lossless references/*.md files sliced by exact level-2
        /// headings, pruning stale reference files from earlier installs.
        /// </summary>
        /// <param name="folder">Target skill folder.</param>
        /// <param name="subject">Subject registration entry.</param>
        /// <param name="rawSource">LF-normalized, trimmed source document text.</param>
        private static void WriteSubjectSkill(string folder, Subject subject, string rawSource)
        {
            var utf8 = new UTF8Encoding(false);
            string refsDir = Path.Combine(folder, "references");

            var builder = new StringBuilder();
            builder.Append("---\n");
            builder.Append("name: ").Append(subject.Name).Append('\n');
            builder.Append("description: ").Append(Quote(subject.Description)).Append('\n');
            builder.Append("metadata:\n");
            builder.Append("  author: ItsRenji\n");
            builder.Append("  tags: [unity, vrchat, conduit]\n");
            builder.Append("---\n\n");
            builder.Append("<!-- GENERATED by the Conduit window from ").Append(subject.File);
            builder.Append(". Edit that document, then press Connect again to regenerate. -->\n\n");

            if (subject.Splits == null || subject.Splits.Length == 0)
            {
                if (Directory.Exists(refsDir))
                {
                    Directory.Delete(refsDir, true);
                }

                builder.Append(rawSource).Append('\n');
                File.WriteAllText(Path.Combine(folder, "SKILL.md"), builder.ToString(), utf8);
                return;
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

            Directory.CreateDirectory(refsDir);
            var writtenRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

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

                string refPath = Path.Combine(refsDir, split.FileName);
                File.WriteAllText(refPath, refBuilder.ToString().TrimEnd() + "\n", utf8);
                writtenRefs.Add(split.FileName);
            }

            foreach (string existing in Directory.GetFiles(refsDir, "*.md"))
            {
                if (!writtenRefs.Contains(Path.GetFileName(existing)))
                {
                    File.Delete(existing);
                }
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

            File.WriteAllText(Path.Combine(folder, "SKILL.md"), builder.ToString().TrimEnd() + "\n", utf8);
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
