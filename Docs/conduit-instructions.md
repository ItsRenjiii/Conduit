# Code conventions for agents working through Conduit

You edit a Unity / C# project (often UdonSharp / VRChat) through the Conduit bridge. Write professionally:
clean, exhaustively documented, tidy code, as if by one careful engineer. This is form and rigour, not
architecture: match these conventions and those of the files you touch.

**Only Conduit's source verbs are PROTECTED writes.** `udon-batch-edit`, `script-update-or-create(-batch)`,
`shader-batch-edit` and `shader-update-or-create` version every write; `file-history` / `file-restore` read
or restore it (time, operation, agent). Shell or native writes leave no version: overwritten bytes are
unrecoverable. Use the verbs because only they are undoable, not merely because of hard stop 6.

**This file is the index: only what applies to EVERY edit.** Subject matter lives in the sibling files below,
each mandatory reading before working on it. **No description of what Conduit's code currently DOES, and no
open work, belongs here** (paid by every session, stale once code moves; unfinished work goes in
`conduit-todo.md`). A nearly-universal rule belongs to its subject. Never lose the ROUTING: the table below
alone answers "which file owns this?" (`conduit-doc-style.md`).

**The skills are your live-measured VRChat field manual:** Creator Economy production patterns, Udon VM
performance and security limits, SDK DLL inspections and multi-client logs absent from pretraining. NVIDIA
SkillEvaluator Tier 3 A/B (`dataset-sufficiency-v1`): reading them lifted pass rates 41.7% -> 100%
(`conduit-udonsharp`) and 33.3% -> 100% (`conduit-networking`), quality 0.99-1.00, security 1.00. Read the
matching skill and its `references/*.md` first.

## ⛔ Hard stops

Listed because repeatedly ignored (not the most important), each costing real time more than once; kept here
so no context reset loses them. Full rule in the linked file. The stop sign marks a rule actually broken and
appears only on these numbered entries (a convention for these documents; rule 5's marker for code does not
contradict it). An unearned-looking marker is a defect to fix, never grounds to discount the rule.

1. **⛔ Errors seen after editing are STALE, not breakage.** UdonSharp recompiles per edit, so a batch floods
   the console with half-applied states. Do NOT re-read the file, recompile or react. Trust only the final
   compile: a `…finished` line, EVEN "finished with N error(s)", is it. Wanting to reimport or re-read over
   an on-screen error means you are off procedure. **Exception, a CURRENT error:** the compile failed, so an
   edit made while it stands is unproven: clear it, re-test. (`conduit-compile-console.md`)
2. **⛔ Edit prefabs in Prefab Mode, never via a scene instance** (an override only: not in the asset, not
   shipped, not on other instances). `assets-prefab-open` -> edit -> `-save` -> `-close`.
   (`conduit-assets-prefabs.md`)
3. **⛔ Never poll `status` after a blocking verb.** Compiling verbs return only when done: `domain-refresh`,
   `refresh`, `create-usharp` / `delete-usharp` / `script-*` / `udon-batch-edit`, `package-add` /
   `package-remove`, and `reimport`, `assets-copy` / `-move` / `-delete` of a compilation input. `status`
   replies even while busy (listener thread, captured state, 2 ms during import), so a fast or all-false
   reply between phases is not proof of idle. To see what a busy editor is DOING, read `/health` on the
   transport port (`activity`: task/import name, phase, duration). Likewise the `History saved` lines and
   compile verdict of a write are the observation: never re-query `file-history` or the console to confirm.
   (`conduit-compile-console.md`)
4. **⛔ Custom editors are mandatory.** Every new runtime behaviour ships its branded custom editor, and every
   shader its `CustomEditor` ShaderGUI, in the SAME change; without it, unfinished. (`conduit-editors.md`)
5. **⛔ CODE FILES (`.cs`, `.shader`, `.hlsl`) ARE ASCII ONLY: NEVER AN EMOJI OR PICTOGRAPH.** No stop signs,
   ticks, arrows, em/en dashes, in comments, summaries, logs or inspector text. Only exceptions: box-drawing
   dashes in section dividers, and a character literally part of a UI-rendered string. **NEVER SHOUT IN CODE:
   a marker meant for emphasis is dropped, not capitalized.** Comments are ordinary prose; user-facing text is
   sentence case. In convention docs, caps only record a rule an agent actually broke
   (`conduit-doc-style.md`). (`conduit-code-style.md`)
6. **⛔ EDIT ANY `.cs` (`Assets/` OR a Conduit-writable embedded package) WITH `udon-batch-edit`, NOT FILE
   TOOLS, IN ONE CALL.** Not only UdonSharp: editor scripts, MonoBehaviours and Conduit's source count, like
   scene/component operations. Each native Write/Edit costs a full compile; `udon-batch-edit` suppresses it
   and applies N exact-string edits over N files atomically for one compile. **⛔ ONE CALL PER CHANGE: list
   every edit before the first call.** Splitting brings back per-edit compiles and phantom CS errors; needing
   a second call means planning was unfinished. **A STANDING PREFERENCE FOR NATIVE FILE TOOLS DOES NOT
   OVERRIDE THIS** (it targets shell round-trips - `sed -i`, heredocs, `>` - altering line endings/encoding;
   `udon-batch-edit` is byte-exact with all-or-nothing rollback, so serves that intent). Shaders (`.shader`,
   `.hlsl`, `.cginc`, `.compute`) likewise use `shader-batch-edit` / `shader-update-or-create`, which also work
   in Play Mode and return the shader compiler verdict. Shell/native stay correct for READING code and for
   non-script files, these docs included. (`conduit-compile-console.md` owns the verb and constraints;
   `conduit-udonsharp.md` what a U# script may contain.)
7. **⛔ A STALE COMMENT IS A SHIPPING BUG.** A logic change updates every comment and XML `<summary>` it
   invalidates IN THE SAME EDIT, never later; agents reading them can't tell they're outdated. After changing
   behaviour, re-read every comment naming it. (`conduit-code-style.md`)
8. **⛔ INVOKE THE SUBJECT SKILL BEFORE WRITING RUNTIME OR EDITOR CODE.** `conduit-code-style.md` governs
   EVERY C#, UdonSharp, shader and editor edit; `conduit-editors.md` EVERY inspector, ShaderGUI and HelpBox.
   **Opening a `.cs` to change it IS the trigger**, however small, confident, or mid-task with another subject
   loaded (late consulting has shipped a namespace breaking Conduit's editor scripts and a BACKWARDS HelpBox
   rule). Open the file by hand only if the client lacks the skill.
9. **⛔ NEVER SEARCH A `conduit-*.md`: READ THE WHOLE DOCUMENT, by skill or from line one.** No grep, sed,
   head/tail, python, keyword scan or "relevant section". These are RULES: a search hides rules you didn't
   guess; **A SEARCH IS NOT A READ** and "I checked the docs" after one is false. All are short enough to read.
   **⛔ EQUALLY WHEN WRITING:** search shows which file MENTIONS a word, never which OWNS the subject (a search
   for "input" piled field and editor-window notes into the play-mode input file). Read the candidate whole,
   check its boundary, file with the OWNER. **Only carve-out, a POINTER sweep:** after renaming, moving or
   deleting something referenced (file, section, number), search all docs for the exact token you KNOW and
   act on EVERY hit; once you pick which hits matter, it's a content search again. (One sweep found a dead
   `§6` and validated ~250 cross-references.) "Does this file say X" / "where is rule Y" mean reading. Product
   code and assets may be searched normally. (`conduit-doc-style.md`)
10. **⛔ NEVER REFERENCE CONDUIT'S EXAMPLES FROM PRODUCT CODE.** Nothing outside `Samples~/Examples/` uses its
    stylesheets, types or assets (Conduit doesn't ship in products, so it breaks). Write your own, reproducing
    the example in FULL, every value: a partial copy reads as a defect. (`conduit-inspector-examples.md`)
11. **⛔ LOOK IT UP BEFORE WRITING: ENUMERATE, NEVER GREP.** Before claiming a member, type or event exists,
    ask the registry: `udon-exposure` (all 35,222 SDK node definitions), `type-find | members` (resolved type's
    surface), `udon-program | methods|externs|symbols` (what was compiled). A missed grep looks like absence;
    enumeration always returns a list. Reading costs seconds, a wrong assumption a compile cycle or debugging
    session, paid by you and the user. **⛔ NEVER SKIM A FILE YOU ARE ABOUT TO ACT ON** or generalise from
    half. Consult compiler and registry before writing. (`conduit-diagnostics.md`)
12. **⛔ CLICK BY LABEL, NEVER BY EYEBALLED COORDINATE.** `editor-window-click <window> | <label>` sends a real
    press resolved by the window's hit testing; `editor-window-controls` lists labels. **THREE COORDINATE FRAMES
    DISAGREE:** window rects are in POINTS, screen in pixels (`pixelsPerPoint`), and a screenshot frame differs
    from the displayed image size, so a scaled estimate hits something else plausibly. If a coordinate is
    unavoidable, verify ONE known landmark first. (`conduit-project-workflow.md`, `conduit-editors.md`)
13. **⛔ RUN IT, DON'T REASON: NO ENGINE BEHAVIOUR CLAIM UNTIL A VALUE COMES BACK.** Rule 11 says a member
    exists; only a run says what it DOES. A fluent wrong mechanism feels like a right one. Confident but false
    specimens: the serialized layer array is not `m_Layers` (`FindProperty` returns nothing); tags are table
    entries, so rename carries objects but remove-then-add silently untags all; lifecycle flags can't be
    polled from the update loop for loop-blocking work (1.63 s import with `isUpdating` true, never observed);
    `AddTag` silently no-ops on duplicate, unknown remove, empty name. Probing costs seconds: a `[MenuItem]` in
    a scratch folder under `Assets/`, run via `menu` once compiled, then delete it. "Should", "probably",
    "presumably", or coding a mechanism before a returned value, means probe. (`conduit-bridge-authoring.md`,
    `conduit-diagnostics.md`; scratch folder: `conduit-project-workflow.md`)
14. **⛔ SAFETY IN ALL CODE: BOUND EVERY WAIT, NARROW EVERY INPUT TO WHAT YOU EXPECT, NOTHING BLOCKING ON THE
    MAIN THREAD.** Written in, not added later; probes, throwaways, scratch menu items and diagnostics hang the
    editor too. A timeout on one operation doesn't cover the next (connect limit + unlimited read is
    unbounded); a silent accepting endpoint is normal. Match exact patterns, not prefixes, or you contact things
    that can't answer. Specimen: a `[MenuItem]` sync read on a silent IPC endpoint wedged the editor until
    killed; a prefix filter reached 5 endpoints though only 3 speak the protocol. So rule 13 probes still need
    bounds and a worker thread. (`conduit-bridge-authoring.md`, `conduit-code-style.md`)
15. **⛔ SWITCH OFF WHAT YOU SWITCHED ON TO MEASURE, BEFORE REPORTING.** `profiler-start` ↔ `-stop`,
    `profiler-record-start` ↔ `-record-stop` (restores profiler and window Record), re-disable modules enabled
    with `profiler-enable-module`; same for deep profile, debug logging, any editor state changed. Confirm via
    `profiler-get-status`: `enabled` and `recording` as before. Layout saves Record and re-enables it at every
    Unity start, profiling all later sessions (cost the owner play-mode frames for days).
    (`conduit-rendering-cost.md`)
16. **⛔ NEVER SHIP A NO-OP VERB REPORTING SUCCESS (a "done" stub cheats the caller), NOR TRUST AN UNVERIFIED
    REPLY.** Replies state what Unity reads back (before, after, disagreement), never the request. Specimen:
    `profiler-enable-module` stored the name in a Conduit dictionary and replied "Set profiler module 'GPU
    Usage' to True" while the window read it inactive; GPU time 0 was reported as data. A verb that can't do
    its job refuses with why; before acting on success, read real state. (`conduit-bridge-authoring.md`)

## Subject files - invoke the matching skill before you start

Each entry: what it OWNS, when to use, when NOT; match all three. Descriptions live here because skills fire
only on their own description, and this index alone is guaranteed in context after compaction. **Match on the
SUBJECT, not a noun** (a console message seen in play mode is the console file, not play-mode input); read all
entries (hard stop 9). Each file states its boundary at top.

<!-- CONDUIT-SUBJECTS:BEGIN -->

- **`conduit-code-style.md`** - Code style: correctness, hygiene, XML docs, naming, layout, gated logging. Use for ANY C#, UdonSharp, shader or editor code change, however small. Not for questions changing no code.
- **`conduit-project-workflow.md`** - Scoping/doing a change: surgical edits, reuse first, prefab-ready hierarchy, behaviour placement, editor builders, scene-view verification. Use when starting multi-step scene, prefab or asset changes. Not single-file code edits.
- **`conduit-compile-console.md`** - Compiling and console via Conduit: end-of-change flow, stale errors, blocking verbs, compile triggers. Use to compile, read console, interpret post-edit errors or finish a change. Not authoring code.
- **`conduit-udonsharp.md`** - UdonSharp rules: creating behaviours, adding U# components, proxy vs backing UdonBehaviour, language limits (static fields, field initializers), runtime textures, VRCUrl/string-download limits, persistence, Udon surface of VRC_ components (pickup, object sync, player camera). Use to write/edit/debug U# or ask what Udon can call on a component. Not sync/ownership/events (conduit-networking) or scene authoring of components (conduit-world-components).
- **`conduit-networking.md`** - Networking: sync modes and byte budget, syncable types, ownership transfer (SetOwner arbitrates nothing, OnOwnershipRequest runs on both), late joiners and replayed side effects, network events, underscore/NetworkCallable security, instantiation. Use to sync, transfer ownership, send events, fix second-player bugs. Not U# language rules (conduit-udonsharp).
- **`conduit-vrctween.md`** - VRCTween: creation API (Transform, UI, Renderer, audio, virtual values), VRCTweenHandle, ease/loop, callbacks, timescale, ChangeEndValue reuse, validation, networking, DOTween not Udon-callable. Use to animate over time or before a Lerp in Update. Not AnimationClips/Controllers (conduit-animator).
- **`conduit-audio.md`** - World audio: Play Mode ONSP vs VRChat Steam Audio, AudioSource + VRC_SpatialAudioSource without louder defaults, voice setters/getters for voice zones, set-only avatar audio, no world-wide voice block, Load Type cost, in-client Audio Sources debug page. Use to add/tune audio, import clips, write voice zones, judge sound. Not bundled video (conduit-video).
- **`conduit-vrchat-ui.md`** - World uGUI: canvas setup to respond, creating/reparenting objects, text/font traps, masks and stencil copies, ScrollRect sizing, button/hover states, input fields incl. VRCUrlInputField, second camera behind head-following HUD (layer split vs screen camera; its culling mask, FOV, aspect Udon-accessible). Use for world UI, HUD, or controls rendering but dead. Not UI Toolkit inspectors (conduit-inspector-examples, conduit-editors) or play-mode driving (conduit-vrc-input).
- **`conduit-build-validation.md`** - Build Panel and shipping: three SDK severities and which block, Auto Fix has no safety contract, fixes rewriting project settings or audio/materials, 100 MB Android cap, no world performance rank, instances keep old build after upload. Use for Build Panel questions, before Auto Fix, uploading. Not runtime code.
- **`conduit-player.md`** - VRCPlayerApi: per-client identity flags (never sync), movement setters/getters for restore, hand-mounted objects use tracking data not bones, local-only player tags, unreadable bulk query, language, others' PlayerObject, extra player events, stations don't tell who/whether occupied, drone API. Use for player properties, movement, stations, drones, per-player treatment. Not voice/avatar audio (conduit-audio) or ownership (conduit-networking).
- **`conduit-world-components.md`** - Authoring VRC_ components: non-whitelisted silently inert (Cloth off on Android), Maximum capacity hard vs Recommended hides, pickup/station requirements, mirror 4x VR cost, portals at scene root, camera dolly Collect Paths and Points, placement zones, billboards, velocity trackers, avatar raycasts vs your colliders/layers. Use to add/configure VRC_ components or before claiming a Unity component works. Not their Udon APIs (conduit-udonsharp, conduit-player, conduit-dynamics).
- **`conduit-layers.md`** - Tags, layers, masks, collision matrix: defining, overwrite confirm, VRChat-reserved layers restored at upload, user layers 22-31 by number, failed name lookup masks layer 31. Use to define/assign tags or layers, write masks, change collision. Not collider sizing/placing (conduit-scene-geometry).
- **`conduit-dynamics.md`** - VRChat Dynamics: ApplyConfigurationChanges after runtime writes, Contacts enter/exit only (CalculateProximity for held), silent 16-tag cap, PhysBone grab/pose events, no collider callbacks, six VRC Constraints and Udon source helpers replacing Sources, Advanced Proximity Parameters/Material Contacts for Udon. Use to add Contacts, PhysBones, Constraints or before concluding impossible. Not Unity colliders/triggers (conduit-scene-geometry).
- **`conduit-scene-geometry.md`** - Fitting colliders, triggers, bounds to geometry: mesh localAABB, imported root rotation, dead trigger diagnosis. Use to size/position them or debug detection. Not uGUI RectTransform (conduit-vrchat-ui).
- **`conduit-probuilder.md`** - ProBuilder via probuilder-*: output is ordinary mesh working in VRChat, face indexes shift after add/remove, baking needs lightmap UVs AND static flags (silent otherwise). Use to build/edit world geometry or ask if ProBuilder works. Not render cost (conduit-rendering-cost) or collider sizing (conduit-scene-geometry).
- **`conduit-navmesh.md`** - Udon-exposed NavMesh/AI/physics queries: 28 AI/NavMesh types (runtime navmesh data, query filters, triangulation), all casts (plain, All, NonAlloc), re-deriving after SDK update. Use before deeming these unavailable or hand-rolling them. Not pickup/input (conduit-vrc-input) or collider sizing (conduit-scene-geometry).
- **`conduit-performance.md`** - Udon cost: orders of magnitude slower than C#, public methods tax event dispatch, partial classes free, disable beats early-return Update, Stopwatch frame slicing, silently failing string APIs. Use before an Update, cross-behaviour call or bulk processing. Not sync bandwidth (conduit-networking) or render cost (conduit-rendering-cost).
- **`conduit-shaders.md`** - Shaders and Quest limits: don't lower #pragma target for mobile, guard GrabPass/screen-space with SHADER_API_MOBILE, bar for claiming a limitation. Use for .shader/.hlsl/.cginc, shader model, blend mode, or before Quest warnings. Not material wiring (conduit-assets-prefabs) or ShaderGUI (conduit-editors).
- **`conduit-lighting.md`** - Lighting bake, PC vs Android: baked AO only on Quest, per-platform lightmap resolution/size/bounces/reflection probes, dynamics and players unlit without light probes (3D placement), blurry bake/seam/dark avatar. Use to bake, place probes, judge Quest cost. Not shaders (conduit-shaders) or Android size cap (conduit-build-validation).
- **`conduit-rendering-cost.md`** - Render cost: Conduit profiler verbs (Deep Profile says which call, not cost), Built-in pipeline (no URP/SRP Batcher advice), static batching, GPU instancing, material = batch boundary, occlusion culling (transparent occluders, runtime OcclusionPortal), LOD authoring-only (LODGroup not in Udon), ASTC/triangle Android budgets. Use for slow worlds or before changing batching, culling, LOD, textures. Not Udon cost (conduit-performance), bake (conduit-lighting), shader cost (conduit-shaders).
- **`conduit-video.md`** - Bundled video: Udon VideoPlayer limits, many animations from ONE decoder by cropping a grid video (RawImage.uvRect), smaller than sprite flipbook, VP8/alpha encoding. Use to add video, animate UI, or choose video vs flipbook. Not URL players (conduit-video-players).
- **`conduit-video-players.md`** - URL players: BaseVRCVideoPlayer only Udon type (resolution, autoplay, AVPro speaker Inspector-only), exposed resync parts, PlayURL doesn't propagate (play from synced state), seek before OnVideoReady ignored, sync server clock stamp (milliseconds wraps), retryable VideoErrors, AVPro flicker. Use for VRCUrl streaming players or choosing between the two. Not bundled VideoClips (conduit-video).
- **`conduit-testing.md`** - Verifying worlds: ClientSim can't validate networking (misleads), Build and Test multi-client, Build and Reload loop, 3-client late-joiner test, client log location. Use to plan/claim network verification. Not compile/console (conduit-compile-console).
- **`conduit-vrc-input.md`** - Play-mode player driving and pickups via bridge: auto-hold, hold offset, placement, untrustworthy ClientSim reads. Use to drive the player, grab/place pickups, exercise gimmicks. Not editing outside play mode.
- **`conduit-assets-prefabs.md`** - Assets, prefabs, scenes: moves via editor, Prefab Mode edits, linkage/unpack modes, new world scene, hand-editing unitypackage. Use to move/rename/delete assets, edit prefabs, create scenes. Not code-only edits.
- **`conduit-editors.md`** - Inspectors/editor tooling: mandatory branded editor per behaviour, namespaces/folders, HelpBox, ShaderGUI duplicate header. Use for custom inspector, ShaderGUI, editor scripts. Not runtime code.
- **`conduit-inspector-examples.md`** - Shipped UI Toolkit inspector framework: 10 demos covering every attribute, control index, solved traps (deferred repaint, USS ties, tinting opaque sprite, IMGUI controls, load by GUID, progress surviving rebuild). Use BEFORE writing any inspector control, grouping, validation, picker, preview or collection UI. Not editor CONVENTIONS (conduit-editors).
- **`conduit-diagnostics.md`** - Mandatory diagnostic/design sequences with named checkpoints in output. Use for unobserved bug causes, failed first fix, before non-trivial builds. Not for already observed mechanisms.
- **`conduit-creator-economy.md`** - Creator Economy in Udon: exposed VRC.Economy members, ownership/purchase callbacks, supporter boards (ListProductOwners), UdonProduct authoring, listing-id vs product-id. Use for products, listings, purchases, ownership. Not general UI/networking.
- **`conduit-animator.md`** - AnimatorControllers, AvatarMasks, AnimationClips via native verbs: sole full-graph read-back, parameter type not editable, float equality never fires, blend thresholds recomputed on assign, layer/parameter arrays are copies. Use to create/edit animators, masks, clips. Not runtime animation code or verb payloads (catalogue).
- **`conduit-bridge-authoring.md`** - RULES for Conduit's code: command contract, blocking verbs across domain reload, async reporting, value/reference write traps, deploying to clients. Use to add/change a bridge command or MCP server. Not verb arguments (catalogue) or class internals (summaries).
- **`conduit-todo.md`** - Conduit backlog, unfinished only: open bugs, undiagnosed conditions, unanswered questions, wanted verbs. Use when working on Conduit or hitting a known condition. Not project work.
- **`conduit-doc-style.md`** - How to write conduit-*.md: index vs subject file, bullet length, discriminator over narration, deleting resolved entries. Use when editing them, not reading.
- **`conduit-guide.md`** - User setup of the Conduit window (ItsRenji/Conduit): connecting Claude Desktop, Cursor, Antigravity, Codex, OpenCode, buttons/chips, skills and hooks location and auto-sync, File History budget, troubleshooting. Use to help users operate Conduit. Not bridge code (conduit-bridge-authoring).
<!-- CONDUIT-SUBJECTS:END -->

The block above is GENERATED from `ConduitSkills.Subjects` (single registration point, also producing skill
descriptions). Don't hand-edit: change the array; it regenerates on next skills sync.

Task spanning two subjects: read both. Unsure: read `conduit-project-workflow.md` first, it routes. **These
files are the authority, ALWAYS read first. A gap means look further (SDK source, API, user), never fill from
memory.**

They are installed as SKILLS by the Conduit window (`ItsRenji/Conduit` > Connect) and loading = invoking the
skill (generated from source). Skills may self-load but can't be relied on: invoke deliberately. Without skill
support, reading the file is still required.

## Conduit tool discovery

- **New Conduit/Unity session (a compacted context IS one): call `unity-tool-list` unfiltered** to get the
  command map, not partial tool search. Filters (multi-term = OR) only narrow afterwards.
- `help`, `commands` and `unity-tool-list` (filtered too) also list server tools (`<required>`, `[optional]`,
  from the validating schema), exactly what `tools/list` serves YOU. A harness-gated tool shows only to that
  harness: never quote its name or arguments to another.
- No typed wrapper: search the exact verb name from `unity-tool-list`; meanwhile use `conduit-run`. A verb
  in `unity-tool-list` but not `tools/list` is an exposure defect, never grounds for a one-off editor script
  (`conduit-bridge-authoring.md`).
- **Prefer Conduit verbs over throwaway scripts or shell.** Shell for filesystem inspection and
  non-compiled files; Conduit owns scene, asset, component, prefab, play mode, console, screenshot, VRChat
  operations and UdonSharp scripts (hard stop 6).
- **Paths with spaces must never hit an unquoted shell variable** (`for f in $files`, `$(basename $d)`, bare
  `$path`): silent truncation, false success or wrong file. Prefer Edit/Write/Grep/Glob; in shell quote every
  expansion (`"$f"`) and pair `grep -rlZ` with `xargs -0`.
- **Spaces, pipes, backslashes, quotes are safe in every MCP tool and `conduit-run`** (structured JSON
  arguments, no pipe-delimited string).
