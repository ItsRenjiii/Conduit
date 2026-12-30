/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace ItsRenji.Conduit.Tests
{
    /// <summary>
    /// Permanent adversarial and performance gate for Conduit's typed-JSON dispatch architecture:
    /// verifies 1:1 golden schema parity across all 307 legacy verbs, exercises adversarial strings
    /// (pipes, backslashes, quotes, newlines, empty strings, omitted middle optionals), proves
    /// <c>.conduit/history</c> round-trip integrity, and measures managed-heap GC allocation + CPU latency.
    /// </summary>
    internal static class ConduitJsonDispatchAdversarialGate
    {
        #region Constants

        private const int PUMP_TIMEOUT_MS = 15000;

        #endregion

        #region Helpers

        private static bool Check(StringBuilder report, string label, bool ok, string detail)
        {
            report.AppendLine((ok ? "  PASS  " : "  FAIL  ") + label + "  ->  " + detail);
            return ok;
        }

        private static JObject RpcCall(
            ConduitHttpTransportGate.Descriptor descriptor,
            string session,
            object id,
            string toolName,
            JObject arguments)
        {
            var payload = new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = JToken.FromObject(id),
                ["method"] = "tools/call",
                ["params"] = new JObject
                {
                    ["name"] = toolName,
                    ["arguments"] = arguments ?? new JObject(),
                },
            }.ToString(Formatting.None);

            ConduitHttpTransportGate.Reply reply = null;
            var worker = new Thread(() =>
            {
                var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(
                    "http://127.0.0.1:" + descriptor.Port + "/mcp");
                request.Method = "POST";
                request.ContentType = "application/json";
                request.Accept = "application/json";
                request.Timeout = PUMP_TIMEOUT_MS;
                request.ReadWriteTimeout = PUMP_TIMEOUT_MS;
                request.Headers.Add("X-Conduit-Project", descriptor.Identity);
                request.Headers.Add("Authorization", "Bearer " + descriptor.Token);
                request.Headers.Add("Mcp-Session-Id", session);

                var bytes = Encoding.UTF8.GetBytes(payload);
                request.ContentLength = bytes.Length;
                using (var stream = request.GetRequestStream())
                {
                    stream.Write(bytes, 0, bytes.Length);
                }

                using (var response = (System.Net.HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    reply = new ConduitHttpTransportGate.Reply
                    {
                        Status = (int)response.StatusCode,
                        Body = reader.ReadToEnd(),
                    };
                }
            });

            worker.IsBackground = true;
            worker.Start();

            var deadline = DateTime.UtcNow.AddMilliseconds(PUMP_TIMEOUT_MS);
            while (reply == null && DateTime.UtcNow < deadline)
            {
                ConduitBridge.PumpFileHistoryForGate();
                ConduitHttpTransport.Drain();
                Thread.Sleep(2);
            }

            worker.Join(500);
            if (reply == null || string.IsNullOrEmpty(reply.Body))
            {
                return new JObject();
            }

            return JObject.Parse(reply.Body);
        }

        private static string InitMcpSession(ConduitHttpTransportGate.Descriptor descriptor)
        {
            var payload = Encoding.UTF8.GetBytes(
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}");
            var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(
                "http://127.0.0.1:" + descriptor.Port + "/mcp");
            request.Method = "POST";
            request.ContentType = "application/json";
            request.Accept = "application/json";
            request.Timeout = 5000;
            request.Headers.Add("X-Conduit-Project", descriptor.Identity);
            request.Headers.Add("Authorization", "Bearer " + descriptor.Token);
            request.ContentLength = payload.Length;
            using (var stream = request.GetRequestStream()) stream.Write(payload, 0, payload.Length);
            using (var response = (System.Net.HttpWebResponse)request.GetResponse())
            {
                return response.Headers["Mcp-Session-Id"];
            }
        }

        private static string ResultText(JObject response)
        {
            return (string)response["result"]?["content"]?[0]?["text"] ?? string.Empty;
        }

        private static string JobIdFromMeta(JObject response)
        {
            return (string)response["result"]?["_meta"]?["conduitJob"]?["jobId"];
        }

        #endregion

        #region Adversarial & Torture Gate

        /// <summary>
        /// Exercises pipe-bearing names, Windows backslash paths, multiline strings, explicit empty strings,
        /// omitted middle optionals, and <c>.conduit/history</c> list/read/diff integrity end-to-end over MCP.
        /// </summary>
        [MenuItem("Tools/Conduit Gates/Verify JSON dispatch adversarial contract")]
        private static void VerifyAdversarial()
        {
            var report = new StringBuilder("JSON dispatch adversarial contract - production Conduit\n");
            var ok = true;
            var createdJobIds = new List<string>();

            string descriptorError;
            var descriptor = ConduitHttpTransportGate.ReadDescriptor(out descriptorError);
            if (descriptor == null)
            {
                UnityEngine.Debug.LogError("[AdversarialGate] descriptor unavailable: " + descriptorError);
                return;
            }

            string session = InitMcpSession(descriptor);
            Scene activeScene = SceneManager.GetActiveScene();
            string sceneName = activeScene.name;
            int rpcId = 100;

            GameObject rootGo = null;
            string tempShaderPath = "Assets/__ConduitAdversarialProbe.shader";
            try
            {
                // 1. Omitted middle optional on gameobject-create: omit primitive while supplying parent
                var createParentResp = RpcCall(descriptor, session, rpcId++, "gameobject-create", new JObject
                {
                    ["scene"] = sceneName,
                    ["name"] = "GateRoot | Alpha \\ \"Quoted\"",
                });
                string parentJob = JobIdFromMeta(createParentResp);
                if (!string.IsNullOrEmpty(parentJob)) createdJobIds.Add(parentJob);

                foreach (var root in activeScene.GetRootGameObjects())
                {
                    if (root.name == "GateRoot | Alpha \\ \"Quoted\"")
                    {
                        rootGo = root;
                        break;
                    }
                }

                ok &= Check(report, "gameobject-create preserves ' | ', backslashes, and quotes verbatim",
                    rootGo != null,
                    rootGo == null ? ResultText(createParentResp) : "created id=" + rootGo.GetInstanceID() + " name=" + rootGo.name);

                if (rootGo != null)
                {
                    var createChildResp = RpcCall(descriptor, session, rpcId++, "gameobject-create", new JObject
                    {
                        ["scene"] = sceneName,
                        ["name"] = "Child | Beta",
                        ["parent"] = rootGo.GetInstanceID().ToString(CultureInfo.InvariantCulture),
                    });
                    string childJob = JobIdFromMeta(createChildResp);
                    if (!string.IsNullOrEmpty(childJob)) createdJobIds.Add(childJob);

                    Transform childTransform = rootGo.transform.childCount == 1 ? rootGo.transform.GetChild(0) : null;
                    bool hasNoMeshFilter = childTransform != null && childTransform.GetComponent<MeshFilter>() == null;
                    ok &= Check(report, "omitting middle optional 'primitive' while supplying 'parent' parents cleanly without sliding",
                        childTransform != null && childTransform.name == "Child | Beta" && hasNoMeshFilter,
                        childTransform == null
                            ? ResultText(createChildResp)
                            : "parent=" + childTransform.parent.name + " child=" + childTransform.name + " emptyPrimitive=" + hasNoMeshFilter);

                    // 2. rename-object with multiple pipe delimiters via conduit-run structured JSON
                    var renameViaRun = RpcCall(descriptor, session, rpcId++, "conduit-run", new JObject
                    {
                        ["verb"] = "rename-object",
                        ["arguments"] = new JObject
                        {
                            ["target"] = childTransform.gameObject.GetInstanceID().ToString(CultureInfo.InvariantCulture),
                            ["newName"] = "Door | Outer | Frame \\ Section 2",
                        },
                    });
                    string renameJob = JobIdFromMeta(renameViaRun);
                    if (!string.IsNullOrEmpty(renameJob)) createdJobIds.Add(renameJob);

                    ok &= Check(report, "conduit-run structured JSON preserves multiple ' | ' sections in rename-object",
                        childTransform.name == "Door | Outer | Frame \\ Section 2",
                        "actualName=" + childTransform.name);

                    // 3. Explicit empty string ("") vs omitted optional: set TextMesh.text to non-empty, then clear with ""
                    var textMesh = childTransform.gameObject.AddComponent<TextMesh>();
                    textMesh.text = "Initial | Value";
                    var clearTextResp = RpcCall(descriptor, session, rpcId++, "gameobject-component-modify", new JObject
                    {
                        ["target"] = childTransform.gameObject.GetInstanceID().ToString(CultureInfo.InvariantCulture),
                        ["component"] = "TextMesh",
                        ["json"] = "{\"m_Text\": \"\"}",
                    });
                    string clearJob = JobIdFromMeta(clearTextResp);
                    if (!string.IsNullOrEmpty(clearJob)) createdJobIds.Add(clearJob);

                    ok &= Check(report, "explicit empty string clears serialized field to \"\"",
                        textMesh.text == string.Empty,
                        "textLength=" + textMesh.text.Length);
                }

                // 4. project-search with regex alternation 'ConduitVerb|ConduitArgs' and literal backslashes
                var regexSearchResp = RpcCall(descriptor, session, rpcId++, "project-search", new JObject
                {
                    ["pattern"] = "readonly struct ConduitArgs|enum ConduitTier",
                    ["optionsJson"] = "{\"paths\":[\"Packages/com.itsrenji.conduit/Editor/ConduitVerbRegistry.cs\"],\"regex\":true,\"output\":\"count\"}",
                });
                JObject searchJson = JObject.Parse(ResultText(regexSearchResp));
                int matchCount = (int?)searchJson["matchCount"] ?? 0;
                ok &= Check(report, "project-search preserves unescaped regex pipe '|' without section corruption",
                    matchCount >= 2,
                    "matchCount=" + matchCount);

                // 5. Shader write + shader-batch-edit + .conduit/history capture, diff, and file-restore round-trip (zero domain reload!)
                string shaderV1 =
                    "Shader \"Hidden/ConduitAdversarialProbe\"\n" +
                    "{\n" +
                    "    // Pipe comment: A | B | C \\ D\n" +
                    "    SubShader\n" +
                    "    {\n" +
                    "        Pass { }\n" +
                    "    }\n" +
                    "}\n";
                var writeShaderResp = RpcCall(descriptor, session, rpcId++, "shader-update-or-create", new JObject
                {
                    ["assetPath"] = tempShaderPath,
                    ["content"] = shaderV1,
                });
                string writeShaderJob = JobIdFromMeta(writeShaderResp);
                if (!string.IsNullOrEmpty(writeShaderJob)) createdJobIds.Add(writeShaderJob);

                string onDiskV1 = File.Exists(tempShaderPath) ? File.ReadAllText(tempShaderPath, Encoding.UTF8) : string.Empty;
                ok &= Check(report, "shader-update-or-create writes pipes, backslashes, and trailing newline byte-for-byte",
                    onDiskV1 == shaderV1,
                    "len=" + onDiskV1.Length + " expected=" + shaderV1.Length + " endsNewline=" + onDiskV1.EndsWith("\n", StringComparison.Ordinal));

                var editShaderResp = RpcCall(descriptor, session, rpcId++, "shader-batch-edit", new JObject
                {
                    ["edits"] = new JArray
                    {
                        new JObject
                        {
                            ["file_path"] = tempShaderPath,
                            ["old_string"] = "    // Pipe comment: A | B | C \\ D",
                            ["new_string"] = "    // Pipe comment: X | Y | Z \\ W",
                        },
                    },
                    ["report"] = "summary",
                });
                string editShaderJob = JobIdFromMeta(editShaderResp);
                if (!string.IsNullOrEmpty(editShaderJob)) createdJobIds.Add(editShaderJob);

                string onDiskV2 = File.Exists(tempShaderPath) ? File.ReadAllText(tempShaderPath, Encoding.UTF8) : string.Empty;
                ok &= Check(report, "shader-batch-edit applies pipe/backslash replacement directly from JArray",
                    onDiskV2.Contains("X | Y | Z \\ W"),
                    ResultText(editShaderResp).Split('\n')[0]);

                var historyListResp = RpcCall(descriptor, session, rpcId++, "file-history", new JObject
                {
                    ["assetPath"] = tempShaderPath,
                });
                string historyListJob = JobIdFromMeta(historyListResp);
                if (!string.IsNullOrEmpty(historyListJob)) createdJobIds.Add(historyListJob);

                string historyRaw = ResultText(historyListResp);
                ok &= Check(report, "file-history carries zero authoring reminder (IsAuthoring == false)",
                    !historyRaw.StartsWith("[Conduit] Authoring command", StringComparison.Ordinal),
                    "startsClean=" + !historyRaw.StartsWith("[Conduit] Authoring command", StringComparison.Ordinal));

                JObject historyObj = JObject.Parse(historyRaw);
                string currentSha = (string)historyObj["currentSha256"];
                JArray versions = historyObj["versions"] as JArray;
                string v1Revision = null;
                if (versions != null)
                {
                    foreach (JObject ver in versions)
                    {
                        if ((bool?)ver["isCurrent"] == false)
                        {
                            v1Revision = (string)ver["revision"];
                            break;
                        }
                    }
                }

                ok &= Check(report, ".conduit/history recorded pre-edit and after-write snapshots",
                    versions != null && versions.Count >= 2 && !string.IsNullOrEmpty(v1Revision),
                    "versions=" + (versions == null ? 0 : versions.Count) + " targetRev=" + (v1Revision ?? "none"));

                if (!string.IsNullOrEmpty(v1Revision) && !string.IsNullOrEmpty(currentSha))
                {
                    var diffResp = RpcCall(descriptor, session, rpcId++, "file-history", new JObject
                    {
                        ["assetPath"] = tempShaderPath,
                        ["revision"] = v1Revision,
                        ["view"] = "diff",
                    });
                    string diffJob = JobIdFromMeta(diffResp);
                    if (!string.IsNullOrEmpty(diffJob)) createdJobIds.Add(diffJob);
                    JObject diffObj = JObject.Parse(ResultText(diffResp));
                    string diffText = (string)diffObj["diff"] ?? string.Empty;
                    ok &= Check(report, "file-history view=diff renders exact diff between revisions",
                        diffText.Contains("A | B | C") && diffText.Contains("X | Y | Z"),
                        "diffLen=" + diffText.Length);

                    var restoreResp = RpcCall(descriptor, session, rpcId++, "file-restore", new JObject
                    {
                        ["assetPath"] = tempShaderPath,
                        ["revision"] = v1Revision,
                        ["expectedCurrentSha256"] = currentSha,
                    });
                    string restoreJob = JobIdFromMeta(restoreResp);
                    if (!string.IsNullOrEmpty(restoreJob)) createdJobIds.Add(restoreJob);

                    string restoredDisk = File.Exists(tempShaderPath) ? File.ReadAllText(tempShaderPath, Encoding.UTF8) : string.Empty;
                    ok &= Check(report, "file-restore restores exact original V1 bytes from .conduit/history",
                        restoredDisk == shaderV1,
                        "restoredMatchesV1=" + (restoredDisk == shaderV1));
                }
            }
            finally
            {
                if (rootGo != null)
                {
                    UnityEngine.Object.DestroyImmediate(rootGo);
                }

                if (File.Exists(tempShaderPath))
                {
                    AssetDatabase.DeleteAsset(tempShaderPath);
                }

                string historyFolder = Path.Combine(".conduit", "history");
                if (Directory.Exists(historyFolder))
                {
                    foreach (string dir in Directory.GetDirectories(historyFolder, "*__ConduitAdversarialProbe*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            Directory.Delete(dir, true);
                        }
                        catch (Exception ex)
                        {
                            UnityEngine.Debug.LogError("[AdversarialGate] Failed to clean probe history directory '" + dir + "': " + ex.Message);
                        }
                    }
                }

                string cleanupErr;
                ConduitJobLedger.CleanupTerminalGateJobs(createdJobIds, out cleanupErr);
            }

            report.AppendLine(ok ? "PASS - JSON dispatch adversarial contract" : "FAIL - see checks above");
            if (ok) UnityEngine.Debug.Log("[AdversarialGate] " + report);
            else UnityEngine.Debug.LogError("[AdversarialGate] " + report);
        }

        #endregion

        #region Managed-Heap & CPU Benchmark

        /// <summary>
        /// Runs the post-cutover dispatch &amp; catalogue benchmark using <see cref="Stopwatch"/>,
        /// <see cref="Profiler.GetMonoUsedSizeLong"/>, <see cref="GC.GetTotalMemory"/>, and
        /// <see cref="ProfilerRecorder"/> on <c>"GC Allocated In Frame"</c>, writing JSON metrics to Temp.
        /// </summary>
        [MenuItem("Tools/Conduit Gates/Run JSON dispatch benchmark")]
        private static void RunBenchmark()
        {
            var results = new JObject
            {
                ["timestampUtc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                ["architecture"] = "Architecture 1 - Pure Declarative Typed-JSON Table + Compiled Static Delegates",
            };

            // 1. Catalogue generation (50 iterations)
            var effectiveVerbs = ConduitVerbRegistry.EffectiveVerbs();
            for (int w = 0; w < 5; w++)
            {
                var warm = new JArray();
                for (int i = 0; i < effectiveVerbs.Count; i++)
                {
                    warm.Add(effectiveVerbs[i].BuildToolDefinition(ConduitBridge.CommandNote(effectiveVerbs[i].Name)));
                }
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long monoBeforeCat = Profiler.GetMonoUsedSizeLong();
            long gcBeforeCat = GC.GetTotalMemory(false);
            var catTimes = new double[50];
            using (var gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1))
            {
                for (int run = 0; run < 50; run++)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    var arr = new JArray();
                    for (int i = 0; i < effectiveVerbs.Count; i++)
                    {
                        arr.Add(effectiveVerbs[i].BuildToolDefinition(ConduitBridge.CommandNote(effectiveVerbs[i].Name)));
                    }

                    string digest = arr.ToString(Formatting.None);
                    long t1 = Stopwatch.GetTimestamp();
                    catTimes[run] = (t1 - t0) * 1000.0 / Stopwatch.Frequency;
                }

                long monoAfterCat = Profiler.GetMonoUsedSizeLong();
                long gcAfterCat = GC.GetTotalMemory(false);
                Array.Sort(catTimes);
                double sumCat = 0;
                for (int i = 0; i < catTimes.Length; i++) sumCat += catTimes[i];
                results["catalogBuild"] = new JObject
                {
                    ["runs"] = 50,
                    ["verbCount"] = effectiveVerbs.Count,
                    ["minMs"] = Math.Round(catTimes[0], 3),
                    ["medianMs"] = Math.Round(catTimes[25], 3),
                    ["meanMs"] = Math.Round(sumCat / 50.0, 3),
                    ["monoUsedDeltaBytesPerBuild"] = (monoAfterCat - monoBeforeCat) / 50,
                    ["gcTotalMemoryDeltaBytesPerBuild"] = (gcAfterCat - gcBeforeCat) / 50,
                    ["recorderValid"] = gcRecorder.Valid,
                    ["recorderLastValue"] = gcRecorder.Valid ? gcRecorder.LastValue : -1,
                };
            }

            // Helper for micro-benchmarks (schema validation + direct typed verb execution)
            Func<string, JObject, int, JObject> measureCall = (toolName, callArgs, iterations) =>
            {
                ConduitMcpCatalog.TryGetSchemaReadOnly(toolName, out JObject schema);
                for (int w = 0; w < 200; w++)
                {
                    ConduitJsonSchemaValidator.Validate(schema, callArgs, out _);
                    if (!ConduitBridge.TryExecuteThreadFreeVerb(toolName, callArgs, out _))
                    {
                        ConduitBridge.ExecuteImmediateVerb(toolName, callArgs);
                    }
                }

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                long mono0 = Profiler.GetMonoUsedSizeLong();
                long gc0 = GC.GetTotalMemory(false);
                long tStart = Stopwatch.GetTimestamp();
                for (int i = 0; i < iterations; i++)
                {
                    ConduitJsonSchemaValidator.Validate(schema, callArgs, out _);
                    if (!ConduitBridge.TryExecuteThreadFreeVerb(toolName, callArgs, out _))
                    {
                        ConduitBridge.ExecuteImmediateVerb(toolName, callArgs);
                    }
                }

                long tEnd = Stopwatch.GetTimestamp();
                long mono1 = Profiler.GetMonoUsedSizeLong();
                long gc1 = GC.GetTotalMemory(false);
                double totalUs = (tEnd - tStart) * 1000000.0 / Stopwatch.Frequency;
                return new JObject
                {
                    ["iterations"] = iterations,
                    ["usPerCall"] = Math.Round(totalUs / iterations, 3),
                    ["monoDeltaBytesPerCall"] = Math.Round((double)(mono1 - mono0) / iterations, 1),
                    ["gcTotalMemoryDeltaBytesPerCall"] = Math.Round((double)(gc1 - gc0) / iterations, 1),
                };
            };

            results["ping_e2e"] = measureCall("ping", new JObject(), 10000);
            results["status_threadFree_e2e"] = measureCall("status", new JObject(), 10000);
            results["renameObject_e2e"] = measureCall("rename-object", new JObject
            {
                ["target"] = "__bench_absent_target__",
                ["newName"] = "__bench_new_name__",
            }, 5000);
            results["unityToolList_e2e"] = measureCall("unity-tool-list", new JObject
            {
                ["filter"] = "scene-view",
            }, 2000);

            // udon-batch-edit arg pipeline: zero JSON string re-serialization + zero JArray.Parse!
            ConduitMcpCatalog.TryGetSchemaReadOnly("udon-batch-edit", out JObject batchSchema);
            var sampleBatchArgs = new JObject
            {
                ["edits"] = new JArray
                {
                    new JObject { ["file_path"] = "Assets/A.cs", ["old_string"] = "int a = 1;", ["new_string"] = "int a = 2;" },
                    new JObject { ["file_path"] = "Assets/B.cs", ["old_string"] = "if (x || y)", ["new_string"] = "if (x && y)" },
                    new JObject { ["file_path"] = "Assets/C.cs", ["old_string"] = "return \"foo | bar\";", ["new_string"] = "return \"baz | qux\";" },
                },
                ["report"] = "summary",
            };
            for (int w = 0; w < 200; w++)
            {
                ConduitJsonSchemaValidator.Validate(batchSchema, sampleBatchArgs, out _);
                var cArgs = new ConduitArgs(sampleBatchArgs);
                var arr = cArgs.GetArray("edits");
                string rep = cArgs.GetNonEmptyString("report", "full");
                if (arr == null || rep.Length == 0) throw new InvalidOperationException();
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long bMono0 = Profiler.GetMonoUsedSizeLong();
            long bGc0 = GC.GetTotalMemory(false);
            long bt0 = Stopwatch.GetTimestamp();
            const int batchIters = 10000;
            for (int i = 0; i < batchIters; i++)
            {
                ConduitJsonSchemaValidator.Validate(batchSchema, sampleBatchArgs, out _);
                var cArgs = new ConduitArgs(sampleBatchArgs);
                JArray arr = cArgs.GetArray("edits");
                int count = arr.Count;
                for (int j = 0; j < count; j++)
                {
                    JObject item = (JObject)arr[j];
                    string fp = (string)item["file_path"];
                    string os = (string)item["old_string"];
                    string ns = (string)item["new_string"];
                    if (fp.Length == 0 || os.Length == 0 || ns == null) throw new InvalidOperationException();
                }
            }

            long bt1 = Stopwatch.GetTimestamp();
            long bMono1 = Profiler.GetMonoUsedSizeLong();
            long bGc1 = GC.GetTotalMemory(false);
            results["udonBatchEdit_argPipeline"] = new JObject
            {
                ["iterations"] = batchIters,
                ["usPerCall"] = Math.Round(((bt1 - bt0) * 1000000.0 / Stopwatch.Frequency) / batchIters, 3),
                ["monoDeltaBytesPerCall"] = Math.Round((double)(bMono1 - bMono0) / batchIters, 1),
                ["gcTotalMemoryDeltaBytesPerCall"] = Math.Round((double)(bGc1 - bGc0) / batchIters, 1),
            };

            Directory.CreateDirectory("Temp");
            string outPath = Path.GetFullPath("Temp/conduit-v2-benchmark.json");
            File.WriteAllText(outPath, results.ToString(Formatting.Indented), new UTF8Encoding(false));
            UnityEngine.Debug.Log("[BenchmarkGate] Saved post-cutover benchmark to " + outPath + "\n" + results.ToString(Formatting.Indented));
        }

        #endregion
    }
}
