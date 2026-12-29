# Using Conduit - Window, Clients, Skills, and Hooks

> Conduit conventions - subject file. Index: `conduit-instructions.md`.
> **Read this file when helping a user open Conduit, connect an AI client, find installed skills or hooks,
> or troubleshoot why a client is not seeing Conduit.**

`conduit-bridge-authoring.md` owns the rules for modifying Conduit's own C# code. `conduit-compile-console.md`
owns compiling and reading the Unity console through Conduit verbs. This file owns how a user operates
Conduit from Unity.

## Opening the Conduit window

- Open **ItsRenji > Conduit** from Unity's top menu bar (`[MenuItem("ItsRenji/Conduit")]`).
- The header includes a language picker and the **Status** card showing the live local HTTP MCP endpoint
  plus a **Refresh tools** button. Press **Refresh tools** if a connected client's tool list looks out of
  date after upgrading Conduit or adding editor assemblies.

## Connecting supported AI clients

The window renders one card per supported client (in display order):

1. **Claude Desktop** (also used by Claude Code for project-local settings)
2. **Cursor**
3. **Antigravity**
4. **Codex**
5. **OpenCode**

Each client registers THIS Unity project under a sanitised project-name server key, so multiple open Unity
projects appear side by side in the same AI client without overwriting each other.

### Buttons on each client card

- **Connect** - Writes/updates the client's MCP server entry with this project's bearer token, installs
  Conduit's generated agent skills (and any client-specific hook/plugin), and refreshes `conduit-instructions.md`.
  When a client is already connected and ONLY the convention docs are stale, this button temporarily switches
  to a skill-refresh label; otherwise it simply reads **Connect** (there is no separate standalone skill-sync
  button).
- **Remove** - Removes this project's MCP server entry and cleans up Conduit-owned skills/hooks (for shared
  global installs like Antigravity, shared skills and the doc-gate hook stay in place while any other Conduit
  project remains connected).
- **Copy** - Copies the client's ready-to-paste MCP config snippet (including its bearer token) to the
  clipboard.
- **Open MCP** - Reveals the client's MCP config file on disk.
- **Open skills** - Reveals the folder where Conduit installed agent skills for that client.
- **Download** - Opens the client's official download page.

### Status chips

- **Connected** - The client currently holds an active live stream to this Unity editor.
- **Not connected / Offline / Restart / Out of date** - Distinguishes between no config entry, a valid
  config whose client has not restarted yet to pick up new credentials, or a client not currently attached.
- **Skills out of date** - At least one generated `SKILL.md`, split `references/*.md`, or hook file is older
  than the package source.

## Where skills and hooks are installed

- **Project-scoped clients** install skills inside the Unity project root so projects stay isolated (click
  **Open skills** or **Open MCP** on any client card to reveal the exact folder or config file):
  - Claude Desktop / Claude Code: project-local `.claude/skills/` (+ SessionStart inbox hook in the project's
    local Claude settings JSON)
  - Cursor: project-local `.cursor/skills/`
  - Codex: project-local `.codex/skills/`
  - OpenCode: project-local `.opencode/skills/` (+ global OpenCode V2 plugin)
- **Antigravity** loads global MCP servers across every workspace, so Conduit installs shared skills and the
  mechanical doc-gate hook in Antigravity's global user config directory (reveal via **Open skills**):
  - Skills: global `skills/conduit-*/SKILL.md` (with lossless `references/*.md` splits for large subjects)
  - Doc-gate hook: global `hooks/conduit-gate.mjs` + `hooks/conduit-instructions.md`, registered under
    `conduit-doc-gate` in Antigravity's global `hooks.json`

## Automatic skill and hook syncing

- Once a client has been connected via **Connect**, `ConduitSkillsAutoSync` keeps its skills and hooks in
  sync automatically - no manual re-click is needed after editing docs or upgrading Conduit via VCC/ALCOM.
- Syncing runs on a 2-second debounce triggered by:
  1. Every Unity domain reload,
  2. Unity asset imports touching Conduit's `Docs/`, `Skills/`, or `Harness/` folders, and
  3. A filesystem watcher monitoring `Docs/*.md`, `Skills/`, and `Harness/` for on-disk edits outside Unity.
- Only clients that already have Conduit skills installed are auto-synced; Conduit never creates skill folders
  for clients the user did not connect.

## File History card

- Located below the client cards, the **File History** card shows how much disk space Conduit's pruned
  backup store uses for versioned script/shader edits (`udon-batch-edit`, `shader-batch-edit`).
- Adjust the whole-MiB storage limit slider, press **Save** to apply, or **Check again** to re-measure disk
  usage.
