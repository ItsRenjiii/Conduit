/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Text;
using System.Threading;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Unity Package Manager commands that synchronously wait for short editor package requests.
    /// </summary>
    internal static partial class ConduitBridge
    {
        #region Package Commands

        /// <summary>
        /// Adds a package by registry name, Git URL, tarball, or local package path (<c>package-add</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying required <c>packageNameOrUrl</c>.</param>
        /// <returns>A compact JSON package result (with post-compile report when deferred) or a Package Manager error.</returns>
        internal static string PackageAddCommand(ConduitArgs args)
        {
            string packageNameOrUrl = args.GetTrimmedString("packageNameOrUrl");
            if (string.IsNullOrWhiteSpace(packageNameOrUrl))
            {
                return "Usage: package-add <packageNameOrUrl>";
            }

            AddRequest request = Client.Add(packageNameOrUrl);
            string error = WaitForPackageRequest(request, "add package");
            if (error != null)
            {
                return error;
            }

            // Resolving a package rewrites the assembly set, so a compile and domain reload follow the
            // request completing. Withhold the response until they settle, or the caller's next command
            // queues behind work this one started and times out in a way that reads like a bridge fault.
            string added = JsonPackageInfo(request.Result);
            if (TryDeferWithReloadNote(added))
            {
                return string.Empty;
            }

            return added;
        }

        /// <summary>
        /// Lists installed Unity packages (<c>package-list</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying optional <c>offline</c> (<c>"offline"</c> or <c>"true"</c> enables offline mode).</param>
        /// <returns>A compact JSON array of package info.</returns>
        internal static string PackageListCommand(ConduitArgs args)
        {
            string offlineText = args.GetTrimmedString("offline");
            bool offline = string.Equals(offlineText, "offline", StringComparison.OrdinalIgnoreCase)
                || string.Equals(offlineText, "true", StringComparison.OrdinalIgnoreCase);
            var request = Client.List(offline, true);
            var error = WaitForPackageRequest(request, "list packages");
            if (error != null)
            {
                return error;
            }

            var builder = new StringBuilder();
            builder.Append('[');
            var index = 0;
            foreach (var packageInfo in request.Result)
            {
                if (index > 0)
                {
                    builder.Append(',');
                }

                builder.Append(JsonPackageInfo(packageInfo));
                index++;
            }

            builder.Append(']');
            return builder.ToString();
        }

        /// <summary>
        /// Removes an installed package by package name (<c>package-remove</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying required <c>packageName</c>.</param>
        /// <returns>A confirmation line (with post-compile report when deferred) or Package Manager error.</returns>
        internal static string PackageRemoveCommand(ConduitArgs args)
        {
            string packageName = args.GetTrimmedString("packageName");
            if (string.IsNullOrWhiteSpace(packageName))
            {
                return "Usage: package-remove <packageName>";
            }

            RemoveRequest request = Client.Remove(packageName);
            string error = WaitForPackageRequest(request, "remove package");
            if (error != null)
            {
                return error;
            }

            // Removing a package rewrites the assembly set, so a compile and domain reload follow it, the
            // same as package-add. Withhold the response until they settle.
            string removed = "Removed package " + packageName + ".";
            if (TryDeferWithReloadNote(removed))
            {
                return string.Empty;
            }

            return removed;
        }

        /// <summary>
        /// Searches the Unity package registry and filters results locally for the requested query (<c>package-search</c>).
        /// </summary>
        /// <param name="args">Validated command arguments carrying required <c>query</c>.</param>
        /// <returns>A compact JSON array of matching package info.</returns>
        internal static string PackageSearchCommand(ConduitArgs args)
        {
            string query = args.GetTrimmedString("query");
            if (string.IsNullOrWhiteSpace(query))
            {
                return "Usage: package-search <query>";
            }

            var request = Client.SearchAll(false);
            var error = WaitForPackageRequest(request, "search packages");
            if (error != null)
            {
                return error;
            }

            var builder = new StringBuilder();
            var count = 0;
            builder.Append('[');
            foreach (var packageInfo in request.Result)
            {
                if (packageInfo.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                    packageInfo.displayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (count > 0)
                {
                    builder.Append(',');
                }

                builder.Append(JsonPackageInfo(packageInfo));
                count++;
                if (count >= DefaultJsonResultLimit)
                {
                    break;
                }
            }

            builder.Append(']');
            return builder.ToString();
        }

        #endregion

        #region Package Helpers

        /// <summary>
        /// Waits briefly for a Package Manager request so the text bridge can return a useful result.
        /// </summary>
        /// <param name="request">The request to wait for.</param>
        /// <param name="label">The human-readable request label used in errors.</param>
        /// <returns>An error string when the request fails or times out, otherwise null.</returns>
        private static string WaitForPackageRequest(Request request, string label)
        {
            // Cap the wait so the text bridge always returns rather than blocking indefinitely on a stalled request.
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!request.IsCompleted && DateTime.UtcNow < deadline)
            {
                // Poll interval (ms): short enough to feel responsive, long enough to avoid busy-spinning the editor thread.
                Thread.Sleep(25);
            }

            if (!request.IsCompleted)
            {
                return "Timed out waiting to " + label + ".";
            }

            if (request.Status == StatusCode.Failure)
            {
                return request.Error == null ? "Package Manager failed to " + label + "." : request.Error.message;
            }

            return null;
        }

        /// <summary>
        /// Encodes Unity package metadata used by list/search/add responses.
        /// </summary>
        /// <param name="packageInfo">The package metadata returned by Package Manager.</param>
        /// <returns>A compact JSON package object.</returns>
        private static string JsonPackageInfo(UnityEditor.PackageManager.PackageInfo packageInfo)
        {
            if (packageInfo == null)
            {
                return "null";
            }

            return "{\"name\":" + JsonQuote(packageInfo.name) +
                ",\"displayName\":" + JsonQuote(packageInfo.displayName) +
                ",\"version\":" + JsonQuote(packageInfo.version) +
                ",\"source\":" + JsonQuote(packageInfo.source.ToString()) +
                ",\"resolvedPath\":" + JsonQuote(packageInfo.resolvedPath) + "}";
        }

        #endregion

    }
}
