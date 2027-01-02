# Changelog

All notable changes to Conduit are recorded here. Versions follow [Semantic Versioning](https://semver.org/).

## 1.2.1 - 2027-01-02

### Fixed

- Fixed Conduit failing to compile with ProBuilder 6 on Unity 6, which took the whole bridge down as soon as ProBuilder was installed. ProBuilder 6 renamed its corner pivot from `FirstCorner` to `FirstVertex`; Conduit now works with both, so Unity 2022 projects on ProBuilder 5 are unchanged.
- Replaced the two object searches that Unity 6 marks as obsolete.

## 1.2.0 - 2027-01-01

This release cuts how much Conduit puts into an agent's context, prompted by [@jojos38's feedback](https://github.com/ItsRenjiii/conduit-unity-mcp/pull/3). Building the same small synced door before and after, one run each in Claude Code, the agent read 43% less Conduit text and the job added 31% less context (260k down to 179k tokens). The later run also left out the custom inspector, which agents no longer build unasked.

### Added

- Added a short opener for Claude clients. Claude Code cuts MCP server instructions at 4,096 characters, so it only ever saw the start of `conduit-instructions.md` and then had to read the whole file. It now gets about 2,300 characters that fit whole and say which skills to load and when. Every other client still gets the full text.
- Added the routing index as its own `conduit-instructions` skill, split word for word into the hard stops and two subject lists, so an agent can load the rules without the routing tables.
- Added a compact reference for all 53 inspector attributes to `conduit-inspector-examples`, so using one no longer means opening the 53 KB source file. `verify_skills.py` fails if the two disagree.

### Changed

- Custom inspectors are now optional. Agents follow the project's own inspector style, or Unity's default one, and build one with Conduit's framework only when the user wants it, after saying that it uses more tokens.
- Inspectors built from the framework use the project's own namespace, and show a logo only if the project supplies one.
- Narrowed when agents load the network events, VRCTween callbacks, compile and console, and project workflow documents, and told them to load each subject when they reach that part of the work.
- The reminder on authoring results now offers the index skill and its hard stops as well as the full file.

### Fixed

- Fixed skill auto-sync missing changes made only to a skill's description or "Read when" text. It compared file dates, so a client could keep the old text until a document also changed. It now compares the generated content.
- Fixed a skills install copying the index before regenerating it, which could leave the installed copy one step behind.
- Fixed the swapped summaries on `ShowInInspector` and `DisplayAsString`, and the `Validate` summary that left out `ValidationResult`.

### Removed

- Removed the ItsRenji logo from the inspector example. It is the author's mark and was never meant for other people's inspectors.

## 1.1.2 - 2027-01-01

### Changed

- Renamed `conduit-navmesh` (`Docs/conduit-navmesh.md`) to `conduit-physics-navigation-and-navmesh` (`Docs/conduit-physics-navigation-and-navmesh.md`) and updated its skill and index trigger descriptions so agents working on NavMesh-free physics steering, volumetric casts, grounding, or world probing discover all 15 exposed PhysX query families (`CapsuleCast`, `BoxCast`, `SphereCast`, `Overlap*NonAlloc`, `ComputePenetration`, `ClosestPoint`) alongside the 28 AI/NavMesh types.

## 1.1.1 - 2026-12-30

### Added

- Bundled the current cursive `ItsRenjiLogo.png` inside `Samples~/Examples/Inspector/Resources/` (with alpha transparency enabled and mipmaps/NPOT disabled) and documented it in `Docs/conduit-inspector-examples.md` so both imported demos and copied product inspectors carry the right brand mark out of the box.

### Fixed

- Fixed Unity 2022 dark-skin hover leaks across `Samples~/Examples/Inspector/Editor/ItsRenjiInspector.uss`: added `:hover:enabled`, `:focus:enabled`, and `:active:enabled` rules covering labels, text/object/popup/enum/layer/mask/tag fields, object-field selectors, toggles, sliders, and list items so `.ir-root` overrides strictly outrank Unity's built-in `:hover:enabled` selectors.
- Fixed the array/struct foldout chevron hover regression in `ItsRenjiInspector.uss` by overriding `.unity-foldout__toggle:hover > .unity-toggle__input > .unity-toggle__checkmark` (and `:checked:hover`) after `.unity-toggle:hover` and removing the duplicate `.unity-foldout__toggle > .unity-toggle__input:hover` background override.

## 1.1.0 - 2026-12-30

### Added

- Added `script-update-or-create-batch` (`ConduitTools.Script.cs`) for creating or whole-file rewriting any number of C# `.cs` files atomically in one call with one compile and full `.conduit/history` pre- and post-write snapshotting, UTF-8 BOM preservation, UdonSharp auto-compile suppression, read-hash registration for immediate follow-up `udon-batch-edit` calls, and refusal of brand-new unlinked `UdonSharpBehaviour` scripts in Worlds projects.
- Added the declarative typed-JSON dispatch registry (`Editor/ConduitVerbRegistry.cs` and `Editor/ConduitVerbRegistry.Catalog.cs`) binding all 308 bridge verbs directly to compiled static `Func<ConduitArgs, string>` delegates with zero intermediate command strings, zero positional token sliding, and explicit `ConduitVerbKind` (`Read`, `Control`, `Authoring`) classification.
- Added `Editor/Tests/ConduitJsonDispatchAdversarialGate.cs` (`Tools/Conduit Gates/Verify JSON dispatch adversarial contract`, 11/11 checks) verifying pipe (` | `), backslash, quote, omitted middle optional, empty-string field clearing, unescaped regex alternation (`|`), and `.conduit/history` diff/restore round-trips.

### Changed

- Cut all internal dispatch, `ConduitMcpEndpoint`, `ConduitHttpTransport` (`POST /command`, `application/json`, `8 MiB` body cap, `415` on non-JSON `Content-Type`), `conduit-run` (`{ verb, arguments }`), and `ConduitJobLedger` (`SCHEMA_VERSION = 2`, structured `{ verb, args }` records with automatic pruning of retired v1 records and seamless cross-version `waiting_for_reload` socket handoff upgrade) over to end-to-end structured JSON while keeping every existing MCP tool `inputSchema` and `.conduit/history` (`versions.pack`) 100% compatible.
- Measured end-to-end dispatch and catalogue build speedups on Unity 2022.3.22f1: `ConduitMcpCatalog` build `3.05x` faster (`12.83 ms` -> `4.20 ms`), `udon-batch-edit` argument pipeline `5.54x` faster (`116.4 µs` -> `21.0 µs`), `rename-object` `2.11x` faster (`0 B` managed GC delta), `unity-tool-list` `2.05x` faster, and `ping` `1.82x` faster (`0 B` managed GC delta).
- Updated `Harness/conduit-antigravity-gate.mjs` (`9/9` automated enforcement tests) to inspect structured `conduit-run` `{ verb, arguments }` payloads, cover `script-update-or-create-batch` across both runtime UdonSharp references and native file-tool protection, and auto-satisfy `conduit-bridge-authoring` split references.

### Fixed

- Fixed `script-read` and `profiler-get-script-stats` emitting false authoring reminders by replacing prefix-regex authoring heuristics with declarative `ConduitVerbKind` metadata on every verb.
- Fixed `gameobject-create` and `assets-prefab-instantiate` pre-validating optional `parent` targets before creating or instantiating scene objects so an invalid parent never leaves a stray root GameObject behind.
- Fixed `ConduitReloadResponseHandoff` reconciling held HTTP sockets against `ConduitJobLedger` after domain reloads across schema upgrades.

### Removed

- Removed legacy pipe-delimited string-command parsing (`Editor/ConduitSectionCodec.cs`, `Editor/ConduitToolCatalog.cs`, `ClassifyParseMode`, and all `Repair*` schema patches).

## 1.0.29 - 2026-12-29

### Fixed

- Fixed `ConduitUpdateWindow` popping up on top of other applications while Unity was unfocused: `ConduitUpdateChecker` now defers background update notifications in `SessionState` until `InternalEditorUtility.isApplicationActive` is true (re-checking installed, skipped, and session-dismissed state on focus), and `ConduitUpdateWindow` now opens as a standard non-utility `EditorWindow` (`GetWindow(..., false, ...)` + `Show()`) with serialized version fields that survive domain reloads.

## 1.0.28 - 2026-12-29

### Fixed

- Resolved cross-skill contradictions and stale references across 18 `Docs/conduit-*.md` files (reconciled `conduit-editors.md` stylesheet rule with `conduit-inspector-examples.md`, fixed `status` vs `/health` description in `conduit-compile-console.md`, reconciled `ProjectSettings/DynamicsManager.asset` vs `VRCSceneDescriptor.layerCollisionArr` in `conduit-layers.md` and `conduit-assets-prefabs.md`, moved AVPro Play Mode shim setup from `conduit-video.md` to `conduit-video-players.md`, and fixed the inverted `VRChat/Mobile/Lightmapped` shader name in `conduit-lighting.md`).
- Added concise in-context 1-line rules with sibling pointers for high-impact traps (`Button.OnClick` backing `UdonBehaviour` and `IsOwner` guards in `conduit-vrchat-ui.md`, `VRCUrl.Empty` autoplay in `conduit-video-players.md`, `AssetPreviews.cpp` crash and Prefab Mode verb loop in `conduit-assets-prefabs.md`, Built-in RP in `conduit-shaders.md`, `CheckFogSettings` / `VRCObjectSync` / Android shader whitelist in `conduit-build-validation.md`, `#if !COMPILER_UDONSHARP && UNITY_EDITOR` in `conduit-editors.md`, and 5 additional ClientSim divergences in `conduit-testing.md`) while keeping all 34 skills Grade A (`34/34` Tier 1 PASS, `7/7` harnesses loading).

## 1.0.27 - 2026-12-29

### Added

- Added non-blocking in-Unity update notifications (`Editor/ConduitUpdateChecker.cs` and `Editor/ConduitUpdateWindow.cs`): polls the ItsRenji VPM index every 30 minutes via async `UnityWebRequest` with `If-None-Match` / `ETag` `304` caching so long-running Unity sessions catch new releases without restarting.
- Added Windows registry detection (`vcc://` URI handler + Uninstall hives) for installed ALCOM and VRChat Creator Companion executables at any custom install path, surfacing direct launcher buttons only for the VPM app(s) installed on the user's machine alongside Release notes, Remind me later, and Skip version controls.
- Added `ItsRenji/Check for Conduit Updates` menu item for on-demand update checks.

## 1.0.26 - 2026-12-29

### Added

- Added reproducible NVIDIA SkillEvaluator Tier 3 evaluation datasets (`.github/evals/conduit-udonsharp/evals.json` and `.github/evals/conduit-networking/evals.json`, 12 cases each, `dataset-sufficiency-v1: sufficient`) and documented verified Tier 3 Skill Lift results in `README.md` (`conduit-udonsharp`: `12/12`, `100%` vs `41.7%` baseline, `+58.3 pp`, `1.00` quality; `conduit-networking`: `12/12`, `100%` vs `33.3%` baseline, `+66.7 pp`, `0.99` quality).
- Added the mixed `UdonBehaviourSyncMode` same-GameObject budget-collapse rule and the `[NetworkCallable]` 8-parameter ceiling directly to `Docs/conduit-networking.md`.
- Added a concise empirical field-manual note to `Docs/conduit-instructions.md` summarizing the verified Tier 3 lift so agents consult the skills before writing UdonSharp or networking code.

## 1.0.25 - 2026-12-29

### Added

- Added a `## Shipped UdonSharp examples (Samples~/Examples)` index + minimal UdonSharp behaviour skeleton to `Docs/conduit-udonsharp.md` and a `Samples~/Examples` Sync/Security pointer to `Docs/conduit-networking.md`.
- Expanded `Docs/conduit-guide.md` with plain-English AI client / harness terminology, a 6-step end-to-end setup workflow with MCP config example, 5 example user scenarios, and a dedicated Troubleshooting section.
- Documented NVIDIA SkillEvaluator Tier 1/2 verification, Harness Check compatibility (`7/7`), and live CI badges in `README.md`.

### Fixed

- Reworded `VRC.Economy API,` to `VRC.Economy members,` in `conduit-creator-economy`'s skill description to eliminate a `gitleaks` `generic-api-key` false positive in GitHub Actions Tier 1 CI (`34/34` passing with `gitleaks` enabled).

## 1.0.24 - 2026-12-29

### Added

- Added `Docs/conduit-guide.md` (`conduit-guide` skill) covering how to open `ItsRenji/Conduit`, connect all supported AI clients, use client card actions and status chips, understand automatic skill/hook syncing, and configure the File History budget.
- Added lossless `ReferenceSplit` heading-slicer in `Editor/ConduitSkills.cs` splitting the 6 largest skills (`conduit-udonsharp`, `conduit-networking`, `conduit-vrctween`, `conduit-vrchat-ui`, `conduit-bridge-authoring`, `conduit-compile-console`) verbatim into `references/*.md` on `##` / `###` boundaries (zero content loss, every `SKILL.md` under 5,000 tokens and every reference file under 20 KB).
- Added keyless GitHub Actions Tier 1 verification workflow (`.github/workflows/skill-evaluator.yml` + `.github/scripts/verify_skills.py`) running lossless parity checks, `conduit-antigravity-gate.mjs` enforcement tests, `gitleaks`, and NVIDIA SkillEvaluator Tier 1 + Harness Check (`34/34` Grade A, `7/7` harnesses loading).

### Changed

- Split `Subject` descriptions in `Editor/ConduitSkills.cs` into compact trigger-first `Description` (~135-161 chars for `SKILL.md` frontmatter, cutting Conduit's 34-skill catalog footprint from 17,418 to 5,034 chars so harnesses stop evicting or truncating skills) and full `IndexDescription` (preserved verbatim in `Docs/conduit-instructions.md`), removed the duplicated ~13 KB sibling table from generated `SKILL.md` bodies, and emitted standard `metadata.author` / `metadata.tags` frontmatter.
- Updated `Harness/conduit-antigravity-gate.mjs` to track `skills/conduit-*/references/*.md` reads as first-class doc IDs, hard-require both `conduit-udonsharp/references/language-limits-core` and `language-limits-events-compiler` on runtime `.cs` writes, enforce payload-triggered contextual references across `udon-batch-edit`, `create-usharp`, `create-usharp-batch`, and `script-update-or-create`, and auto-satisfy split references when monolithic workspace `Docs/` files are read in full.
- Updated `Editor/ConduitSkillsAutoSync.cs`, `Editor/ConduitSkills.cs`, and `Editor/ConduitAntigravityGate.cs` so auto-sync watches `Harness/` alongside `Docs/` and `Skills/`, and staleness checks cover split `references/*.md` files plus the installed Antigravity gate script and global index copy.
- Cleared all SkillEvaluator Tier 1 findings across `Docs/conduit-*.md` (genericized the Windows user path in `conduit-todo.md`, replaced the relative cross-doc link in `conduit-lighting.md`, and rephrased SkillSpector AR2/RA1 regex triggers without altering any technical meaning).

## 1.0.23 - 2026-12-28

### Added

- Documented the Manual-sync timestamped snapshot ring-buffer + playback-delay interpolation pattern for networked NPCs and movers in `Docs/conduit-networking.md`.

## 1.0.22 - 2026-12-26

### Fixed

- Marshalled all VRChat SDK upload event handlers (`VrcUploadStarted`, `VrcUploadProgressed`, `VrcUploadSucceeded`, `VrcUploadFailed`) and async continuations onto Unity's main thread via a `ConcurrentQueue<Action>` drained on `EditorApplication.update` (never `EditorApplication.delayCall`, which stalls while Unity is unfocused in the background), preventing off-thread `SessionState` exceptions in `VRCApi.UploadFile` and ensuring upload notices arrive immediately without manually focusing Unity; suppressed noisy per-chunk `(NN%)` progress notices.
- `TrySelectAvatarOnBuilder` now skips re-selecting an already-selected avatar so `HandleAvatarSwitch` does not wipe the panel's loaded `_avatarData` right before `vrc-build-publish`.
- `vrc-build-publish` now validates non-empty avatar name and required local `thumbnailPath` upfront for new, pending (`PendingUpload`), and thumbnail-less records before starting a build, wires the SDK panel's native `SubscribePanelToBuildCallbacks` / `UnsubscribePanelFromBuildCallbacks` when mounted, and automatically submits the SDK copyright modal for brand-new avatars when `copyrightAgreed: true` is passed.
- `vrc-build-cancel` now clears any stale Conduit in-flight build marker when the builder is idle.
- `editor-window-controls` and `editor-window-click` now walk `VisualElement.hierarchy` (shadow DOM) instead of `Children()`, making controls inside `contentContainer`-overriding elements such as VRChat SDK `Modal` action buttons discoverable and clickable.

## 1.0.21 - 2026-12-26

### Added

- Full VRChat Avatars SDK Control Panel support via reflection (no hard SDK dependency, compiles cleanly in plain Unity, Worlds, and Avatars projects):
  - `vrc-account-info` and `vrc-build-cancel` shared across Worlds and Avatars projects.
  - `vrc-avatars`, `vrc-avatar-select`, `vrc-avatar-info`, `vrc-avatar-set`, and `vrc-avatar-overrides` for listing/selecting scene avatars, editing `AvatarBuilderSessionState` and `PipelineManager.blueprintId`, and managing `PerPlatformOverrides`.
  - `vrc-build-publish` driving `IVRCSdkAvatarBuilderApi.BuildAndUpload` and `BuildAndUploadMultiPlatform`, with upfront login/`canPublishAvatars` checks, an explicit `copyrightAgreed` safety gate that surfaces VRChat's exact copyright ownership agreement text before uploading, upload progress/completion reporting, async `Task` fault observation, and post-reload event re-subscription for multi-platform target switches.
  - `isAvatarsProject` in `project-info` and split `WorldsOnlyVerbs` / `VrchatSharedVerbs` / `AvatarsOnlyVerbs` gating in the MCP catalogue and `ConduitMcpCatalogGate`.

### Changed

- `vrc-validate`, `vrc-build`, `vrc-build-test`, and `vrc-build-state` now work on both VRChat Worlds and VRChat Avatars projects (accepting an optional target avatar on Avatars).

## 1.0.20 - 2026-12-23

### Added

- Antigravity Connect and skill updates now install a global `PreToolUse` / `PostToolUse` doc-gate hook (`~/.gemini/config/hooks/conduit-gate.mjs`, registered under `"conduit-doc-gate"` in `~/.gemini/config/hooks.json`, alongside a global `~/.gemini/config/hooks/conduit-instructions.md` copy) that mechanically blocks Conduit code, shader, prefab, animator, build, input, and ProBuilder writes until the required Conduit docs have been read in full in the current context window, blocks native `edit_file` / `write_file` writes on Conduit-managed Unity `Assets/` source files, triggers a one-time `force_ask` checkpoint per compaction window listing every Conduit doc read so far, and automatically invalidates cached reads after every `CHECKPOINT` compaction step in `transcript.jsonl` or when a doc is updated on disk.

### Changed

- Antigravity skills now install globally into `~/.gemini/config/skills/` instead of project-local `.agents/skills/`, matching Antigravity's global MCP server scope so Conduit's skills remain discoverable from any workspace. Both the global skills and the doc-gate hook are reference-counted against remaining Conduit entries in `~/.gemini/config/mcp_config.json` on Remove, mirroring the Antigravity delivery sidecar.

## 1.0.19 - 2026-12-23

### Changed

- Tightened the no-silent-error-suppression rules in `Docs/conduit-code-style.md` into a dedicated subsection covering inverted positive-branch skips (`if (x != null) { ... }`), silent clamping/truncation (`Mathf.Clamp`, `Mathf.Min`), hot-path one-shot latching instead of dropping logs, the only two legal silent exits (documented optional features and expected lifecycle/state gates), and surfacing pre-existing silent guards when encountered.

## 1.0.18 - 2026-12-23

### Changed

- Added the no-silent-error-suppression rule to `Docs/conduit-code-style.md`: required references, sync targets, and array indices must not use unconditional silent `if (x == null) return;` or silent out-of-bounds guards, and must emit an explicit `Debug.LogError($"[{name}/{nameof(ScriptName)}] ...")` naming the field, index, or state before returning.

## 1.0.17 - 2026-12-22

### Added

- Connecting Antigravity in the Conduit window now installs, updates, and removes Conduit's project skills under `<project>/.agents/skills/` (the workspace skills folder discovered across Antigravity App, CLI, and IDE), enables the **Open skills** button and skills-staleness status on the Antigravity card, and registers Antigravity with `ConduitSkillsAutoSync` so installed skills stay in sync automatically after document edits and domain reloads.

### Changed

- Relicensed Conduit from PolyForm Shield 1.0.0 to the GNU General Public License v3.0 (`GPL-3.0-only`) across `LICENSE.md`, `package.json`, `README.md`, and source headers under `Editor/` and `Harness/`. Files under `Samples~/Examples/` retain their own per-file reuse licences.

## 1.0.16 - 2026-12-21

### Changed

- Expanded shipped Conduit convention skills across `conduit-code-style.md`, `conduit-audio.md`, and `conduit-vrchat-ui.md`:
  - Added state-machine edge guidance forbidding per-frame engine property polling (`AudioSource.isPlaying`, `Behaviour.enabled`, `GameObject.activeSelf`), and documented the `AudioSource.PlayOneShot` / `Stop()` `isPlaying` feedback-loop trap.
  - Added world-space UI rules for recessing handheld `VRCPickup` bezel colliders behind recessed `VRCUiShape` canvases and disabling `m_CullTransparentMesh` (`0`) on low-alpha (`0.015`) `ScrollRect` / `RectMask2D` raycast catchers.
  - Documented VRChat's ~10 cm real-world `ScrollRect` pointer drag dead-zone (`GraphicRaycaster.eventCamera == null`, unaffected by 4x canvas pixel scaling or scene `EventSystem.pixelDragThreshold`), zero-deadzone VR pointer scrolling via `EventTrigger` `InitializePotentialDrag` paired with `InputUse` and `GetTrackingData` hand-ray plane tracking, and `OnDisable` fingertip release plus post-`OnEnable` poke grace windows on toggled canvas pages.

## 1.0.15 - 2026-12-17

### Added

- `[Table]` in the sample `ItsRenjiInspector` framework now supports collapsible row cards (`RowCards = true`, `TitleColumn`, `ColourColumn`) with `Expand all` / `Collapse all` controls for wide parallel-array tables, plus `SpineHeading` and `[HideLabel]` caption suppression.

### Fixed

- Fixed grey hover flashes in `ItsRenjiInspector.uss` caused by `background-color` transitions interpolating through transparent black (`rgba(0, 0, 0, 0)`) on `.ir-tab` and `.ir-table__row`, and added explicit light-panel `:hover` / `:focus` / `:active` background overrides on `.ir-tab`, `.ir-tab--active`, `.ir-button`, `.ir-table__remove`, inputs, and checkboxes so Unity's dark-skin hover grey never bleeds through.
- `[Table]` columns now size by element type (giving `ObjectReference` and `string` columns flexible width instead of clipping at 68px) and route `Color` cells through the framework's native `BuildSwatch` control instead of falling back to an IMGUI `ColorField`.

## 1.0.14 - 2026-12-03

### Fixed

- Connecting OpenCode in the Conduit window no longer fails with `Can not convert Array to String` when `mcp.servers` already contains local OpenCode MCP servers whose `command` field is a JSON array.

## 1.0.13 - 2026-12-03

### Changed

- OpenCode connections now emit the native OpenCode 2 `mcp.servers.<project>` shape with `"oauth": false`, `"pool": true`, and split `"timeout": { "startup", "catalog", "execution" }` limits, dropping the deprecated V1 `"enabled": true` field. Connecting migrates and removes any legacy top-level `mcp.<project>` entry automatically, and the OpenCode card in the Conduit window now states the minimum OpenCode 2.4.4 requirement in all thirteen languages.

### Fixed

- Reference counting for the shared OpenCode plugin (`ConduitOpenCodePlugin`) now counts Conduit entries under both `mcp.servers` and legacy top-level `mcp`, preventing removal of one project from deleting the shared plugin while other projects remain connected under V2 `mcp.servers`.
- The OpenCode V2 plugin now respects V2 `"disabled": true` alongside V1 `"enabled": false`, inspects live OpenCode MCP server status through `ctx.mcp.list()`, attempts targeted recovery when a reachable Unity bridge is latched `failed` in OpenCode, and reports real per-bridge `mcpStatus` in `conduit_session` instead of masking a dead MCP client.
- `ConduitMcpEndpoint` now records `bearerClient` on stateless `2026-07-28` client profiles so `/health` stream details match modern clients such as OpenCode 2.4.4.
- `ConduitHttpTransport` now preserves `AgentSession` when handing held streams across a Unity domain reload, keeping restored `/agent-stream` sockets registered as agent delivery streams and excluded from MCP protocol broadcasts.

## 1.0.12 - 2026-12-01

### Fixed

- The OpenCode plugin no longer injects a synthetic session-id message into every OpenCode conversation on its first prompt. Unrelated sessions (and sessions opened while Unity is closed) now receive zero injected messages and open zero connections to Unity.
- The OpenCode plugin now registers an on-demand `conduit_session` tool that returns the calling session's exact id and opens return streams to running Conduit bridges only when an agent asks for it; subsequent prompts silently re-attach dropped streams for opted-in sessions only.
- Fixed OpenCode 2 `session.deleted` cleanup to read `event.data.sessionID` instead of the removed V1 `event.properties.info.id` field, and scanned nested `mcp.servers` entries alongside top-level `mcp` entries.
- Updated `agent-session-list` and refusal guidance for OpenCode to point callers at `conduit_session`.

## 1.0.11 - 2026-12-01

### Added

- Connecting Cursor / Grok Build in the Conduit window now checks whether Desktop Bridge is already live or configured and enables it directly in Cursor's SQLite state database (`state.vscdb`) through the operating system's native SQLite library (`winsqlite3.dll` on Windows, `libsqlite3` on macOS and Linux), so Conduit-only users receive build, upload, and bake notices without needing another bridge manager.
- First-time Cursor setup (when Desktop Bridge is not already active) shows a prominent dialog warning in all thirteen shipped languages that Cursor must be restarted twice so the setting latches and Desktop Bridge starts.
- Removing a project restores Cursor's previous Desktop Bridge settings only when Conduit was the tool that changed them and no other Unity project remains connected in `~/.cursor/mcp.json`.

### Fixed

- Cursor reachability diagnostics now tell callers whether Desktop Bridge is not enabled in Cursor's state yet or is enabled but waiting for a restart, instead of reporting a generic missing-instance error.

## 1.0.10 - 2026-12-01

### Fixed

- Antigravity reachability now verifies that Antigravity actually owns the named cascade id through `agentapi get-conversation-metadata` before claiming it. Previously, any running Antigravity sidecar matched every session id, which marked unregistered Claude Code sessions as reportable and caused Cursor and Codex notices to be refused as ambiguous.
- Antigravity notice delivery confirms the cascade exists before calling `agentapi send-message`, preventing nonexistent cascade ids from returning a false acceptance, and uses a single pipe exchange per send.
- Removing a project in the Conduit window now reference-counts Antigravity's shared delivery sidecar against remaining Conduit entries in `mcp_config.json`, keeping the sidecar intact while other projects remain connected.
- The Antigravity sidecar resolves its own directory with `fileURLToPath`, fixing secret lookup when the user profile path contains spaces.

## 1.0.9 - 2026-12-01

### Fixed

- The Antigravity delivery sidecar starts. Its descriptor launched a file name the installer never writes, so the bridge exited immediately and Antigravity restarted it; it now launches the installed bridge.
- The bridge passes the arguments each `agentapi` binary expects. A standalone executable on PATH takes the subcommand directly, while the language-server binary needs `agentapi` first, and the resolved binary now decides.
- `agent-session-list` describes the sidecar route for Antigravity, and no longer claims OpenCode sets `CONDUIT_SESSION_ID`, which its V2 plugin cannot.

## 1.0.8 - 2026-12-01

### Fixed

- The two Antigravity sidecar failure messages ship in all thirteen languages the window speaks, like every other string, instead of English only.

## 1.0.7 - 2026-12-01

### Fixed

- Antigravity notices reach the conversation again. Antigravity 2.35 keeps its language-server token out of reach, so the Connect call Conduit used answers 401; Conduit now installs a delivery sidecar that Antigravity launches itself and turns each notice into `agentapi send-message`. No token is read from another process, and nothing polls.
- Removing a project removes Conduit's own sidecar entry and files, and leaves every other tool's sidecar alone.

## 1.0.6 - 2026-12-01

### Fixed

- The OpenCode plugin loads again on OpenCode 2. Its config entry now points at a plugin directory, which is the shape OpenCode 2 accepts; the previous file entry was skipped on every load with "configured plugin path must be a directory", so build, upload and bake notices reached no session at all.
- The plugin is written against the OpenCode 2 plugin API. Prompts arrive through the session prompt hook, notices are injected as synthetic messages, and events come from the session event stream. The conversation is told its own Conduit session id once, because the API no longer carries a shell environment hook to pass it through.
- An existing install is migrated on connect: the old file entry is removed from the client's plugin list and replaced with the directory entry, so no stale entry is left warning on every load.

## 1.0.5 - 2026-11-09

### Changed

- The note shown after connecting Claude, and the README, now say that a Claude session loads only the Conduit server registered for its own folder, so the session must run in the Unity project's folder to reach that editor. The other clients load every project's server in every session.

## 1.0.4 - 2026-11-09

### Changed

- The UdonSharp skill now says why behaviours with different sync modes must not share a GameObject: the GameObject carries one sync method, so a `Manual` behaviour beside a `NoVariableSync` or `Continuous` one is sent under Continuous rules and loses most of its sync budget.

## 1.0.3 - 2026-11-07

### Added

- The Conduit window is available in 13 languages: English, Japanese, Korean, Simplified and Traditional Chinese, French, German, Spanish, Italian, Brazilian Portuguese, Polish, Russian and toki pona. Pick one from the Language card at the top of the window. The choice is saved per user, survives a restart and applies in every project, and any string without a translation falls back to English.

## 1.0.2 - 2026-11-07

### Fixed

- `gameobject-component-get` no longer fails on a component with a combined flags enum, such as a Canvas. An enum is read as its index, its raw value and its name, and the value is what a write takes back.
- `object-get-data` given a component's instance id reads that component, not its GameObject.
- `assets-importer-modify` sets a texture's type through Unity's importer, so switching a non-power-of-two image to Sprite now makes a Sprite. The settings the type brings are listed in the reply.
- The ProBuilder face material, smoothing, vertex colour, vertex position and authored size writes report what each value was, read the result back after the rebuild, and say when nothing changed.
- A command that throws reports the exception type and the Conduit frames it passed through, not just its message.

## 1.0.1 - 2026-11-07

### Added

- `shader-batch-edit` and `shader-update-or-create` edit and write `.shader`, `.hlsl`, `.cginc` and `.compute` sources with the same versioned, all-or-nothing rules as the C# verbs, and work in Play Mode.
- Every shader verb returns a compiled verdict. Each shader and compute shader the change reaches, including every user of an edited include, is compiled for the editor's graphics API in every pass and stage or every kernel, with no keywords and with each keyword the changed files test. Errors and warnings come back by file, line and variant, and a ShaderLab parse error is reported as one.
- `file-restore` restores a shader source in Play Mode and returns the same verdict.
- `reimport` imports a folder placed on disk from outside the editor.

### Changed

- `udon-batch-edit` and `script-update-or-create` take C# only, and refuse a shader source with a pointer to the shader verbs.

### Fixed

- Writing into a folder that exists on disk but was not imported yet no longer creates a renamed sibling folder and fails.
- The catalogue check expects the right tool count in projects without the VRChat Worlds SDK.

## 1.0.0 - 2026-11-07

First public release.

- Ships as the `com.itsrenji.conduit` package, installable through the VRChat Creator Companion from the ItsRenjiLabs listing or by Git URL through the Unity Package Manager.
- Installing through VCC removes an older copy of Conduit under `Assets/ItsRenji/Conduit` automatically.
- 223 core bridge verbs and 74 ProBuilder verbs in a VRChat Worlds project. Avatar and plain Unity projects get the 200 core verbs that work there, with the Worlds-only verbs hidden from every discovery route.
- 33 project-aware engineering skills, installed by the Conduit window's Connect button.
- Examples ship as a Package Manager sample with their own reuse licence.
