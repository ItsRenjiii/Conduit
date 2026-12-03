/*
SPDX-License-Identifier: LicenseRef-PolyForm-Shield-1.0.0
Copyright (c) 2026 ItsRenji. All rights reserved.

Licensed under the PolyForm Shield License 1.0.0. See LICENSE.md in the Conduit package, or
https://polyformproject.org/licenses/shield/1.0.0
*/

import fs from "node:fs";
import os from "node:os";
import path from "node:path";

// Conduit's in-harness half for OpenCode, written against OpenCode V2's plugin API.
//
// V2 plugins default-export `{ id, setup }`, where `ctx` is both the plugin API and the authenticated
// client. Tools are registered with `ctx.tool.transform`, prompts arrive through
// `ctx.session.hook("prompt", ...)`, session events through an abortable `ctx.event.subscribe` stream,
// and out-of-band build notices are injected with `ctx.session.synthetic`. V2 also refuses a configured
// plugin path that is a file, so this module is the implementation behind `index.js` in a plugin
// directory.
//
// It exists because a Unity world build outlives the call that started it. The editor answers a verb
// that finishes inside the client's own time limit on the call itself; a build, an upload or a bake
// does not, and by the time it finishes the call has already returned. This side holds a stream so the
// result has somewhere to go, and injects ONLY those editor notices as synthetic messages when they
// arrive.
//
// Attachment is strictly opt-in through the `conduit_session` tool. OpenCode loads this plugin globally
// for every workspace, including conversations that have nothing to do with Unity or run while Unity is
// closed. Injecting synthetic notices on prompt would hijack unrelated conversations; exposing a tool
// lets an agent ask for its exact `context.sessionID` and open its return stream only when it is about
// to call a Conduit verb that reports back. Once a session has opted in, the prompt hook silently
// re-attaches dropped streams (for example after a Unity restart) without injecting anything into chat.
//
// The connection runs outward, from here to the editor, which is what makes this harness work at all.
// The editor cannot discover an address for an OpenCode session, so the side that is already inside the
// harness connects to the side that can be found.
//
// Nothing here polls. The stream is held open and the editor writes when it has something; a closed
// socket is itself the disconnect notice, and an opted-in session's next prompt attaches it again.

const PLUGIN_ID = "conduit.opencode";

// The header every Conduit bridge requires, and the marker that tells a Conduit entry apart from any
// other remote MCP server in the same config. Matched case-insensitively because the config is written
// by hand as often as by the editor.
const IDENTITY_HEADER = "x-conduit-project";

const CONNECT_TIMEOUT_MS = 4000;
const EVENT_RETRY_MIN_MS = 500;
const EVENT_RETRY_MAX_MS = 30000;

/**
 * Conduit's OpenCode plugin, in the shape V2 loads: the default export of the plugin directory's server
 * part, with `setup` called once per plugin load.
 */
export default {
  id: PLUGIN_ID,

  /**
   * Registers the on-demand `conduit_session` tool and keeps return streams alive for sessions that
   * have opted into Conduit reporting.
   *
   * @param {object} ctx Plugin context, which is also OpenCode's authenticated client.
   * @returns {Promise<() => void>} Cleanup run when OpenCode unloads the plugin.
   */
  async setup(ctx) {
    const link = createLink(ctx);

    await ctx.tool.transform((editor) => {
      editor.add(conduitSessionTool(link));
    });

    // Silently re-attach streams for sessions that have ALREADY opted in via `conduit_session`, so a
    // Unity restart or domain reload does not leave a returning session unattached. Sessions that never
    // called `conduit_session` return immediately with zero network traffic and zero chat injection.
    await ctx.session.hook("prompt", async (event) => {
      if (typeof event?.sessionID !== "string" || event.sessionID.length === 0) return;
      if (!link.isOptedIn(event.sessionID)) return;
      await link.ensureAttached(event.sessionID);
    });

    const controller = new AbortController();
    void link.pumpEvents(controller.signal);

    return () => {
      controller.abort();
      link.close();
    };
  }
};

/**
 * Builds the `conduit_session` tool definition registered in OpenCode V2.
 *
 * Every V2 plugin tool receives `context.sessionID` directly from the host, so the agent gets its
 * exact session id and opens its return stream in one explicit call without injecting synthetic
 * messages into unrelated sessions.
 *
 * @param {object} link Per-plugin stream manager returned by `createLink`.
 * @returns {object} Tool definition accepted by `editor.add(...)`.
 */
function conduitSessionTool(link) {
  return {
    name: "conduit_session",
    description:
      "Attach this OpenCode session to running Conduit Unity bridges and return its exact Conduit "
      + "session id. Call this only when you need a session id for a Conduit Unity verb (such as "
      + "vrc-build, vrc-build-test, vrc-test-last, or agent-notify).",
    input: {
      type: "object",
      properties: {},
      required: [],
      additionalProperties: false,
    },
    async execute(_input, context) {
      const sessionId = context?.sessionID;
      if (typeof sessionId !== "string" || sessionId.length === 0) {
        throw new Error("OpenCode did not supply the calling session id");
      }

      const result = await link.attachSession(sessionId);
      return { content: JSON.stringify(result, null, 2) };
    },
  };
}

/**
 * Builds the per-plugin state: the bridges it reports to and the streams it holds.
 *
 * @param {object} ctx Plugin context supplied to `setup`.
 * @returns {object} Attach, event and cleanup entry points.
 */
function createLink(ctx) {
  // One entry per session that has been attached, mapping each bridge it is attached to onto the
  // cancellation for that bridge's stream. Keyed by session so several OpenCode sessions can each be
  // reported to independently, which is the whole point: a single registration per harness would answer
  // the wrong conversation the moment a second one opened.
  const sessions = new Map();

  // Attachments still connecting, keyed by session and bridge, so two calls back to back wait on the
  // one connect rather than opening two streams to the same bridge.
  const pending = new Map();

  // Sessions that explicitly called `conduit_session`. Only these sessions are silently re-attached on
  // subsequent prompts; every other OpenCode session is left completely untouched.
  const optedIn = new Set();

  // In-flight MCP reconnects keyed by bridge name so concurrent prompts do not stack duplicate connect calls.
  const reconnecting = new Map();

  let closed = false;

  /**
   * Resolves OpenCode's global config path on demand.
   *
   * @returns {string} Absolute path to `opencode.json`.
   */
  function configPath() {
    return path.join(os.homedir(), ".config", "opencode", "opencode.json");
  }

  /**
   * Extracts Conduit bridge entries from one MCP server map.
   *
   * @param {unknown} serverMap Candidate map of server name to config object.
   * @param {Set<string>} seen Bridge names already collected.
   * @param {Array<{name: string, url: string, headers: Record<string, string>}>} found Output list.
   */
  function collectBridges(serverMap, seen, found) {
    if (serverMap === null || typeof serverMap !== "object") return;

    for (const [name, entry] of Object.entries(serverMap)) {
      if (name === "servers" || name === "timeout") continue;
      if (seen.has(name)) continue;
      if (entry === null || typeof entry !== "object") continue;
      if (entry.disabled === true || entry.enabled === false) continue;
      if (typeof entry.url !== "string" || entry.url.length === 0) continue;

      const headers = entry.headers;
      if (headers === null || typeof headers !== "object") continue;

      // The identity header is what tells a Conduit entry apart from any other remote MCP server in the
      // same config; its value is the project, which is why several entries legitimately carry it.
      const carriesIdentity = Object.keys(headers)
        .some((key) => key.toLowerCase() === IDENTITY_HEADER);
      if (!carriesIdentity) continue;

      seen.add(name);
      found.push({ name, url: entry.url, headers });
    }
  }

  /**
   * Reads every Conduit bridge out of OpenCode's own global config.
   *
   * Native V2 `mcp.servers` entries are read before legacy top-level `mcp` entries so a migrated server
   * always wins if both shapes exist during an upgrade.
   *
   * @returns {Array<{name: string, url: string, headers: Record<string, string>}>} Bridges found.
   */
  function bridges() {
    let parsed;
    try { parsed = JSON.parse(fs.readFileSync(configPath(), "utf8")); }
    catch { return []; }

    const servers = parsed?.mcp;
    if (servers === null || typeof servers !== "object") return [];

    const seen = new Set();
    const found = [];
    if (servers.servers !== null && typeof servers.servers === "object") {
      collectBridges(servers.servers, seen, found);
    }
    collectBridges(servers, seen, found);

    return found;
  }

  /**
   * Reads the current location's MCP server statuses from OpenCode, returning an empty map when the
   * host does not expose `ctx.mcp.list` or the call fails.
   *
   * @returns {Promise<Map<string, {status: string, error?: string}>>} Map of server name to status.
   */
  async function readMcpStatuses() {
    const map = new Map();
    if (typeof ctx?.mcp?.list !== "function") return map;

    try {
      const response = await ctx.mcp.list();
      const entries = Array.isArray(response)
        ? response
        : Array.isArray(response?.data)
          ? response.data
          : [];

      for (const item of entries) {
        if (item === null || typeof item !== "object" || typeof item.name !== "string") continue;
        const raw = item.status;
        if (typeof raw === "string") {
          map.set(item.name, { status: raw });
        } else if (raw !== null && typeof raw === "object" && typeof raw.status === "string") {
          const summary = { status: raw.status };
          if (typeof raw.error === "string" && raw.error.length > 0) summary.error = raw.error;
          map.set(item.name, summary);
        }
      }
    } catch (error) {
      console.error(
        "[Conduit] could not read OpenCode MCP server status:",
        error instanceof Error ? error.message : String(error));
    }

    return map;
  }

  /**
   * Attempts to reconnect any Conduit bridge that is reachable over `/agent-stream` while OpenCode's
   * MCP client for this location is latched in `failed`.
   *
   * OpenCode stops retrying a remote MCP server after its initial connection window if Unity was closed
   * or reloading when this directory first opened. Once `/agent-stream` proves the editor is listening,
   * triggering a reconnect restores the MCP tool surface instead of masking a dead client.
   *
   * @param {string[]} attachedNames Conduit bridges currently reachable over `/agent-stream`.
   * @returns {Promise<{mcpStatus: Record<string, {status: string, error?: string}>, reconnected: string[]}>}
   *   Live MCP statuses for attached bridges and the names recovered during this pass.
   */
  async function recoverFailedMcp(attachedNames) {
    if (closed || attachedNames.length === 0) {
      return { mcpStatus: {}, reconnected: [] };
    }

    const before = await readMcpStatuses();
    const failed = attachedNames.filter((name) => before.get(name)?.status === "failed");

    if (failed.length > 0) {
      if (typeof ctx?.experimental?.mcp?.connect === "function") {
        await Promise.all(failed.map((name) => reconnectSingleMcp(name)));
      } else if (typeof ctx?.mcp?.reload === "function") {
        try {
          await ctx.mcp.reload();
        } catch (error) {
          console.error(
            "[Conduit] could not reload OpenCode MCP servers after detecting a failed Conduit bridge:",
            error instanceof Error ? error.message : String(error));
        }
      }
    }

    const after = failed.length > 0 ? await readMcpStatuses() : before;
    const mcpStatus = {};
    const reconnected = [];

    for (const name of attachedNames) {
      const current = after.get(name);
      if (current !== undefined) {
        mcpStatus[name] = current;
      }
      if (before.get(name)?.status === "failed" && current?.status === "connected") {
        reconnected.push(name);
      }
    }

    return { mcpStatus, reconnected };
  }

  /**
   * Deduplicates targeted MCP reconnect calls for one server name.
   *
   * @param {string} name MCP server name to reconnect.
   * @returns {Promise<void>} Resolves once the reconnect attempt finishes.
   */
  async function reconnectSingleMcp(name) {
    const inFlight = reconnecting.get(name);
    if (inFlight !== undefined) {
      await inFlight;
      return;
    }

    const attempt = (async () => {
      try {
        await ctx.experimental.mcp.connect({ server: name });
      } catch (error) {
        console.error(
          `[Conduit] could not reconnect failed MCP server ${name}:`,
          error instanceof Error ? error.message : String(error));
      } finally {
        reconnecting.delete(name);
      }
    })();

    reconnecting.set(name, attempt);
    await attempt;
  }

  /**
   * Turns a bridge's MCP endpoint into its agent-stream endpoint, preserving everything else about it.
   *
   * @param {string} endpoint The `url` from the config entry.
   * @param {string} sessionId Session the stream will deliver to.
   * @returns {string} Absolute stream URL.
   */
  function streamUrl(endpoint, sessionId) {
    const parsed = new URL(endpoint);
    parsed.pathname = "/agent-stream";
    parsed.search = `?session=${encodeURIComponent(sessionId)}`;
    return parsed.toString();
  }

  /**
   * Injects one editor notice into a session as a synthetic message.
   *
   * Synthetic is load-bearing. The notice arrives in the conversation in the same position a typed
   * message would, so marking it is what keeps a build report from reading as the owner asking for
   * something. The wrapper the editor puts around the text says the same thing in words.
   *
   * @param {string} sessionId Session to inject into.
   * @param {string} text Notice body as the editor framed it.
   */
  async function inject(sessionId, text) {
    // V2 takes the typed input directly and rejects on failure; there is no path/body/throwOnError
    // envelope, and no separate client property on the context.
    await ctx.session.synthetic({ sessionID: sessionId, text });
  }

  /**
   * Opens one bridge's stream for one session, and returns once that bridge has accepted it.
   *
   * Each bridge gets its own cancellation, which is not a detail: several Unity projects run their own
   * Conduit at the same time, so one of them being closed must not disturb the streams belonging to
   * the ones that are open. A single shared cancellation here means the first unreachable project
   * tears down every live project's delivery.
   *
   * @param {{name: string, url: string, headers: Record<string, string>}} bridge Bridge to attach to.
   * @param {string} sessionId Session this stream reports to.
   * @returns {Promise<{abort: AbortController, finished: Promise<void>}>} The held stream.
   */
  async function attach(bridge, sessionId) {
    const abort = new AbortController();

    // Bounds the connect only, and is cleared the moment the bridge answers. Left armed it would
    // cancel a healthy stream a few seconds into its life.
    const timeout = setTimeout(() => abort.abort(), CONNECT_TIMEOUT_MS);

    let response;
    try {
      response = await fetch(streamUrl(bridge.url, sessionId), {
        headers: { ...bridge.headers, Accept: "text/event-stream" },
        signal: abort.signal,
      });
    } catch (error) {
      abort.abort();
      throw error;
    } finally {
      clearTimeout(timeout);
    }

    if (!response.ok || response.body === null) {
      abort.abort();
      throw new Error(`the bridge answered ${response.status} rather than opening a stream`);
    }

    // Awaiting the fetch is the attach confirmation: it resolves when the response head arrives, and
    // for a held stream that only happens once the editor has taken the socket and written it. A
    // caller that reports success without awaiting this reports every closed project as attached.
    return { abort, finished: pump(response, bridge, sessionId, abort) };
  }

  /**
   * Reads one open stream to its end, injecting each notice as it arrives.
   *
   * @param {Response} response The accepted stream response.
   * @param {{name: string}} bridge Bridge the stream belongs to.
   * @param {string} sessionId Session this stream reports to.
   * @param {AbortController} abort This stream's own cancellation.
   * @returns {Promise<void>} Resolves when the stream ends.
   */
  async function pump(response, bridge, sessionId, abort) {
    const reader = response.body.getReader();
    const decoder = new TextDecoder();
    let buffer = "";

    for (;;) {
      const { done, value } = await reader.read();

      // The signal is checked as well as awaited on. A cancelled read usually rejects, but a frame
      // already buffered can resolve first, and injecting from a stream this session has torn down
      // would deliver a notice for an editor it is no longer attached to.
      if (done || closed || abort.signal.aborted) return;

      buffer += decoder.decode(value, { stream: true });

      // Frames are separated by a blank line. Anything before the last separator is complete; the
      // remainder stays buffered, because a frame can and does arrive split across reads.
      let separator = buffer.indexOf("\n\n");
      while (separator >= 0) {
        const frame = buffer.slice(0, separator);
        buffer = buffer.slice(separator + 2);
        separator = buffer.indexOf("\n\n");

        await consume(frame, sessionId, bridge);
      }
    }
  }

  /**
   * Acts on one complete stream frame.
   *
   * @param {string} frame Raw frame text, without its trailing blank line.
   * @param {string} sessionId Session this stream belongs to.
   * @param {{name: string}} bridge Bridge the frame came from.
   */
  async function consume(frame, sessionId, bridge) {
    let payload;
    for (const line of frame.split("\n")) {
      // Comment lines carry the keepalive that holds the socket open, and the open marker. Neither is
      // data, and a parser that treated them as such would fail on every keepalive.
      if (line.startsWith(":") || !line.startsWith("data:")) continue;
      try { payload = JSON.parse(line.slice(5).trim()); }
      catch { return; }
    }

    if (payload?.type !== "notice") return;
    if (typeof payload.text !== "string" || payload.text.length === 0) return;

    // Checked rather than trusted. A plugin holds one stream per bridge per session, so a frame naming
    // a different session means the streams have been crossed somewhere, and injecting it would put
    // one conversation's build report into another's.
    if (typeof payload.sessionId === "string" && payload.sessionId !== sessionId) return;

    try { await inject(sessionId, payload.text); }
    catch (error) {
      // Reported to the harness log rather than swallowed, and rather than thrown: one failed
      // injection must not tear down a stream that is still carrying notices for this session.
      console.error(
        `[Conduit] could not inject a notice from ${bridge.name} into session ${sessionId}:`,
        error instanceof Error ? error.message : String(error));
    }
  }

  /**
   * Makes sure an opted-in session holds a stream to every reachable Conduit bridge and checks live
   * OpenCode MCP status for those bridges.
   *
   * @param {string} sessionId Session to attach.
   * @returns {Promise<{
   *   configured: number,
   *   attached: string[],
   *   unreachable: Array<{name: string, error: string}>,
   *   mcpStatus: Record<string, {status: string, error?: string}>,
   *   reconnected: string[],
   * }>} Current attachment and MCP status snapshot for this session.
   */
  async function ensureAttached(sessionId) {
    if (closed) {
      return { configured: 0, attached: [], unreachable: [], mcpStatus: {}, reconnected: [] };
    }

    const configuredBridges = bridges();
    const unreachable = [];

    for (const bridge of configuredBridges) {
      if (sessions.get(sessionId)?.has(bridge.name)) continue;

      const key = `${sessionId}\n${bridge.name}`;
      const inFlight = pending.get(key);
      if (inFlight !== undefined) {
        const failure = await inFlight;
        if (failure !== null && !sessions.get(sessionId)?.has(bridge.name)) {
          unreachable.push({ name: bridge.name, error: failure });
        }
        continue;
      }

      const attempt = (async () => {
        try {
          const held = await attach(bridge, sessionId);

          // A plugin closed while this was connecting keeps nothing it opened.
          if (closed) {
            held.abort.abort();
            return "the Conduit plugin closed while connecting";
          }

          let streams = sessions.get(sessionId);
          if (streams === undefined) {
            streams = new Map();
            sessions.set(sessionId, streams);
          }
          streams.set(bridge.name, held.abort);

          // Not awaited: the stream runs until the editor closes it. Its rejection is handled here so an
          // editor closing cannot surface as an unhandled rejection, and it names which project. When it
          // ends, only this stream is forgotten, and only while it is still the one on record, so the
          // session's next prompt or `conduit_session` call attaches again and its other bridges are left
          // alone.
          void held.finished
            .catch((error) => {
              if (held.abort.signal.aborted || closed) return;
              console.error(
                `[Conduit] the stream to ${bridge.name} for session ${sessionId} ended:`,
                error instanceof Error ? error.message : String(error));
            })
            .finally(() => {
              const current = sessions.get(sessionId);
              if (current === undefined || current.get(bridge.name) !== held.abort) return;
              current.delete(bridge.name);
              if (current.size === 0) sessions.delete(sessionId);
            });

          return null;
        } catch (error) {
          const message = error instanceof Error ? error.message : String(error);
          console.error(
            `[Conduit] could not attach session ${sessionId} to ${bridge.name}:`,
            message);
          return message;
        } finally {
          pending.delete(key);
        }
      })();

      pending.set(key, attempt);
      const failure = await attempt;
      if (failure !== null) {
        unreachable.push({ name: bridge.name, error: failure });
      }
    }

    const active = sessions.get(sessionId);
    const attached = active === undefined ? [] : Array.from(active.keys()).sort();
    const { mcpStatus, reconnected } = await recoverFailedMcp(attached);
    return { configured: configuredBridges.length, attached, unreachable, mcpStatus, reconnected };
  }

  /**
   * Opts a session into Conduit reporting, attaches it to every running bridge, recovers any latched
   * failed MCP clients for reachable bridges, and returns a truthful summary for the `conduit_session`
   * tool.
   *
   * @param {string} sessionId Exact OpenCode session id from tool execution context.
   * @returns {Promise<object>} Session id, return-stream state, and live MCP status.
   */
  async function attachSession(sessionId) {
    if (closed) {
      throw new Error("The Conduit OpenCode plugin is closed");
    }

    optedIn.add(sessionId);
    const outcome = await ensureAttached(sessionId);
    const stillFailed = outcome.attached.filter((name) => outcome.mcpStatus[name]?.status === "failed");

    let note;
    if (outcome.configured === 0) {
      note = "No enabled Conduit bridge entries were found in OpenCode's config. Connect a Unity project from Conduit first.";
    } else if (outcome.attached.length === 0) {
      note = "No running Unity Conduit bridge accepted the return stream. Open Unity with Conduit listening and call conduit_session again before starting a build.";
    } else if (stillFailed.length > 0) {
      note = `Return streams attached, but OpenCode's MCP client is still failed for: ${stillFailed.join(", ")}. Run /reload or reconnect them in /mcps before calling Conduit MCP tools.`;
    } else if (outcome.reconnected.length > 0) {
      note = `Attached to running Conduit bridges and reconnected previously failed MCP clients (${outcome.reconnected.join(", ")}). Pass sessionId to Conduit verbs targeting those projects.`;
    } else if (outcome.unreachable.length > 0) {
      note = "Attached to the running Conduit bridges listed in attached; pass sessionId to Conduit verbs targeting those projects. Bridges in unreachable are currently offline.";
    } else {
      note = "Attached to all configured Conduit bridges; pass sessionId to Conduit verbs that take a session id.";
    }

    return {
      sessionId,
      configuredBridges: outcome.configured,
      attached: outcome.attached,
      unreachable: outcome.unreachable,
      mcpStatus: outcome.mcpStatus,
      reconnected: outcome.reconnected,
      note,
    };
  }

  /**
   * Whether a session has explicitly opted into Conduit reporting through `conduit_session`.
   *
   * @param {string} sessionId Session id to test.
   * @returns {boolean} True once `conduit_session` has been called for this session.
   */
  function isOptedIn(sessionId) {
    return optedIn.has(sessionId);
  }

  /**
   * Reads the session event stream and drops a deleted session's streams.
   *
   * V2 delivers events as an abortable stream rather than through an `event` hook, and puts the session
   * id at `event.data.sessionID` rather than V1's `event.properties.info.id`. Re-subscribing with
   * capped backoff keeps a long-lived plugin attached after a stream drop.
   *
   * @param {AbortSignal} signal Cancels the subscription when the plugin unloads.
   * @returns {Promise<void>} Resolves when the plugin unloads.
   */
  async function pumpEvents(signal) {
    let delay = EVENT_RETRY_MIN_MS;
    while (!closed && !signal.aborted) {
      try {
        for await (const event of ctx.event.subscribe({ signal })) {
          delay = EVENT_RETRY_MIN_MS;
          if (closed || signal.aborted) return;
          if (event?.type === "session.deleted") {
            const deletedId = event?.data?.sessionID
              ?? event?.data?.info?.id
              ?? event?.properties?.info?.id;
            release(deletedId);
          }
        }
        return;
      } catch (error) {
        if (closed || signal.aborted) return;
        console.error(
          "[Conduit] the OpenCode event stream ended:",
          error instanceof Error ? error.message : String(error));
        await sleep(delay, signal);
        delay = Math.min(delay * 2, EVENT_RETRY_MAX_MS);
      }
    }
  }

  /**
   * Drops every stream a session holds, once OpenCode has deleted that session.
   *
   * @param {string | undefined} sessionId Session to release.
   */
  function release(sessionId) {
    if (typeof sessionId !== "string" || sessionId.length === 0) return;

    optedIn.delete(sessionId);
    const streams = sessions.get(sessionId);
    if (streams === undefined) return;

    for (const abort of streams.values()) abort.abort();
    sessions.delete(sessionId);
  }

  /**
   * Drops every stream the plugin holds.
   */
  function close() {
    closed = true;
    for (const streams of sessions.values()) {
      for (const abort of streams.values()) abort.abort();
    }
    sessions.clear();
    optedIn.clear();
    reconnecting.clear();
  }

  return { attachSession, ensureAttached, isOptedIn, pumpEvents, release, close };
}

/**
 * Sleeps until the delay elapses or the signal aborts.
 *
 * @param {number} ms Delay in milliseconds.
 * @param {AbortSignal} signal Cancellation signal.
 * @returns {Promise<void>} Resolves on timeout or abort.
 */
function sleep(ms, signal) {
  return new Promise((resolve) => {
    if (signal.aborted) { resolve(); return; }
    const timer = setTimeout(done, ms);
    timer.unref?.();
    function done() {
      clearTimeout(timer);
      signal.removeEventListener("abort", done);
      resolve();
    }
    signal.addEventListener("abort", done, { once: true });
  });
}
