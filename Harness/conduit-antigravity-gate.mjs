/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

/**
 * Antigravity PreToolUse / PostToolUse hook that mechanically blocks Conduit code, shader,
 * prefab, animator, build, input, and ProBuilder writes until the agent has read the required
 * Conduit convention documents in full within the current compaction window.
 *
 * State is stored per conversation under `<artifactDirectoryPath>/scratch/.conduit-gate-state.json`.
 * Every Antigravity compaction writes a SYSTEM CHECKPOINT step into `transcript.jsonl`; any doc
 * read recorded at or before the latest CHECKPOINT step is automatically expired, forcing a fresh
 * full read in weeks-long sessions. Any doc whose file mtime advanced on disk (for example after a
 * VCC/ALCOM Conduit upgrade) is also expired.
 */

import fs from "node:fs";
import os from "node:os";
import path from "node:path";

const GLOBAL_CONFIG_DIR = path.join(os.homedir(), ".gemini", "config");
const GLOBAL_SKILLS_DIR = path.join(GLOBAL_CONFIG_DIR, "skills");
const GLOBAL_INDEX_PATH = path.join(GLOBAL_CONFIG_DIR, "hooks", "conduit-instructions.md");

const NATIVE_READ_TOOLS = new Set(["read_file", "view_file"]);
const NATIVE_WRITE_TOOLS = new Set([
    "edit_file",
    "write_file",
    "write_to_file",
    "replace_file_content",
    "multi_replace_file_content",
    "code_action",
]);

const CONDUIT_SCRIPT_WRITE_VERBS = new Set([
    "udon-batch-edit",
    "create-usharp",
    "create-usharp-batch",
    "script-update-or-create",
    "script-update-or-create-batch",
]);

const CONDUIT_SHADER_WRITE_VERBS = new Set([
    "shader-batch-edit",
    "shader-update-or-create",
]);

const CONDUIT_PREFAB_VERBS = new Set([
    "assets-prefab-open",
    "assets-prefab-create",
    "assets-prefab-save",
    "assets-prefab-unpack",
]);

const CONDUIT_ANIMATOR_WRITE_VERBS = new Set([
    "animation-clip-create",
    "animation-clip-set",
    "animation-clip-set-curve",
    "animator-blendtree-set",
    "animator-create",
    "animator-layer-remove",
    "animator-layer-set",
    "animator-mask-create",
    "animator-mask-set",
    "animator-parameter-remove",
    "animator-parameter-set",
    "animator-state-remove",
    "animator-state-set",
    "animator-statemachine-remove",
    "animator-statemachine-set",
    "animator-transition-add",
    "animator-transition-remove",
    "animator-transition-set",
]);

const CONDUIT_BUILD_VERBS = new Set([
    "vrc-build",
    "vrc-build-test",
    "vrc-validate",
]);

const CONDUIT_INPUT_VERBS = new Set([
    "vrc-drive",
    "vrc-input",
    "vrc-look",
    "vrc-look-at",
    "vrc-look-delta",
]);

const CORE_RUNTIME_DOCS = [
    "conduit-instructions",
    "conduit-code-style",
    "conduit-udonsharp",
    "conduit-networking",
    "conduit-performance",
];

const CORE_RUNTIME_REFERENCES = [
    "conduit-udonsharp/references/language-limits-core",
    "conduit-udonsharp/references/language-limits-events-compiler",
];

const CORE_EDITOR_DOCS = [
    "conduit-instructions",
    "conduit-code-style",
    "conduit-editors",
];

/**
 * Split reference files owned by each monolithic Docs/conduit-*.md file. Reading the monolithic
 * workspace Docs/ file in full satisfies all of its split references automatically.
 */
const MONOLITHIC_DOC_REFERENCES = {
    "conduit-instructions": [
        "conduit-instructions/references/hard-stops",
        "conduit-instructions/references/subjects-code-and-world",
        "conduit-instructions/references/subjects-rendering-and-tooling",
    ],
    "conduit-udonsharp": [
        "conduit-udonsharp/references/language-limits-core",
        "conduit-udonsharp/references/language-limits-events-compiler",
        "conduit-udonsharp/references/urls-and-textures",
        "conduit-udonsharp/references/persistence",
        "conduit-udonsharp/references/world-components-api",
    ],
    "conduit-networking": [
        "conduit-networking/references/ownership",
        "conduit-networking/references/serialization-late-joiners",
        "conduit-networking/references/network-events-security",
        "conduit-networking/references/ids-and-pools",
    ],
    "conduit-vrctween": [
        "conduit-vrctween/references/creation-api",
        "conduit-vrctween/references/callbacks-easing-loops",
        "conduit-vrctween/references/patterns-and-traps",
    ],
    "conduit-vrchat-ui": [
        "conduit-vrchat-ui/references/text-and-masks",
        "conduit-vrchat-ui/references/controls-and-inputs",
    ],
    "conduit-bridge-authoring": [
        "conduit-bridge-authoring/references/async-values-and-deployment",
    ],
    "conduit-inspector-examples": [
        "conduit-inspector-examples/references/attribute-reference",
    ],
    "conduit-compile-console": [
        "conduit-compile-console/references/busy-editor-and-verbs",
    ],
};

/**
 * Deterministic payload-triggered contextual rules inspected on every runtime script write
 * (udon-batch-edit, create-usharp, create-usharp-batch, script-update-or-create).
 */
const CONTEXTUAL_CODE_REF_RULES = [
    {
        pattern: /\b(VRCUrl|VRCStringDownloader|VRCImageDownloader|Texture2D|LoadImage)\b/,
        docs: ["conduit-udonsharp/references/urls-and-textures"],
    },
    {
        pattern: /\b(PlayerData|VRCEnablePersistence|OnPlayerDataUpdated|OnPlayerRestored|PlayerObject)\b/,
        docs: ["conduit-udonsharp/references/persistence"],
    },
    {
        pattern: /\b(VRC_Pickup|VRCObjectSync|VRCStation|VRCMirrorReflection|VRCPortalMarker)\b/,
        docs: ["conduit-udonsharp/references/world-components-api"],
    },
    {
        pattern: /\b(SetOwner|IsOwner|GetOwner|OnOwnershipRequest|OnOwnershipTransferred)\b/,
        docs: ["conduit-networking/references/ownership"],
    },
    {
        pattern: /\b(UdonSynced|RequestSerialization|OnDeserialization|OnPreSerialization|OnPostSerialization)\b/,
        docs: ["conduit-networking/references/serialization-late-joiners"],
    },
    {
        pattern: /\b(SendCustomNetworkEvent|NetworkCallable|NetworkEventTarget|NetworkCalling)\b/,
        docs: ["conduit-networking/references/network-events-security"],
    },
    {
        pattern: /\b(VRCObjectPool|VRCInstantiate|NetworkID|NetworkIds)\b/,
        docs: ["conduit-networking/references/ids-and-pools"],
    },
    {
        pattern: /\b(VRCTween|VRCTweenHandle)\b/,
        docs: [
            "conduit-vrctween",
            "conduit-vrctween/references/creation-api",
            "conduit-vrctween/references/callbacks-easing-loops",
            "conduit-vrctween/references/patterns-and-traps",
        ],
    },
    {
        pattern: /\b(TMP_Text|TextMeshProUGUI|TextMeshPro|RectMask2D)\b/,
        docs: [
            "conduit-vrchat-ui",
            "conduit-vrchat-ui/references/text-and-masks",
        ],
    },
    {
        pattern: /\b(ScrollRect|VRCUrlInputField|TMP_InputField|InputField)\b/,
        docs: [
            "conduit-vrchat-ui",
            "conduit-vrchat-ui/references/controls-and-inputs",
        ],
    },
];

const DEFAULT_READ_LINE_LIMIT = 800;
const DEFAULT_READ_BYTE_LIMIT = 46080;

function readStdin() {
    return new Promise((resolve) => {
        let data = "";
        process.stdin.setEncoding("utf8");
        process.stdin.on("data", (chunk) => {
            data += chunk;
        });
        process.stdin.on("end", () => resolve(data));
        process.stdin.on("error", () => resolve(""));
    });
}

function emit(obj) {
    process.stdout.write(JSON.stringify(obj) + "\n");
}

function normalizePath(p) {
    if (typeof p !== "string") return "";
    return p.replace(/\\/g, "/");
}

function getStatePath(payload) {
    const convId = String(payload.conversationId || "default").replace(/[^a-zA-Z0-9_-]/g, "_");
    if (payload.artifactDirectoryPath) {
        return path.join(payload.artifactDirectoryPath, "scratch", ".conduit-gate-state.json");
    }
    return path.join(os.tmpdir(), `conduit-gate-state-${convId}.json`);
}

function loadState(statePath) {
    try {
        if (fs.existsSync(statePath)) {
            const parsed = JSON.parse(fs.readFileSync(statePath, "utf8"));
            if (parsed && typeof parsed === "object") {
                if (!parsed.reads || typeof parsed.reads !== "object") parsed.reads = {};
                return parsed;
            }
        }
    } catch {
        // Corrupted state starts fresh so the gate fails safe (re-requires reads).
    }
    return { reads: {}, firstWriteApprovedAtCheckpoint: -2 };
}

function saveState(statePath, state) {
    try {
        fs.mkdirSync(path.dirname(statePath), { recursive: true });
        const tmp = `${statePath}.${process.pid}.tmp`;
        fs.writeFileSync(tmp, JSON.stringify(state, null, 2) + "\n", "utf8");
        fs.renameSync(tmp, statePath);
    } catch {
        // Never crash the hook on state write failure.
    }
}

/**
 * Scans the tail of transcript.jsonl in reverse chunks to find the highest step_index of a
 * SYSTEM CHECKPOINT (compaction) step. Returns -1 when no compaction has occurred.
 */
function findLastCheckpointStep(transcriptPath) {
    if (!transcriptPath || !fs.existsSync(transcriptPath)) return -1;

    try {
        const stat = fs.statSync(transcriptPath);
        const fd = fs.openSync(transcriptPath, "r");
        try {
            const chunkSize = 65536;
            let pos = stat.size;
            let carry = "";

            while (pos > 0) {
                const readSize = Math.min(chunkSize, pos);
                pos -= readSize;
                const buf = Buffer.alloc(readSize);
                fs.readSync(fd, buf, 0, readSize, pos);
                const text = buf.toString("utf8") + carry;
                const lines = text.split("\n");
                carry = pos > 0 ? lines.shift() || "" : "";

                for (let i = lines.length - 1; i >= 0; i--) {
                    const line = lines[i].trim();
                    if (!line || !line.includes('"CHECKPOINT"')) continue;
                    try {
                        const obj = JSON.parse(line);
                        if (obj && obj.type === "CHECKPOINT" && typeof obj.step_index === "number") {
                            return obj.step_index;
                        }
                    } catch {
                        // Ignore partial or malformed lines.
                    }
                }
            }
        } finally {
            fs.closeSync(fd);
        }
    } catch {
        return -1;
    }

    return -1;
}

/**
 * Extracts a canonical Conduit doc id (e.g. "conduit-code-style", "conduit-instructions", or
 * "conduit-udonsharp/references/language-limits") from a read file path, or null when the file
 * is not a Conduit convention doc/skill/reference.
 */
function parseConduitDocId(rawPath) {
    const norm = normalizePath(rawPath);
    if (!norm) return null;

    let match = norm.match(/\/skills\/(conduit-[a-z0-9-]+)\/references\/([a-z0-9-]+)\.md$/i);
    if (match) return `${match[1].toLowerCase()}/references/${match[2].toLowerCase()}`;

    match = norm.match(/\/(?:Docs|hooks)\/(conduit-[a-z0-9-]+)\.md$/i);
    if (match) return match[1].toLowerCase();

    match = norm.match(/\/skills\/(conduit-[a-z0-9-]+)\/SKILL\.md$/i);
    if (match) return match[1].toLowerCase();

    match = norm.match(/\/mcp\/[^/]+\/instructions\.md$/i);
    if (match) return "conduit-instructions";

    return null;
}

/**
 * True when the path is an unsplit copy of a document: a package Docs/ file, the index copy beside the
 * installed hook, or the index as the harness stores it from the MCP server.
 */
function isMonolithicDocsRead(rawPath) {
    const norm = normalizePath(rawPath);
    return /\/Docs\/conduit-[a-z0-9-]+\.md$/i.test(norm)
        || /\/hooks\/conduit-instructions\.md$/i.test(norm)
        || /\/mcp\/[^/]+\/instructions\.md$/i.test(norm);
}

/**
 * Adds the hard stops when the index was read as its installed skill, whose SKILL.md does not carry them.
 * The subject lists stay optional there because they only matter when the owning skill is unclear. An
 * unsplit index read already covers everything, so nothing is added for it.
 */
function withIndexReferences(docs, state) {
    const indexId = "conduit-instructions";
    const entry = state.reads[indexId];
    if (!docs.includes(indexId) || !entry) return docs;
    if (!/\/skills\/conduit-instructions\/SKILL\.md$/i.test(normalizePath(entry.path))) return docs;
    return [...docs, "conduit-instructions/references/hard-stops"];
}

function isReferenceDocId(docId) {
    return typeof docId === "string" && docId.includes("/references/");
}

function getInstalledReferencePath(refDocId) {
    const match = String(refDocId || "").match(/^(conduit-[a-z0-9-]+)\/references\/([a-z0-9-]+)$/i);
    if (!match) return null;
    return path.join(GLOBAL_SKILLS_DIR, match[1].toLowerCase(), "references", `${match[2].toLowerCase()}.md`);
}

function referenceExistsOnDisk(refDocId) {
    const refPath = getInstalledReferencePath(refDocId);
    return Boolean(refPath && fs.existsSync(refPath));
}

function getFileStats(rawPath) {
    try {
        const stat = fs.statSync(rawPath);
        const content = fs.readFileSync(rawPath, "utf8");
        const trimmed = content.endsWith("\n") ? content.slice(0, -1) : content;
        const totalLines = trimmed.length === 0 ? 0 : trimmed.split(/\r?\n/).length;
        return { mtimeMs: stat.mtimeMs, size: stat.size, totalLines };
    } catch {
        return null;
    }
}

function mergeRanges(ranges) {
    if (!ranges.length) return [];
    const sorted = ranges
        .map(([a, b]) => [Math.max(1, a), Math.max(a, b)])
        .sort((x, y) => x[0] - y[0]);
    const merged = [sorted[0]];
    for (let i = 1; i < sorted.length; i++) {
        const prev = merged[merged.length - 1];
        const curr = sorted[i];
        if (curr[0] <= prev[1] + 1) {
            prev[1] = Math.max(prev[1], curr[1]);
        } else {
            merged.push(curr);
        }
    }
    return merged;
}

function isRangeComplete(ranges, totalLines) {
    if (totalLines <= 0) return true;
    const merged = mergeRanges(ranges);
    return merged.length > 0 && merged[0][0] <= 1 && merged[0][1] >= totalLines;
}

function recordDocRead(payload, state) {
    const args = (payload.toolCall && payload.toolCall.args) || {};
    const rawPath = args.Path || args.AbsolutePath || args.path || "";
    const docId = parseConduitDocId(rawPath);
    if (!docId) return false;

    const stats = getFileStats(rawPath);
    if (!stats) return false;

    const stepIdx = typeof payload.stepIdx === "number" ? payload.stepIdx : 0;
    const startLine = Number.isInteger(args.StartLine)
        ? args.StartLine
        : Number.isInteger(args.StartLineNumber)
            ? args.StartLineNumber
            : 1;
    const hasExplicitEnd = Number.isInteger(args.EndLine) || Number.isInteger(args.EndLineNumber);
    const endLine = Number.isInteger(args.EndLine)
        ? args.EndLine
        : Number.isInteger(args.EndLineNumber)
            ? args.EndLineNumber
            : Math.min(stats.totalLines, startLine + DEFAULT_READ_LINE_LIMIT - 1);

    const existing = state.reads[docId];
    const lastCheckpoint = findLastCheckpointStep(payload.transcriptPath);
    const keepExisting =
        existing &&
        existing.stepIdx > lastCheckpoint &&
        existing.path === normalizePath(rawPath) &&
        Math.abs((existing.mtimeMs || 0) - stats.mtimeMs) < 1000;

    const ranges = keepExisting && Array.isArray(existing.ranges) ? [...existing.ranges] : [];
    const hitByteCap = !hasExplicitEnd && stats.size > DEFAULT_READ_BYTE_LIMIT && !args.ByteOffset;
    if (!hitByteCap) {
        ranges.push([startLine, endLine]);
    } else {
        // Approximate line coverage when truncated by the 46 KB read cap.
        const approxLines = Math.max(1, Math.floor((DEFAULT_READ_BYTE_LIMIT / stats.size) * stats.totalLines));
        ranges.push([startLine, Math.min(stats.totalLines - 1, startLine + approxLines - 1)]);
    }

    const merged = mergeRanges(ranges);
    const full = isRangeComplete(merged, stats.totalLines);

    state.reads[docId] = {
        stepIdx,
        path: normalizePath(rawPath),
        mtimeMs: stats.mtimeMs,
        totalLines: stats.totalLines,
        ranges: merged,
        full,
    };

    // Reading the monolithic Docs/conduit-*.md file in full covers all of its split references.
    if (full && isMonolithicDocsRead(rawPath) && Array.isArray(MONOLITHIC_DOC_REFERENCES[docId])) {
        for (const refId of MONOLITHIC_DOC_REFERENCES[docId]) {
            state.reads[refId] = {
                stepIdx,
                path: normalizePath(rawPath),
                mtimeMs: stats.mtimeMs,
                totalLines: stats.totalLines,
                ranges: merged,
                full: true,
            };
        }
    }

    return true;
}

/**
 * Resolves the best readable absolute path on disk for a Conduit doc or reference id so the deny
 * message gives the agent an exact path it can pass directly to read_file from any workspace.
 */
function resolveDocPath(docId, workspacePaths) {
    if (isReferenceDocId(docId)) {
        const installedRef = getInstalledReferencePath(docId);
        if (installedRef && fs.existsSync(installedRef)) return installedRef;
        const parentSkill = docId.split("/references/")[0];
        return resolveDocPath(parentSkill, workspacePaths);
    }

    if (Array.isArray(workspacePaths)) {
        for (const ws of workspacePaths) {
            if (!ws) continue;
            const candidates = [
                path.join(ws, "Packages", "com.itsrenji.conduit", "Docs", `${docId}.md`),
                path.join(ws, "Docs", `${docId}.md`),
            ];
            for (const candidate of candidates) {
                if (fs.existsSync(candidate)) return candidate;
            }
        }
    }

    if (docId === "conduit-instructions") {
        if (fs.existsSync(GLOBAL_INDEX_PATH)) return GLOBAL_INDEX_PATH;
    }

    const globalSkill = path.join(GLOBAL_SKILLS_DIR, docId, "SKILL.md");
    if (fs.existsSync(globalSkill)) return globalSkill;

    return docId === "conduit-instructions" ? GLOBAL_INDEX_PATH : globalSkill;
}

/**
 * Checks whether a native file edit/write target sits inside a Unity project's Assets/ folder
 * that has Conduit installed.
 */
function isConduitManagedUnitySource(rawPath) {
    const norm = normalizePath(rawPath);
    if (!norm) return false;

    const ext = path.extname(norm).toLowerCase();
    if (![".cs", ".shader", ".hlsl", ".cginc", ".compute"].includes(ext)) return false;

    const assetsIdx = norm.toLowerCase().indexOf("/assets/");
    if (assetsIdx < 0) return false;

    const projectRoot = rawPath.slice(0, assetsIdx);
    if (!projectRoot) return false;

    if (fs.existsSync(path.join(projectRoot, "Packages", "com.itsrenji.conduit"))) return true;

    const manifestPath = path.join(projectRoot, "Packages", "manifest.json");
    if (fs.existsSync(manifestPath)) {
        try {
            const manifest = fs.readFileSync(manifestPath, "utf8");
            if (manifest.includes("com.itsrenji.conduit")) return true;
        } catch {
            // Ignore unreadable manifest.
        }
    }

    return false;
}

/**
 * Unwraps conduit-run ({ verb, arguments }) so inner bridge verbs cannot bypass doc gating.
 */
function unwrapMcpInvocation(toolName, mcpArgs) {
    const normalizedTool = typeof toolName === "string" ? toolName.trim().toLowerCase() : "";
    if (normalizedTool === "conduit-run" && mcpArgs && typeof mcpArgs === "object" && typeof mcpArgs.verb === "string") {
        const innerVerb = mcpArgs.verb.trim().toLowerCase();
        const innerArgs = mcpArgs.arguments && typeof mcpArgs.arguments === "object" ? mcpArgs.arguments : {};
        return { effectiveVerb: innerVerb, effectiveArgs: innerArgs };
    }
    return { effectiveVerb: normalizedTool, effectiveArgs: mcpArgs };
}

/**
 * Extracts target script paths from a Conduit MCP script-write call so Editor-only scripts can
 * require conduit-editors instead of the full runtime UdonSharp/networking/performance set.
 */
function extractTargetPaths(mcpArgs) {
    const paths = [];
    if (!mcpArgs || typeof mcpArgs !== "object") return paths;

    const pushIfString = (v) => {
        if (typeof v === "string" && v.trim()) paths.push(normalizePath(v.trim()));
    };

    pushIfString(mcpArgs.assetPath);
    pushIfString(mcpArgs.file_path);
    pushIfString(mcpArgs.path);
    pushIfString(mcpArgs.filePath);
    pushIfString(mcpArgs.file);
    pushIfString(mcpArgs.scriptPath);
    pushIfString(mcpArgs.folder);

    for (const key of ["edits", "files", "scripts", "items", "entries"]) {
        const arr = mcpArgs[key];
        if (!Array.isArray(arr)) continue;
        for (const item of arr) {
            if (typeof item === "string") {
                pushIfString(item);
            } else if (item && typeof item === "object") {
                pushIfString(item.assetPath);
                pushIfString(item.file_path);
                pushIfString(item.path);
                pushIfString(item.filePath);
                pushIfString(item.file);
                pushIfString(item.scriptPath);
            }
        }
    }

    return paths;
}

function collectContextualDocs(mcpArgs) {
    if (!mcpArgs || typeof mcpArgs !== "object") return [];
    let serialized = "";
    try {
        serialized = JSON.stringify(mcpArgs);
    } catch {
        return [];
    }

    const docs = [];
    for (const rule of CONTEXTUAL_CODE_REF_RULES) {
        if (!rule.pattern.test(serialized)) continue;
        for (const id of rule.docs) {
            if (isReferenceDocId(id) && !referenceExistsOnDisk(id)) continue;
            if (!docs.includes(id)) docs.push(id);
        }
    }
    return docs;
}

function requiredDocsForConduitTool(toolName, mcpArgs) {
    if (CONDUIT_SCRIPT_WRITE_VERBS.has(toolName)) {
        const targets = extractTargetPaths(mcpArgs);
        const allEditor =
            targets.length > 0 &&
            targets.every((p) => /(?:^|\/)editor\//i.test(p));
        if (allEditor) {
            return {
                docs: CORE_EDITOR_DOCS,
                isCodeWrite: true,
            };
        }

        const docs = [...CORE_RUNTIME_DOCS];
        for (const refId of CORE_RUNTIME_REFERENCES) {
            if (referenceExistsOnDisk(refId) && !docs.includes(refId)) {
                docs.push(refId);
            }
        }
        for (const ctxId of collectContextualDocs(mcpArgs)) {
            if (!docs.includes(ctxId)) {
                docs.push(ctxId);
            }
        }
        return {
            docs,
            isCodeWrite: true,
        };
    }

    if (CONDUIT_SHADER_WRITE_VERBS.has(toolName)) {
        return {
            docs: ["conduit-instructions", "conduit-code-style", "conduit-shaders"],
            isCodeWrite: true,
        };
    }

    if (CONDUIT_PREFAB_VERBS.has(toolName)) {
        return { docs: ["conduit-instructions", "conduit-assets-prefabs"], isCodeWrite: false };
    }

    if (CONDUIT_ANIMATOR_WRITE_VERBS.has(toolName)) {
        return { docs: ["conduit-instructions", "conduit-animator"], isCodeWrite: false };
    }

    if (CONDUIT_BUILD_VERBS.has(toolName)) {
        return { docs: ["conduit-instructions", "conduit-build-validation"], isCodeWrite: false };
    }

    if (CONDUIT_INPUT_VERBS.has(toolName)) {
        return { docs: ["conduit-instructions", "conduit-vrc-input"], isCodeWrite: false };
    }

    if (toolName.startsWith("probuilder-")) {
        return { docs: ["conduit-instructions", "conduit-probuilder"], isCodeWrite: false };
    }

    return null;
}

function handlePreToolUse(payload) {
    const toolCall = payload.toolCall || {};
    const toolName = String(toolCall.name || "").toLowerCase();
    const args = toolCall.args || {};

    // Rule A: Block native file edits/writes on Unity .cs/.shader sources in Conduit projects.
    if (NATIVE_WRITE_TOOLS.has(toolName)) {
        const targetPath = args.Path || args.TargetFile || args.path || "";
        if (isConduitManagedUnitySource(targetPath)) {
            const ext = path.extname(targetPath).toLowerCase();
            const verb = ext === ".cs" ? "udon-batch-edit / create-usharp" : "shader-batch-edit / shader-update-or-create";
            emit({
                decision: "deny",
                reason:
                    `CONDUIT GATE BLOCKED: Native ${toolName} is forbidden on Unity source files under Assets/ ` +
                    `(${targetPath}). Use Conduit's ${verb} MCP verb instead.`,
            });
            return;
        }
        emit({ decision: "allow" });
        return;
    }

    // Rule B: Gate Conduit MCP write verbs on full doc reads within the current compaction window.
    const rawMcpToolName = typeof args.ToolName === "string" ? args.ToolName : "";
    if (!rawMcpToolName) {
        emit({ decision: "allow" });
        return;
    }

    const { effectiveVerb: mcpToolName, effectiveArgs: mcpArgs } = unwrapMcpInvocation(rawMcpToolName, args.Arguments);
    const requirement = requiredDocsForConduitTool(mcpToolName, mcpArgs);
    if (!requirement) {
        emit({ decision: "allow" });
        return;
    }

    const statePath = getStatePath(payload);
    const state = loadState(statePath);
    const lastCheckpoint = findLastCheckpointStep(payload.transcriptPath);

    const missing = [];
    for (const docId of withIndexReferences(requirement.docs, state)) {
        const entry = state.reads[docId];
        const docPath = resolveDocPath(docId, payload.workspacePaths);

        if (!entry) {
            missing.push(`- ${docId} (not read): ${docPath}`);
            continue;
        }

        if (entry.stepIdx <= lastCheckpoint) {
            missing.push(`- ${docId} (expired after compaction at step ${lastCheckpoint}): ${docPath}`);
            continue;
        }

        if (!entry.full) {
            missing.push(`- ${docId} (only partially read; read the full file): ${docPath}`);
            continue;
        }

        // Invalidate if the doc on disk was updated since it was read (e.g. VCC/ALCOM upgrade).
        try {
            const diskPath = entry.path && fs.existsSync(entry.path) ? entry.path : docPath;
            if (fs.existsSync(diskPath)) {
                const currentMtime = fs.statSync(diskPath).mtimeMs;
                if (currentMtime > (entry.mtimeMs || 0) + 1000) {
                    missing.push(`- ${docId} (updated on disk since last read): ${diskPath}`);
                    continue;
                }
            }
        } catch {
            // If stat fails, keep existing read validity.
        }
    }

    if (missing.length > 0) {
        emit({
            decision: "deny",
            reason:
                `CONDUIT DOC GATE BLOCKED '${mcpToolName}': You MUST read every required Conduit document ` +
                `in full via read_file in the current context window before writing code or modifying assets.\n` +
                `Missing or expired:\n${missing.join("\n")}\n` +
                `Read these files in full (and any other relevant subject skills from conduit-instructions.md, ` +
                `such as conduit-vrchat-ui, conduit-audio, conduit-vrctween, conduit-world-components, etc.), then retry.`,
        });
        return;
    }

    // Layer 3A: One-time human-in-the-loop checkpoint on the first code/shader write per compaction window,
    // listing every Conduit doc read so far so the user can catch a missed specialized subject skill on script #1.
    if (requirement.isCodeWrite && state.firstWriteApprovedAtCheckpoint !== lastCheckpoint) {
        const activeDocs = Object.entries(state.reads)
            .filter(([, entry]) => entry && entry.full && entry.stepIdx > lastCheckpoint)
            .map(([id]) => id)
            .sort();
        const targets = extractTargetPaths(mcpArgs);
        const targetLabel = targets.length > 0 ? targets.join(", ") : mcpToolName;

        emit({
            decision: "force_ask",
            reason:
                `Conduit gate (first write in this context window): target=${targetLabel}. ` +
                `Docs read in full: [${activeDocs.join(", ")}]. ` +
                `Approve if no additional subject skills (e.g. conduit-vrchat-ui, conduit-audio, conduit-vrctween) are needed.`,
        });
        return;
    }

    emit({ decision: "allow" });
}

function handlePostToolUse(payload) {
    if (payload.error) {
        emit({});
        return;
    }

    const toolCall = payload.toolCall || {};
    const toolName = String(toolCall.name || "").toLowerCase();
    const args = toolCall.args || {};

    const statePath = getStatePath(payload);
    let state = null;
    let dirty = false;

    if (NATIVE_READ_TOOLS.has(toolName) || args.Path || args.AbsolutePath) {
        state = loadState(statePath);
        if (recordDocRead(payload, state)) {
            dirty = true;
        }
    }

    const rawMcpToolName = typeof args.ToolName === "string" ? args.ToolName : "";
    const { effectiveVerb: mcpToolName } = unwrapMcpInvocation(rawMcpToolName, args.Arguments);
    if (mcpToolName && (CONDUIT_SCRIPT_WRITE_VERBS.has(mcpToolName) || CONDUIT_SHADER_WRITE_VERBS.has(mcpToolName))) {
        if (!state) state = loadState(statePath);
        const lastCheckpoint = findLastCheckpointStep(payload.transcriptPath);
        if (state.firstWriteApprovedAtCheckpoint !== lastCheckpoint) {
            state.firstWriteApprovedAtCheckpoint = lastCheckpoint;
            dirty = true;
        }
    }

    if (dirty && state) {
        saveState(statePath, state);
    }

    emit({});
}

async function main() {
    const raw = await readStdin();
    if (!raw.trim()) {
        emit({});
        return;
    }

    let payload;
    try {
        payload = JSON.parse(raw);
    } catch {
        emit({});
        return;
    }

    if (payload.hookEventName === "PreToolUse") {
        handlePreToolUse(payload);
    } else if (payload.hookEventName === "PostToolUse") {
        handlePostToolUse(payload);
    } else {
        emit({});
    }
}

main().catch(() => emit({}));
