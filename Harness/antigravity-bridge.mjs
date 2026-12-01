/*
SPDX-License-Identifier: LicenseRef-PolyForm-Shield-1.0.0
Copyright (c) 2026 ItsRenji. All rights reserved.

Licensed under the PolyForm Shield License 1.0.0. See LICENSE.md in the Conduit package, or
https://polyformproject.org/licenses/shield/1.0.0
*/

import { execFile, execFileSync } from "node:child_process";
import fs from "node:fs";
import net from "node:net";
import os from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";

// Conduit's delivery bridge for Antigravity, run as a sidecar that Antigravity launches itself.
//
// Antigravity hands this process the language-server address, its CSRF token and the `agentapi` executable
// through the environment, which is why delivery belongs here: the credential never leaves the runtime that
// issued it, and nothing reads it out of another process's command line.
//
// The bridge is event-driven. It listens on a local pipe and blocks there; the editor writes one line when a
// notice is ready, and the bridge turns that into `agentapi send-message`. There is no timer, no interval
// and no re-check anywhere in this file.

const PIPE = process.platform === "win32"
  ? `\\\\.\\pipe\\conduit-antigravity-sidecar-v1${process.env.CONDUIT_PIPE_SUFFIX ?? ""}`
  : path.join(os.tmpdir(), `conduit-antigravity-sidecar-${process.getuid?.() ?? "user"}${process.env.CONDUIT_PIPE_SUFFIX ?? ""}.sock`);

const DIR = path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1"));
const SECRET_PATH = path.join(DIR, "bridge.secret");
const MAX_LINE = 1_000_000;

/**
 * `agentapi` is the documented entry point, and Antigravity puts it on this process's PATH.
 *
 * Two different binaries answer to it, and they take different arguments. A standalone `agentapi`
 * executable takes the subcommand directly. The language-server binary Antigravity names in
 * ANTIGRAVITY_AGENTAPI_EXE needs "agentapi" as its first argument, because it is one subcommand among many
 * on that executable. Sending the wrong shape to either one fails, so the resolved source decides the
 * argument list.
 *
 * On Windows the PATH entry may be a batch file, which cannot be executed without a shell; routing notice
 * text through a shell is not acceptable, so only a real executable is taken from PATH.
 */
const AGENTAPI = resolveAgentapi();

/**
 * Resolves the agentapi executable once, remembering which argument shape it takes.
 *
 * @returns {{path: string, needsSubcommand: boolean}} The binary and whether it takes "agentapi" first.
 */
function resolveAgentapi() {
  try {
    const finder = process.platform === "win32" ? "where.exe" : "which";
    const found = execFileSync(finder, ["agentapi"], { encoding: "utf8", windowsHide: true, timeout: 5_000, stdio: ["ignore", "pipe", "ignore"] })
      .split(/\r?\n/)
      .map((line) => line.trim())
      .filter((line) => line !== "");
    const direct = found.find((candidate) => process.platform !== "win32" || /\.exe$/i.test(candidate));
    if (direct !== undefined) return { path: direct, needsSubcommand: false };
  } catch {
    // Fall through to the executable Antigravity put in the environment.
  }
  const declared = typeof process.env.ANTIGRAVITY_AGENTAPI_EXE === "string" ? process.env.ANTIGRAVITY_AGENTAPI_EXE : "";
  return { path: declared, needsSubcommand: declared !== "" };
}

/**
 * Builds the argument list for the binary that was resolved.
 *
 * @param {{path: string, needsSubcommand: boolean}} api Resolved binary.
 * @param {string} conversationId Antigravity cascade id.
 * @param {string} text Notice body.
 * @returns {string[]} Arguments to pass to that binary.
 */
export function agentapiArgs(api, conversationId, text) {
  const head = api.needsSubcommand ? ["agentapi", "send-message"] : ["send-message"];
  return [...head, conversationId, text];
}

/**
 * Reads the local secret that proves a delivery request came from Conduit on this machine.
 *
 * @returns {string} The secret, or an empty string when it cannot be read.
 */
function secret() {
  try {
    return fs.readFileSync(SECRET_PATH, "utf8").trim();
  } catch {
    return "";
  }
}

/**
 * Delivers one notice into one conversation through Antigravity's own programmatic interface.
 *
 * @param {string} conversationId Antigravity cascade id.
 * @param {string} text Notice body.
 * @returns {Promise<{ok: boolean, detail: string}>} Outcome to report to the editor.
 */
function sendMessage(conversationId, text) {
  return new Promise((resolve) => {
    if (AGENTAPI.path === "") {
      resolve({ ok: false, detail: "no agentapi executable is available to this sidecar" });
      return;
    }
    execFile(AGENTAPI.path, agentapiArgs(AGENTAPI, conversationId, text), { timeout: 120_000, windowsHide: true }, (error, stdout, stderr) => {
      if (error) {
        resolve({ ok: false, detail: String(stderr || error.message).slice(0, 500) });
        return;
      }
      resolve({ ok: true, detail: "accepted by agentapi send-message" });
    });
  });
}

/**
 * Handles one delivery request.
 *
 * Fails closed: a missing or unreadable secret means no local process can prove it is allowed to inject a
 * message, so nothing is delivered. An open check here would let any local process type into the cascade.
 *
 * @param {string} line One JSON line from the editor.
 * @returns {Promise<{id?: string, ok: boolean, detail: string}>} Reply for that request.
 */
async function handleLine(line) {
  let request;
  try {
    request = JSON.parse(line);
  } catch {
    return { ok: false, detail: "malformed delivery request" };
  }

  const expected = secret();
  if (expected === "" || request.secret !== expected) {
    return { ok: false, detail: "refused a delivery request without the local secret" };
  }

  const conversationId = typeof request.conversationId === "string" ? request.conversationId.trim() : "";
  const text = typeof request.text === "string" ? request.text : "";
  if (!/^[0-9a-f-]{16,64}$/i.test(conversationId) || text.length === 0) {
    return { ok: false, detail: "a delivery request needs a cascade id and a notice body" };
  }

  return { id: request.id, ...(await sendMessage(conversationId, text)) };
}

const startedDirectly = process.argv[1] !== undefined && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url);

if (startedDirectly) {
  if (process.platform !== "win32") fs.rmSync(PIPE, { force: true });

  const server = net.createServer((socket) => {
    socket.setEncoding("utf8");
    let buffer = "";
    socket.on("data", (chunk) => {
      buffer += chunk;
      if (buffer.length > MAX_LINE) {
        socket.destroy();
        return;
      }
      let newline;
      while ((newline = buffer.indexOf("\n")) >= 0) {
        const line = buffer.slice(0, newline);
        buffer = buffer.slice(newline + 1);
        if (!line.trim()) continue;
        void handleLine(line).then((result) => {
          if (!socket.destroyed) socket.write(`${JSON.stringify(result)}\n`);
        });
      }
    });
  });

  server.listen(PIPE);

  // Antigravity owns this process: it restarts the sidecar if it exits or errors.
  process.on("SIGTERM", () => server.close(() => process.exit(0)));
}
