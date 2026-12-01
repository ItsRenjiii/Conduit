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
// V1 plugins were one function returning hooks such as `tool.execute.before` and `shell.env`, built with
// @opencode-ai/plugin. V2 removed that API outright: a plugin default-exports `{ id, setup }`, the plugin
// context is also the authenticated client, prompts arrive through `ctx.session.hook("prompt", ...)`,
// session events through an abortable `ctx.event.subscribe` stream, and a message is injected with
// `ctx.session.synthetic`. V2 also refuses a configured plugin path that is a file, so this module is the
// implementation behind `index.js` in a plugin directory.
//
// It exists because a Unity world build outlives the call that started it. The editor answers a verb that
// finishes inside the client's own time limit on the call itself; a build, an upload or a bake does not,
// and by the time it finishes the call has already returned. This side holds a stream so the result has
// somewhere to go, and injects it as a synthetic message when it arrives.
//
// The connection runs OUTWARD, from here to the editor, which is what makes this harness work at all. The
// editor cannot discover an address for an OpenCode session, so the side that is already inside the
// harness connects to the side that can be found.
//
// Nothing here polls. The stream is held open and the editor writes when it has something; a closed
// socket is itself the disconnect notice, and the session's next prompt attaches it again.

const CONFIG_PATH = path.join(os.homedir(), ".config", "opencode", "opencode.json");
const PLUGIN_ID = "conduit.opencode";

// The header every Conduit bridge requires, and the marker that tells a Conduit entry apart from any
// other remote MCP server in the same config. Matched case-insensitively because the config is written
// by hand as often as by the editor.
const IDENTITY_HEADER = "x-conduit-project";

const CONNECT_TIMEOUT_MS = 4000;

/**
 * Conduit's OpenCode plugin, in the shape V2 loads: the default export of the plugin directory's server
 * part, with `setup` called once per plugin load.
 */
export default {
  id: PLUGIN_ID,

  /**
   * Attaches this harness to every Conduit bridge its sessions may call, and holds each bridge's stream
   * open for the lifetime of the plugin.
   *
   * @param {object} ctx Plugin context, which is also OpenCode's authenticated client.
   * @returns {Promise<() => void>} Cleanup run when OpenCode unloads the plugin.
   */
  async setup(ctx) {
    const link = createLink(ctx);

    // V2 has no before-tool hook, so a session is attached when it submits a prompt: the stream is open
    // before any tool call that prompt can make, which is the same guarantee the V1 hook gave. The
    // callback returns the attach so a client that awaits the hook has the stream open before the turn
    // proceeds; a build verb checks for its return stream before starting work.
    await ctx.session.hook("prompt", async (event) => {
      if (typeof event?.sessionID !== "string" || event.sessionID.length === 0) return;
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

  // Attachments still connecting, keyed by session and bridge, so two prompts run back to back wait on
  // the one connect rather than opening two streams to the same bridge.
  const pending = new Map();

  // Sessions that have already been told their Conduit session id, so the notice is injected once and
  // not on every prompt.
  const announced = new Set();

  let closed = false;

  /**
   * Reads every Conduit bridge out of OpenCode's own global config.
   *
   * ONE installed copy of this plugin serves all of them, which is the whole reason it discovers them
   * instead of being pinned to one at install. OpenCode imports every registered plugin at startup
   * whether or not the project behind it is open, so a copy per project would cost a module per project
   * ever connected - and every copy would register the same tool name, leaving whichever loaded last to
   * answer for all of them.
   *
   * The config is also the source of truth for the ENDPOINT rather than anything stored here, because
   * the editor picks a fresh port each run and rewrites its own entry accordingly.
   *
   * @returns {Array<{name: string, url: string, headers: Record<string, string>}>} Bridges found.
   */
  function bridges() {
    let parsed;
    try { parsed = JSON.parse(fs.readFileSync(CONFIG_PATH, "utf8")); }
    catch { return []; }

    const servers = parsed?.mcp;
    if (servers === null || typeof servers !== "object") return [];

    const found = [];
    for (const [name, entry] of Object.entries(servers)) {
      if (entry === null || typeof entry !== "object") continue;
      if (entry.enabled === false) continue;
      if (typeof entry.url !== "string" || entry.url.length === 0) continue;

      const headers = entry.headers;
      if (headers === null || typeof headers !== "object") continue;

      // The identity header is what tells a Conduit entry apart from any other remote MCP server in the
      // same config; its value is the project, which is why several entries legitimately carry it.
      const carriesIdentity = Object.keys(headers)
        .some((key) => key.toLowerCase() === IDENTITY_HEADER);
      if (!carriesIdentity) continue;

      found.push({ name, url: entry.url, headers });
    }

    return found;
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
   * Injects one notice into a session as a synthetic message.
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
   * Tells a session its own Conduit session id, once.
   *
   * V1 handed this to the agent through a `shell.env` hook, which V2 removed; the verbs that take a
   * session id still need one, so the id is delivered in the only channel V2 offers. Sent as a synthetic
   * notice rather than as typed text, for the same reason every other notice is.
   *
   * @param {string} sessionId Session to report.
   */
  async function announceSessionId(sessionId) {
    if (announced.has(sessionId)) return;
    announced.add(sessionId);
    try {
      await inject(sessionId, `Conduit session id for this conversation: ${sessionId}. Pass it to Conduit verbs that take a session id.`);
    } catch (error) {
      console.error(
        `[Conduit] could not report the session id to ${sessionId}:`,
        error instanceof Error ? error.message : String(error));
    }
  }

  /**
   * Opens one bridge's stream for one session, and returns once that bridge has accepted it.
   *
   * Each bridge gets its OWN cancellation, which is not a detail: several Unity projects run their own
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

    // Bounds the CONNECT only, and is cleared the moment the bridge answers. Left armed it would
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

    // Awaiting the fetch IS the attach confirmation: it resolves when the response head arrives, and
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
   * Makes sure a session holds a stream to every bridge it may call, and reports its session id once.
   *
   * Runs on each prompt. A session already attached returns at the map lookup, so only the first prompt
   * does real work. A bridge that refuses is left for the verb itself to report, which a build verb does
   * before it starts work; the editor still learns the session id through its own stream when it comes
   * up, so a refused bridge is retried on the next prompt rather than giving up.
   *
   * @param {string} sessionId Session that submitted a prompt.
   * @returns {Promise<void>} Resolves once every reachable bridge is held or has failed.
   */
  async function ensureAttached(sessionId) {
    if (closed) return;

    await announceSessionId(sessionId);

    for (const bridge of bridges()) {
      if (sessions.get(sessionId)?.has(bridge.name)) continue;

      const key = `${sessionId}\n${bridge.name}`;
      const inFlight = pending.get(key);
      if (inFlight !== undefined) { await inFlight; continue; }

      const attempt = (async () => {
        try {
          const held = await attach(bridge, sessionId);

          // A plugin closed while this was connecting keeps nothing it opened.
          if (closed) { held.abort.abort(); return; }

          let streams = sessions.get(sessionId);
          if (streams === undefined) {
            streams = new Map();
            sessions.set(sessionId, streams);
          }
          streams.set(bridge.name, held.abort);

          // Not awaited: the stream runs until the editor closes it. Its rejection is handled here so an
          // editor closing cannot surface as an unhandled rejection, and it names which project. When it
          // ends, only THIS stream is forgotten, and only while it is still the one on record, so the
          // session's next prompt attaches again and its other bridges are left alone.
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
        } catch (error) {
          console.error(
            `[Conduit] could not attach session ${sessionId} to ${bridge.name}:`,
            error instanceof Error ? error.message : String(error));
        } finally {
          pending.delete(key);
        }
      })();

      pending.set(key, attempt);
      await attempt;
    }
  }

  /**
   * Reads the session event stream and drops a deleted session's streams.
   *
   * V2 delivers events as an abortable stream rather than through an `event` hook. Re-subscribing after
   * a dropped connection is what keeps a long-lived plugin attached to its sessions.
   *
   * @param {AbortSignal} signal Cancels the subscription when the plugin unloads.
   * @returns {Promise<void>} Resolves when the plugin unloads.
   */
  async function pumpEvents(signal) {
    for (;;) {
      try {
        for await (const event of ctx.event.subscribe({ signal })) {
          if (closed || signal.aborted) return;
          if (event?.type === "session.deleted") release(event.properties?.info?.id);
        }
        return;
      } catch (error) {
        if (closed || signal.aborted) return;
        console.error("[Conduit] the OpenCode event stream ended:", error instanceof Error ? error.message : String(error));
        await new Promise((resolve) => setTimeout(resolve, 1_000));
      }
    }
  }

  /**
   * Drops every stream a session holds, once OpenCode has deleted that session.
   *
   * @param {string | undefined} sessionId Session to release.
   */
  function release(sessionId) {
    if (typeof sessionId !== "string") return;

    announced.delete(sessionId);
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
    announced.clear();
  }

  return { ensureAttached, pumpEvents, release, close };
}
