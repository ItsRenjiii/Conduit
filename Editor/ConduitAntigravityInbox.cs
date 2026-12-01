/*
SPDX-License-Identifier: LicenseRef-PolyForm-Shield-1.0.0
Copyright (c) 2026 ItsRenji. All rights reserved.

Licensed under the PolyForm Shield License 1.0.0. See LICENSE.md in the Conduit package, or
https://polyformproject.org/shield/1.0.0
*/

using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ItsRenji.Conduit
{
    /// <summary>Delivers notices to an exact Antigravity cascade through Conduit's own delivery sidecar.</summary>
    /// <remarks>
    /// Antigravity 2.35 moved the language-server credential onto that process's stdin, so the Connect endpoint
    /// Conduit used to call answers 401 and its token cannot be read from the command line. What remains is the
    /// interface Antigravity documents for itself: a sidecar it launches, which is handed the language-server
    /// address, its token and the agentapi executable in its environment.
    /// <para>
    /// Conduit installs <c>~/.gemini/config/sidecars/conduit</c> and this class writes one line per request to
    /// that bridge's pipe. Reachability checks ask the bridge to verify the exact cascade id through
    /// <c>agentapi get-conversation-metadata</c> so another harness's session id is never claimed, and delivery
    /// turns a notice into <c>agentapi send-message</c> inside the runtime that issued the credential. Nothing
    /// here reads or holds a token, and nothing polls: the pipe is opened per request and closed when the reply
    /// arrives.
    /// </para>
    /// </remarks>
    internal static class ConduitAntigravityInbox
    {
        #region Constants

        /// <summary>Pipe the Conduit sidecar bridge listens on.</summary>
        private const string PIPE_NAME = "conduit-antigravity-sidecar-v1";

        /// <summary>Longest wait for the bridge to accept a connection.</summary>
        private const int CONNECT_TIMEOUT_MS = 3000;

        /// <summary>Longest wait for the bridge to confirm whether one cascade exists.</summary>
        private const int PROBE_TIMEOUT_MS = 10000;

        /// <summary>
        /// Longest wait for the bridge's delivery reply.
        /// </summary>
        /// <remarks>
        /// The bridge answers only after Antigravity's own send returns, so this covers a busy editor without
        /// leaving a caller waiting indefinitely.
        /// </remarks>
        private const int REPLY_TIMEOUT_MS = 60000;

        /// <summary>Largest reply line accepted.</summary>
        private const int MAX_REPLY_BYTES = 64 * 1024;

        /// <summary>Bridge action that verifies whether Antigravity lists one exact cascade.</summary>
        private const string ACTION_CHECK = "check";

        /// <summary>Bridge action that sends one notice to a verified cascade.</summary>
        private const string ACTION_SEND = "send";

        /// <summary>Refusal returned by an older bridge that does not yet understand the check action.</summary>
        private const string LEGACY_BODY_REFUSAL = "a delivery request needs a cascade id and a notice body";

        /// <summary>Shape an Antigravity cascade id must match before any pipe exchange is attempted.</summary>
        private static readonly Regex CascadeIdPattern =
            new Regex("^[0-9a-f-]{16,64}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        #endregion

        #region Paths

        /// <summary>Conduit's sidecar directory inside Antigravity's configuration.</summary>
        /// <returns>Absolute path.</returns>
        private static string SidecarDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini", "config", "sidecars", "conduit");
        }

        /// <summary>Local secret the bridge checks every request against.</summary>
        /// <returns>Absolute path.</returns>
        private static string SecretPath()
        {
            return Path.Combine(SidecarDir(), "bridge.secret");
        }

        /// <summary>Validates platform, cascade id shape and reads the local bridge secret.</summary>
        /// <param name="cascadeId">Antigravity cascade id.</param>
        /// <param name="secret">Receives the trimmed local secret.</param>
        /// <param name="detail">Receives why the request cannot proceed.</param>
        /// <returns>True when the request is safe to send to the bridge.</returns>
        private static bool TryPrepare(string cascadeId, out string secret, out string detail)
        {
            secret = null;
            detail = null;

            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                detail = "Conduit's Antigravity delivery bridge is currently installed on Windows only";
                return false;
            }

            if (string.IsNullOrEmpty(cascadeId))
            {
                detail = "no Antigravity cascade id was given";
                return false;
            }

            if (!CascadeIdPattern.IsMatch(cascadeId))
            {
                detail = "Antigravity lists no cascade named " + cascadeId;
                return false;
            }

            string path = SecretPath();
            if (!File.Exists(path))
            {
                detail = "Conduit's Antigravity delivery sidecar is not installed, so nothing can reach that "
                    + "cascade";
                return false;
            }

            try
            {
                secret = File.ReadAllText(path, Encoding.UTF8).Trim();
            }
            catch (Exception ex)
            {
                detail = "Conduit could not read the Antigravity sidecar secret: " + ex.GetType().Name + ": "
                    + ex.Message;
                return false;
            }

            if (secret.Length == 0)
            {
                detail = "Conduit's Antigravity delivery sidecar secret is empty, so nothing can authenticate to it";
                return false;
            }

            return true;
        }

        #endregion

        #region Availability and delivery

        /// <summary>Whether Antigravity currently owns this exact cascade through the running delivery bridge.</summary>
        /// <param name="cascadeId">Antigravity cascade id.</param>
        /// <param name="detail">Receives the verification evidence or why it is not reachable.</param>
        /// <returns>True when the bridge confirmed Antigravity lists this exact cascade.</returns>
        internal static bool CanDeliver(string cascadeId, out string detail)
        {
            string secret;
            if (!TryPrepare(cascadeId, out secret, out detail)) return false;

            string request = new JObject
            {
                ["id"] = Guid.NewGuid().ToString("N"),
                ["action"] = ACTION_CHECK,
                ["secret"] = secret,
                ["conversationId"] = cascadeId,
            }.ToString(Formatting.None);

            string response;
            bool wrote;
            if (!TryExchange(request, PROBE_TIMEOUT_MS, out response, out detail, out wrote)) return false;

            JObject reply;
            try { reply = JObject.Parse(response); }
            catch (Exception)
            {
                detail = "Conduit's Antigravity bridge answered a cascade check with something that was not a result";
                return false;
            }

            bool accepted = (bool?)reply["ok"] ?? false;
            string reason = (string)reply["detail"] ?? string.Empty;
            if (!accepted)
            {
                if (string.Equals(reason, LEGACY_BODY_REFUSAL, StringComparison.OrdinalIgnoreCase))
                {
                    detail = "Conduit's Antigravity delivery sidecar is out of date and cannot verify cascade "
                        + "ids - restart Antigravity once so the updated bridge loads";
                    return false;
                }

                detail = reason.Length == 0 ? "Antigravity lists no cascade named " + cascadeId : reason;
                return false;
            }

            detail = reason.Length == 0 ? "Antigravity lists cascade " + cascadeId : reason;
            return true;
        }

        /// <summary>Sends one notice through the delivery sidecar.</summary>
        /// <param name="cascadeId">Antigravity cascade id.</param>
        /// <param name="text">Notice body.</param>
        /// <param name="detail">Receives the bridge's own outcome.</param>
        /// <param name="unconfirmed">True when the request was written but its answer was lost.</param>
        /// <returns>True when the bridge reports the notice was accepted.</returns>
        internal static bool TryDeliver(
            string cascadeId, string text, out string detail, out bool unconfirmed)
        {
            unconfirmed = false;

            string secret;
            if (!TryPrepare(cascadeId, out secret, out detail)) return false;

            string request = new JObject
            {
                ["id"] = Guid.NewGuid().ToString("N"),
                ["action"] = ACTION_SEND,
                ["secret"] = secret,
                ["conversationId"] = cascadeId,
                ["text"] = text ?? string.Empty,
            }.ToString(Formatting.None);

            string response;
            bool wrote;
            if (!TryExchange(request, REPLY_TIMEOUT_MS, out response, out detail, out wrote))
            {
                unconfirmed = wrote;
                if (unconfirmed)
                {
                    detail = "the notice was written to Conduit's Antigravity bridge but no reply came back, so "
                        + "it may or may not have been accepted: " + detail;
                }

                return false;
            }

            JObject reply;
            try { reply = JObject.Parse(response); }
            catch (Exception)
            {
                unconfirmed = true;
                detail = "Conduit's Antigravity bridge answered something that was not a result";
                return false;
            }

            bool accepted = (bool?)reply["ok"] ?? false;
            string reason = (string)reply["detail"] ?? string.Empty;
            if (!accepted)
            {
                detail = "Conduit's Antigravity bridge refused the notice"
                    + (reason.Length == 0 ? string.Empty : ": " + reason);
                return false;
            }

            detail = "Antigravity cascade " + cascadeId
                + " accepted the notice through the delivery sidecar ("
                + (reason.Length == 0 ? "accepted" : reason) + "). Acceptance by Antigravity, not proof the "
                + "model has read it.";
            return true;
        }

        #endregion

        #region Pipe transport

        /// <summary>Opens the bridge's pipe, bounded, and reports why when it cannot.</summary>
        /// <param name="stream">Receives the connected pipe.</param>
        /// <param name="error">Receives why the connection failed.</param>
        /// <returns>True when connected.</returns>
        private static bool TryConnect(out NamedPipeClientStream stream, out string error)
        {
            stream = null;
            error = null;
            var candidate = new NamedPipeClientStream(".", PIPE_NAME, PipeDirection.InOut, PipeOptions.None);
            try
            {
                candidate.Connect(CONNECT_TIMEOUT_MS);
                stream = candidate;
                return true;
            }
            catch (TimeoutException)
            {
                candidate.Dispose();
                error = "Conduit's Antigravity delivery sidecar is not running, so nothing can reach that cascade";
                return false;
            }
            catch (Exception ex)
            {
                candidate.Dispose();
                error = "Conduit's Antigravity delivery sidecar could not be reached: " + ex.GetType().Name
                    + ": " + ex.Message;
                return false;
            }
        }

        /// <summary>Writes one request line and reads one reply line, both bounded.</summary>
        /// <param name="request">Single-line JSON request.</param>
        /// <param name="replyTimeoutMs">Maximum time to wait for the reply line.</param>
        /// <param name="response">Receives the reply line.</param>
        /// <param name="error">Receives the transport failure.</param>
        /// <param name="wrote">Receives whether the request was written.</param>
        /// <returns>True when a reply line arrived.</returns>
        private static bool TryExchange(
            string request, int replyTimeoutMs, out string response, out string error, out bool wrote)
        {
            response = null;
            error = null;
            wrote = false;

            if (!TryConnect(out NamedPipeClientStream stream, out error)) return false;

            try
            {
                byte[] body = new UTF8Encoding(false).GetBytes(request + "\n");
                stream.Write(body, 0, body.Length);
                stream.Flush();
                wrote = true;

                var read = Task.Run(() => ReadLine(stream));
                if (!read.Wait(replyTimeoutMs))
                {
                    error = "the bridge did not answer within " + replyTimeoutMs + " ms";
                    return false;
                }

                response = read.Result;
                if (string.IsNullOrEmpty(response))
                {
                    error = "the bridge closed the pipe without answering";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
            finally
            {
                stream.Dispose();
            }
        }

        /// <summary>Reads one newline-terminated line under an explicit size ceiling.</summary>
        /// <param name="stream">Connected pipe.</param>
        /// <returns>The line, or null at end of stream.</returns>
        private static string ReadLine(Stream stream)
        {
            var buffer = new MemoryStream();
            var single = new byte[1];
            while (buffer.Length < MAX_REPLY_BYTES)
            {
                int count = stream.Read(single, 0, 1);
                if (count <= 0) break;
                if (single[0] == (byte)'\n')
                {
                    return Encoding.UTF8.GetString(buffer.ToArray());
                }

                buffer.WriteByte(single[0]);
            }

            return buffer.Length == 0 ? null : Encoding.UTF8.GetString(buffer.ToArray());
        }

        #endregion
    }
}
