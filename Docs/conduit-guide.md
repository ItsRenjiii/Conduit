# Using Conduit - Window, Clients, Skills, and Hooks

> Conduit conventions - subject file. Index: `conduit-instructions.md`.
> **Read this file when helping a user open Conduit, connect an AI client / harness, find installed skills
> or hooks, manage File History, or troubleshoot why a client is not seeing Conduit.**

`conduit-bridge-authoring.md` owns the rules for modifying Conduit's own C# code. `conduit-compile-console.md`
owns compiling and reading the Unity console through Conduit verbs. This file owns how a user sets up,
operates, and troubleshoots Conduit from Unity.

*(Terminology: in this guide, **AI client / harness** simply means the AI app or CLI running your coding
agent — Claude Desktop/Code, Cursor, Antigravity, Codex, or OpenCode.)*

## Opening the Conduit window

- Open **ItsRenji > Conduit** from Unity's top menu bar (`[MenuItem("ItsRenji/Conduit")]`).
- The header includes a language picker and the **Status** card showing the live local HTTP MCP endpoint
  (for example `http://127.0.0.1:<port>/mcp`) plus a **Refresh tools** button.
- Press **Refresh tools** whenever a connected client's tool list looks out of date after upgrading Conduit
  or adding new editor assemblies.

## Supported AI clients (harnesses)

The window renders one card per supported client in display order:

1. **Claude Desktop** (also configures Claude Code's project-local settings)
2. **Cursor**
3. **Antigravity**
4. **Codex**
5. **OpenCode**

Each Unity project registers under its own sanitised project-name MCP server key, so multiple open Unity
projects appear side by side in the same AI client without overwriting each other.

### Buttons on each client card

- **Connect** - Writes/updates the client's MCP server entry with this project's bearer token, installs
  Conduit's generated agent skills (and any client-specific hook or plugin), and refreshes
  `conduit-instructions.md`. When a client is already connected and ONLY the convention docs are stale, this
  button temporarily switches to a skill-refresh label; otherwise it reads **Connect** (there is no separate
  standalone skill-sync button).
- **Remove** - Removes this project's MCP server entry and cleans up Conduit-owned skills/hooks. For shared
  global installs (Antigravity), shared skills and the doc-gate hook stay in place while any other Conduit
  project remains connected, and are removed only when the last Conduit project disconnects.
- **Copy** - Copies the client's ready-to-paste MCP JSON snippet (with this project's live endpoint and
  bearer token) to the clipboard.
- **Open MCP** - Reveals the client's MCP config file on disk.
- **Open skills** - Reveals the folder where Conduit installed agent skills for that client.
- **Download** - Opens the client's official download page.

### Status chips

- **Connected** - The client currently holds an active live stream to this Unity editor.
- **Restart** - **Connect** wrote fresh credentials that the client has not loaded yet; restart the client
  or reload its MCP servers.
- **Out of date** - An existing server entry in the client's config does not match this editor's current
  endpoint or bearer token; click **Connect** to refresh it.
- **Offline / Not connected** - Either no server entry exists yet, or the config is valid and the client is
  simply not attached right now.
- **Skills out of date** - At least one generated `SKILL.md`, split `references/*.md`, or hook file is older
  than the package source.

## End-to-end setup workflow

1. Install Conduit via VCC / ALCOM and open the Unity project.
2. Open **ItsRenji > Conduit** and confirm the **Status** card shows a live local HTTP endpoint.
3. On your AI client card, click **Connect** (or click **Copy** to paste the JSON snippet manually into your
   client's MCP config — **Open MCP** reveals that file):
   ```json
   {
     "mcpServers": {
       "<project-name>": {
         "url": "http://127.0.0.1:<port>/mcp",
         "headers": {
           "Authorization": "Bearer <generated-token>",
           "x-conduit-project": "<project-name>"
         }
       }
     }
   }
   ```
4. If the card shows the **Restart** chip, fully restart your AI client / harness (Claude Desktop/Code,
   Cursor, Antigravity, Codex, or OpenCode) or reload its MCP servers so it picks up the new server entry
   and bearer token.
5. Verify the connection from the AI client: confirm `<project-name>` appears in its MCP server list and
   call `ping` (expected response: `pong`).
6. Confirm skills landed by clicking **Open skills** on the client card (you should see `conduit-*/SKILL.md`,
   plus `references/*.md` inside the 6 largest subjects).

## Where skills and hooks are installed

- **Project-scoped clients** install skills inside the Unity project root so projects stay isolated (click
  **Open skills** or **Open MCP** on any card to reveal the exact location):
  - Claude Desktop / Claude Code: project-local `.claude/skills/` (+ SessionStart inbox hook in the project's
    local Claude settings JSON)
  - Cursor: project-local `.cursor/skills/`
  - Codex: project-local `.codex/skills/`
  - OpenCode: project-local `.opencode/skills/` (+ global OpenCode V2 plugin; opt in per session with the
    `conduit_session` tool when running async builds)
- **Antigravity** loads global MCP servers across every workspace, so Conduit installs shared skills and the
  mechanical doc-gate hook in Antigravity's global user config directory (reveal via **Open skills**):
  - Skills: global `skills/conduit-*/SKILL.md` (with lossless `references/*.md` splits for large subjects)
  - Doc-gate hook: global `hooks/conduit-gate.mjs` + `hooks/conduit-instructions.md`, registered under
    `conduit-doc-gate` in Antigravity's global `hooks.json`

## Automatic skill and hook syncing

- Once a client has been connected via **Connect**, `ConduitSkillsAutoSync` keeps its skills, split
  `references/*.md` files, and hooks in sync automatically - no manual re-click is needed after editing docs
  or upgrading Conduit via VCC/ALCOM.
- Syncing runs on a 2-second debounce triggered by:
  1. Every Unity domain reload,
  2. Unity asset imports touching Conduit's `Docs/`, `Skills/`, or `Harness/` folders, and
  3. A filesystem watcher monitoring `Docs/*.md`, `Skills/`, and `Harness/` for on-disk edits outside Unity.
- Only clients that already have Conduit skills installed are auto-synced; Conduit never creates skill folders
  for clients the user did not connect.

## File History card

- Located below the client cards, the **File History** card shows how much disk space Conduit's pruned
  backup store uses for versioned script/shader edits (`udon-batch-edit`, `shader-batch-edit`).
- Drag or type into the whole-MiB storage limit slider, press **Save** to apply and prune older snapshots,
  or press **Check again** to re-measure disk usage.

## Example user requests

```text
User: "How do I connect Cursor to this Unity project?"
-> Open ItsRenji > Conduit -> Cursor card -> Connect -> restart Cursor if the Restart chip is lit -> verify `ping` returns `pong`.

User: "Where did Conduit install Antigravity's skills and doc-gate hook?"
-> Open ItsRenji > Conduit -> Antigravity card -> click Open skills (skills live under skills/conduit-*/SKILL.md; the doc-gate hook lives beside them under hooks/conduit-gate.mjs).

User: "I clicked Connect in Unity, why does my AI client still not see the Conduit tools?"
-> Check the client card chip: if Restart is lit, fully restart your AI client / harness (or reload MCP servers). If Out of date is lit, click Connect again. Then verify with `ping`.

User: "How do I disconnect one Unity project without breaking my other connected projects?"
-> Open ItsRenji > Conduit in that project -> click Remove on the client card. Only that project's MCP key is removed; shared Antigravity skills/hooks stay intact while other Conduit projects remain connected.

User: "Conduit's edit backups are using too much disk space — how do I cap them?"
-> Scroll to the File History card at the bottom of ItsRenji > Conduit -> lower the MiB limit slider -> click Save -> click Check again to confirm the new footprint.
```

## Troubleshooting

- **Client shows `Not connected` or `Restart` after clicking Connect:** Fully restart your AI client /
  harness (the AI app or CLI running your agent) or reload its MCP servers so it loads the newly written
  bearer token. Click **Open MCP** on the client card to verify the project entry is present in the config.
- **Client shows `Out of date`:** The bridge port or bearer token changed since the last setup. Click
  **Connect** on the client card, then restart/reload the client if **Restart** lights up.
- **Tool list looks out of date after upgrading Conduit or adding editor assemblies:** Click **Refresh tools**
  in the **Status** card at the top of the Conduit window, then reload tools in your AI client.
- **Skills or hooks show `Skills out of date`:** Focus Unity (or trigger an asset refresh) so
  `ConduitSkillsAutoSync` runs its 2-second debounced sync on domain reload, or click **Connect** on the
  client card as a manual fallback.
- **Bridge temporarily unreachable during script edits:** Unity pauses the HTTP bridge briefly while
  compiling or reloading assemblies. Wait for Unity to finish compiling (the **Status** card returns to its
  live endpoint) and retry `ping`.
- **OpenCode not receiving async build notices:** Call the `conduit_session` tool once in that OpenCode
  session to opt in and attach `/agent-stream` (OpenCode sessions are strictly opt-in so non-Unity chats stay
  untouched).
