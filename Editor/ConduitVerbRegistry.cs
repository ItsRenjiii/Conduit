/*
SPDX-License-Identifier: GPL-3.0-only
Copyright (c) 2026 ItsRenji.

Licensed under the GNU General Public License v3.0. See LICENSE.md in the Conduit package, or
https://www.gnu.org/licenses/gpl-3.0.html
*/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ItsRenji.Conduit
{
    /// <summary>
    /// Execution tier that determines which thread and durability path runs a Conduit bridge verb.
    /// </summary>
    internal enum ConduitTier
    {
        /// <summary>
        /// Runs directly on the HTTP listener thread using thread-safe captured editor state or
        /// bounded worker-thread filesystem reads, answering even while Unity's main thread is busy.
        /// </summary>
        ThreadFree,

        /// <summary>
        /// Runs on Unity's main thread from the bounded in-memory pending queue without writing an
        /// on-disk durable job record.
        /// </summary>
        Immediate,

        /// <summary>
        /// Admitted to the durable on-disk job ledger so compilation, play-mode transitions, retries,
        /// and socket response handoffs survive script domain reloads.
        /// </summary>
        Durable,
    }

    /// <summary>
    /// SDK package requirement that gates whether a verb is published and executable in the open project.
    /// </summary>
    internal enum ConduitProjectScope
    {
        /// <summary>Available in every Unity project.</summary>
        Any,

        /// <summary>Requires the base VRChat SDK package (<c>Packages/com.vrchat.base</c>).</summary>
        VrchatShared,

        /// <summary>Requires the VRChat Worlds SDK package (<c>Packages/com.vrchat.worlds</c>).</summary>
        Worlds,

        /// <summary>Requires the VRChat Avatars SDK package (<c>Packages/com.vrchat.avatars</c>).</summary>
        Avatars,
    }

    /// <summary>
    /// Semantic operation kind for a Conduit verb, replacing legacy verb-name substring heuristics.
    /// </summary>
    internal enum ConduitVerbKind
    {
        /// <summary>Pure read or diagnostic inspection that mutates no project content.</summary>
        Read,

        /// <summary>Transient editor, camera, play-mode, selection, profiler, or session control.</summary>
        Control,

        /// <summary>
        /// Creates, modifies, restores, or deletes project scripts, shaders, scenes, prefabs, materials,
        /// animators, tags, layers, metadata, or mesh geometry, and therefore carries the conventions reminder.
        /// </summary>
        Authoring,
    }

    /// <summary>
    /// Schema shape of one declarative verb parameter.
    /// </summary>
    internal enum ConduitParamKind
    {
        /// <summary>JSON string scalar.</summary>
        String,

        /// <summary>JSON floating-point or integer number scalar.</summary>
        Number,

        /// <summary>JSON integer scalar.</summary>
        Integer,

        /// <summary>JSON string restricted to a closed set of literal values.</summary>
        Enum,

        /// <summary>JSON non-empty string or explicit JSON null.</summary>
        NullableString,

        /// <summary>Non-empty JSON array of integer values.</summary>
        IntArray,

        /// <summary>JSON array of unique string values drawn from a closed enum.</summary>
        EnumArray,

        /// <summary>Atomic batch-edit array of replacement objects or a project .json file path.</summary>
        BatchEdits,

        /// <summary>Atomic batch-script array of {assetPath, content} objects or a project .json file path.</summary>
        BatchScripts,
    }

    /// <summary>
    /// Zero-allocation typed reader over a validated MCP tool <see cref="JObject"/> arguments payload.
    /// Distinguishes omitted/null arguments from explicit empty strings so clearing a field with <c>""</c>
    /// is never mistaken for an omitted parameter.
    /// </summary>
    internal readonly struct ConduitArgs
    {
        #region Static State

        /// <summary>Shared empty arguments instance used only for read-only cloning fallbacks.</summary>
        public static readonly ConduitArgs Empty = new ConduitArgs(null);

        #endregion

        #region Fields

        /// <summary>Underlying JSON arguments object, or null when no arguments were supplied.</summary>
        private readonly JObject _raw;

        #endregion

        #region Construction

        /// <summary>
        /// Wraps a JSON arguments object for typed handler consumption.
        /// </summary>
        /// <param name="raw">Validated arguments object, or null for an empty argument set.</param>
        public ConduitArgs(JObject raw)
        {
            _raw = raw;
        }

        #endregion

        #region Presence & Raw Access

        /// <summary>Number of top-level properties present on the underlying JSON object.</summary>
        public int Count => _raw == null ? 0 : _raw.Count;

        /// <summary>
        /// Returns a detached clone of the underlying arguments object, or a new empty object when none was supplied.
        /// </summary>
        /// <returns>Detached <see cref="JObject"/> copy safe for persistence or mutation.</returns>
        public JObject CloneRaw()
        {
            return _raw == null ? new JObject() : (JObject)_raw.DeepClone();
        }

        /// <summary>
        /// Reports whether the named property is present and not JSON <c>null</c>.
        /// An explicit empty string (<c>""</c>) returns <c>true</c>.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>True when the property exists and its token is not <see cref="JTokenType.Null"/>.</returns>
        public bool Has(string name)
        {
            if (_raw == null || string.IsNullOrEmpty(name)) return false;

            JToken token;
            return _raw.TryGetValue(name, out token) && token != null && token.Type != JTokenType.Null;
        }

        /// <summary>
        /// Reports whether the named property is present, not JSON <c>null</c>, and (when a string) has length greater than zero.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>True when a non-null, non-empty value was supplied.</returns>
        public bool HasNonEmpty(string name)
        {
            if (_raw == null || string.IsNullOrEmpty(name)) return false;

            JToken token;
            if (!_raw.TryGetValue(name, out token) || token == null || token.Type == JTokenType.Null)
            {
                return false;
            }

            return token.Type != JTokenType.String || ((string)token).Length > 0;
        }

        /// <summary>
        /// Reports whether the caller explicitly supplied JSON <c>null</c> for the named property.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>True when the property exists on the payload with <see cref="JTokenType.Null"/>.</returns>
        public bool IsExplicitNull(string name)
        {
            if (_raw == null || string.IsNullOrEmpty(name)) return false;

            JToken token;
            return _raw.TryGetValue(name, out token) && token != null && token.Type == JTokenType.Null;
        }

        /// <summary>
        /// Reads the raw <see cref="JToken"/> for a parameter without cloning.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>The token if present, or null when omitted.</returns>
        public JToken GetToken(string name)
        {
            if (_raw == null || string.IsNullOrEmpty(name)) return null;

            JToken token;
            return _raw.TryGetValue(name, out token) ? token : null;
        }

        #endregion

        #region String Accessors

        /// <summary>
        /// Reads an optional string parameter verbatim (preserving leading/trailing whitespace, newlines,
        /// pipes, backslashes, and explicit empty strings). Returns <paramref name="fallback"/> only when
        /// the property is omitted or JSON <c>null</c>.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="fallback">Fallback returned when omitted or null.</param>
        /// <returns>Verbatim string value or <paramref name="fallback"/>.</returns>
        public string GetString(string name, string fallback = "")
        {
            JToken token = GetToken(name);
            if (token == null || token.Type == JTokenType.Null)
            {
                return fallback;
            }

            return FormatScalarToken(token);
        }

        /// <summary>
        /// Reads an optional string parameter, returning <paramref name="fallback"/> when omitted, null,
        /// or empty (<c>""</c>).
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="fallback">Fallback returned when omitted, null, or empty.</param>
        /// <returns>Supplied non-empty string or <paramref name="fallback"/>.</returns>
        public string GetNonEmptyString(string name, string fallback = "")
        {
            if (!HasNonEmpty(name))
            {
                return fallback;
            }

            return GetString(name, fallback);
        }

        /// <summary>
        /// Reads an optional string parameter with leading and trailing whitespace trimmed.
        /// Returns <paramref name="fallback"/> when omitted or JSON <c>null</c>.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="fallback">Fallback returned when omitted or null.</param>
        /// <returns>Trimmed string value or <paramref name="fallback"/>.</returns>
        public string GetTrimmedString(string name, string fallback = "")
        {
            if (!Has(name))
            {
                return fallback;
            }

            return GetString(name, string.Empty).Trim();
        }

        /// <summary>
        /// Reads a required string parameter verbatim, allowing an explicit empty string (<c>""</c>) when
        /// the parameter schema permits empty text. Throws when omitted or JSON <c>null</c>.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>Verbatim string value.</returns>
        public string GetRequiredString(string name)
        {
            if (!Has(name))
            {
                throw new InvalidOperationException("missing required argument: " + name);
            }

            return GetString(name, string.Empty);
        }

        /// <summary>
        /// Reads a required non-empty string parameter. Throws when omitted, JSON <c>null</c>, or empty (<c>""</c>).
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>Non-empty string value.</returns>
        public string GetRequiredNonEmptyString(string name)
        {
            if (!HasNonEmpty(name))
            {
                throw new InvalidOperationException("missing required argument: " + name);
            }

            return GetString(name, string.Empty);
        }

        #endregion

        #region Numeric & Boolean Accessors

        /// <summary>
        /// Attempts to read an optional integer parameter. Throws when a non-empty value is supplied that
        /// is not a valid 32-bit integer.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="value">Receives the parsed integer when present.</param>
        /// <returns>True when a non-empty integer was supplied; false when omitted, null, or empty string.</returns>
        public bool TryGetInt(string name, out int value)
        {
            value = 0;
            if (!HasNonEmpty(name))
            {
                return false;
            }

            JToken token = GetToken(name);
            if (token.Type == JTokenType.Integer)
            {
                long rawLong = (long)token;
                if (rawLong < int.MinValue || rawLong > int.MaxValue)
                {
                    throw new InvalidOperationException("integer argument '" + name + "' is out of Int32 range: " + rawLong);
                }

                value = (int)rawLong;
                return true;
            }

            if (token.Type == JTokenType.Float)
            {
                double rawDouble = (double)token;
                if (double.IsNaN(rawDouble) || double.IsInfinity(rawDouble)
                    || Math.Floor(rawDouble) != rawDouble
                    || rawDouble < int.MinValue || rawDouble > int.MaxValue)
                {
                    throw new InvalidOperationException("argument '" + name + "' must be an integer, got: " + rawDouble.ToString(CultureInfo.InvariantCulture));
                }

                value = (int)rawDouble;
                return true;
            }

            string text = FormatScalarToken(token).Trim();
            int parsed;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                throw new InvalidOperationException("argument '" + name + "' must be an integer, got: " + text);
            }

            value = parsed;
            return true;
        }

        /// <summary>
        /// Reads an optional integer parameter, returning <paramref name="fallback"/> when omitted.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="fallback">Default value when omitted.</param>
        /// <returns>Parsed integer or <paramref name="fallback"/>.</returns>
        public int GetInt(string name, int fallback)
        {
            int parsed;
            return TryGetInt(name, out parsed) ? parsed : fallback;
        }

        /// <summary>
        /// Reads a required integer parameter, throwing when omitted or non-integral.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>Parsed integer value.</returns>
        public int GetRequiredInt(string name)
        {
            int parsed;
            if (!TryGetInt(name, out parsed))
            {
                throw new InvalidOperationException("missing required argument: " + name);
            }

            return parsed;
        }

        /// <summary>
        /// Reads a positive integer bounded by <paramref name="max"/>, returning <paramref name="fallback"/>
        /// (also bounded by <paramref name="max"/>) when omitted or below 1.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="fallback">Fallback value when omitted or below 1.</param>
        /// <param name="max">Upper bound applied to the returned value.</param>
        /// <returns>Bounded positive integer.</returns>
        public int GetPositiveInt(string name, int fallback, int max = int.MaxValue)
        {
            int parsed;
            if (!TryGetInt(name, out parsed) || parsed < 1)
            {
                return Math.Min(fallback, max);
            }

            return Math.Min(parsed, max);
        }

        /// <summary>
        /// Attempts to read an optional single-precision float parameter. Throws when a non-empty value is
        /// supplied that cannot be parsed as a finite float.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="value">Receives the parsed float when present.</param>
        /// <returns>True when present; false when omitted, null, or empty string.</returns>
        public bool TryGetFloat(string name, out float value)
        {
            value = 0f;
            if (!HasNonEmpty(name))
            {
                return false;
            }

            JToken token = GetToken(name);
            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
            {
                double rawDouble = (double)token;
                if (double.IsNaN(rawDouble) || double.IsInfinity(rawDouble)
                    || rawDouble < -float.MaxValue || rawDouble > float.MaxValue)
                {
                    throw new InvalidOperationException("argument '" + name + "' must be a finite number.");
                }

                value = (float)rawDouble;
                return true;
            }

            string text = FormatScalarToken(token).Trim();
            float parsed;
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                || float.IsNaN(parsed) || float.IsInfinity(parsed))
            {
                throw new InvalidOperationException("argument '" + name + "' must be a number, got: " + text);
            }

            value = parsed;
            return true;
        }

        /// <summary>
        /// Reads an optional float parameter, returning <paramref name="fallback"/> when omitted.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="fallback">Default value when omitted.</param>
        /// <returns>Parsed float or <paramref name="fallback"/>.</returns>
        public float GetFloat(string name, float fallback)
        {
            float parsed;
            return TryGetFloat(name, out parsed) ? parsed : fallback;
        }

        /// <summary>
        /// Reads a required float parameter, throwing when omitted or non-numeric.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>Parsed float value.</returns>
        public float GetRequiredFloat(string name)
        {
            float parsed;
            if (!TryGetFloat(name, out parsed))
            {
                throw new InvalidOperationException("missing required argument: " + name);
            }

            return parsed;
        }

        /// <summary>
        /// Attempts to read an optional double-precision parameter. Throws when a non-empty value is
        /// supplied that cannot be parsed as a finite double.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="value">Receives the parsed double when present.</param>
        /// <returns>True when present; false when omitted, null, or empty string.</returns>
        public bool TryGetDouble(string name, out double value)
        {
            value = 0.0;
            if (!HasNonEmpty(name))
            {
                return false;
            }

            JToken token = GetToken(name);
            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
            {
                double rawDouble = (double)token;
                if (double.IsNaN(rawDouble) || double.IsInfinity(rawDouble))
                {
                    throw new InvalidOperationException("argument '" + name + "' must be a finite number.");
                }

                value = rawDouble;
                return true;
            }

            string text = FormatScalarToken(token).Trim();
            double parsed;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                || double.IsNaN(parsed) || double.IsInfinity(parsed))
            {
                throw new InvalidOperationException("argument '" + name + "' must be a number, got: " + text);
            }

            value = parsed;
            return true;
        }

        /// <summary>
        /// Reads an optional double parameter, returning <paramref name="fallback"/> when omitted.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="fallback">Default value when omitted.</param>
        /// <returns>Parsed double or <paramref name="fallback"/>.</returns>
        public double GetDouble(string name, double fallback)
        {
            double parsed;
            return TryGetDouble(name, out parsed) ? parsed : fallback;
        }

        /// <summary>
        /// Reads an optional boolean parameter from a JSON boolean or <c>"true"</c>/<c>"false"</c>/<c>"1"</c>/<c>"0"</c> string.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="fallback">Default value when omitted.</param>
        /// <returns>Parsed boolean or <paramref name="fallback"/>.</returns>
        public bool GetBool(string name, bool fallback = false)
        {
            if (!HasNonEmpty(name))
            {
                return fallback;
            }

            JToken token = GetToken(name);
            if (token.Type == JTokenType.Boolean)
            {
                return (bool)token;
            }

            string text = FormatScalarToken(token).Trim();
            if (string.Equals(text, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "1", StringComparison.Ordinal))
            {
                return true;
            }

            if (string.Equals(text, "false", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "0", StringComparison.Ordinal))
            {
                return false;
            }

            throw new InvalidOperationException("argument '" + name + "' must be true or false, got: " + text);
        }

        /// <summary>
        /// Checks whether an optional confirmation parameter was supplied as <c>"confirm"</c>, <c>"true"</c>, or boolean <c>true</c>.
        /// </summary>
        /// <param name="name">Confirmation parameter name (defaults to <c>"confirm"</c>).</param>
        /// <returns>True when the caller confirmed the destructive operation.</returns>
        public bool HasConfirm(string name = "confirm")
        {
            if (!HasNonEmpty(name))
            {
                return false;
            }

            JToken token = GetToken(name);
            if (token.Type == JTokenType.Boolean)
            {
                return (bool)token;
            }

            string text = FormatScalarToken(token).Trim();
            return string.Equals(text, "confirm", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        #region Collection & JSON Payload Accessors

        /// <summary>
        /// Reads a <see cref="JArray"/> parameter directly, or null when omitted or not an array.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>The <see cref="JArray"/> token, or null.</returns>
        public JArray GetArray(string name)
        {
            return GetToken(name) as JArray;
        }

        /// <summary>
        /// Reads a JSON array of 32-bit integers. Throws when an element is not an integer.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>Integer array, or an empty array when omitted.</returns>
        public int[] GetIntArray(string name)
        {
            JArray array = GetArray(name);
            if (array == null || array.Count == 0)
            {
                return Array.Empty<int>();
            }

            int[] result = new int[array.Count];
            for (int i = 0; i < array.Count; i++)
            {
                JToken item = array[i];
                if (item != null && item.Type == JTokenType.Integer)
                {
                    result[i] = (int)(long)item;
                    continue;
                }

                int parsed;
                if (item != null && int.TryParse(FormatScalarToken(item).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                {
                    result[i] = parsed;
                    continue;
                }

                throw new InvalidOperationException("element " + i + " of '" + name + "' must be an integer.");
            }

            return result;
        }

        /// <summary>
        /// Reads a JSON array of strings.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <returns>String array, or an empty array when omitted.</returns>
        public string[] GetStringArray(string name)
        {
            JArray array = GetArray(name);
            if (array == null || array.Count == 0)
            {
                return Array.Empty<string>();
            }

            string[] result = new string[array.Count];
            for (int i = 0; i < array.Count; i++)
            {
                JToken item = array[i];
                if (item == null || item.Type == JTokenType.Null)
                {
                    throw new InvalidOperationException("element " + i + " of '" + name + "' cannot be null.");
                }

                result[i] = FormatScalarToken(item);
            }

            return result;
        }

        /// <summary>
        /// Parses an optional JSON-object string parameter (such as <c>optionsJson</c>, <c>settingsJson</c>,
        /// <c>worldJson</c>, or <c>json</c>). When omitted or blank, succeeds with <paramref name="parsed"/>
        /// set to null so the caller can distinguish an omitted optional payload from an invalid one.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="parsed">Receives the parsed <see cref="JObject"/>, or null when omitted/blank.</param>
        /// <param name="error">Receives a descriptive parse/shape refusal when returning false.</param>
        /// <returns>True when omitted or parsed as a JSON object; false when malformed or not an object.</returns>
        public bool TryGetJsonObject(string name, out JObject parsed, out string error)
        {
            parsed = null;
            error = null;

            JToken token = GetToken(name);
            if (token == null || token.Type == JTokenType.Null)
            {
                return true;
            }

            if (token.Type == JTokenType.Object)
            {
                parsed = (JObject)token;
                return true;
            }

            string rawText = FormatScalarToken(token).Trim();
            if (rawText.Length == 0)
            {
                return true;
            }

            JToken decoded;
            try
            {
                decoded = JToken.Parse(rawText);
            }
            catch (JsonException ex)
            {
                error = name + " is not valid JSON: " + ex.Message;
                return false;
            }

            if (decoded.Type != JTokenType.Object)
            {
                error = name + " must be a JSON object.";
                return false;
            }

            parsed = (JObject)decoded;
            return true;
        }

        #endregion

        #region Helpers

        /// <summary>
        /// Formats a JSON token into invariant scalar text without surrounding quotes.
        /// </summary>
        /// <param name="token">Token to format.</param>
        /// <returns>String representation.</returns>
        private static string FormatScalarToken(JToken token)
        {
            if (token.Type == JTokenType.String) return (string)token;
            if (token.Type == JTokenType.Boolean) return (bool)token ? "true" : "false";
            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
            {
                return ((JValue)token).ToString(CultureInfo.InvariantCulture);
            }

            return token.ToString(Formatting.None);
        }

        #endregion
    }

    /// <summary>
    /// Declarative parameter metadata for a <see cref="ConduitVerb"/>, generating both its exact
    /// MCP JSON Schema property and its pipe-free human signature token.
    /// </summary>
    internal sealed class ConduitParam
    {
        #region Constants

        private const string BATCH_EDITS_DESCRIPTION =
            "SEND THIS ARRAY ITSELF, EACH ITEM EXACTLY THE FIELDS OF AN EDIT CALL. A JSON PARSE ERROR MEANS " +
            "YOUR ESCAPING IS WRONG: FIX IT AND RESEND THE SAME BATCH HERE. NEVER WORK AROUND THIS TOOL WITH " +
            "A SCRIPT OR A SHELL EDIT. Exact-string replacements applied atomically across any number of files; " +
            "this tool has no size limit. A string instead is the project path of a .json file holding the array, " +
            "for a batch larger than your harness lets one tool call carry, so it still goes through in ONE call " +
            "instead of several batches: WRITE THAT FILE BY HAND WITH YOUR OWN FILE TOOL, NEVER GENERATE IT WITH A SCRIPT.";

        private const string BATCH_SCRIPTS_DESCRIPTION =
            "SEND THIS ARRAY ITSELF, EACH ITEM CARRYING assetPath AND content FOR ONE C# SCRIPT TO CREATE OR OVERWRITE. " +
            "A JSON PARSE ERROR MEANS YOUR ESCAPING IS WRONG: FIX IT AND RESEND THE SAME BATCH HERE. NEVER WORK AROUND " +
            "THIS TOOL WITH A FILESYSTEM WRITE OR SHELL REDIRECT. Writes any number of .cs files atomically in ONE call " +
            "with ONE compile and full .conduit/history protection. A string instead is the project path of a .json file " +
            "holding the array, for a batch larger than your harness lets one tool call carry.";

        #endregion

        #region Properties

        /// <summary>Published JSON property name.</summary>
        public string Name { get; }

        /// <summary>Parameter schema category.</summary>
        public ConduitParamKind Kind { get; }

        /// <summary>True when this parameter appears in the tool's top-level <c>required</c> list.</summary>
        public bool Required { get; }

        /// <summary>Optional default value hint surfaced in description and signature (e.g. <c>"12"</c>).</summary>
        public string DefaultHint { get; }

        /// <summary>Explicit description override, or null to use the standard derived description.</summary>
        public string CustomDescription { get; }

        /// <summary>Minimum string length constraint, or 0 when unconstrained.</summary>
        public int MinLength { get; }

        /// <summary>Minimum array item count constraint, or 0 when unconstrained.</summary>
        public int MinItems { get; }

        /// <summary>Allowed literal values for <see cref="ConduitParamKind.Enum"/> and <see cref="ConduitParamKind.EnumArray"/>.</summary>
        public string[] EnumValues { get; }

        #endregion

        #region Construction & Factories

        private ConduitParam(
            string name,
            ConduitParamKind kind,
            bool required,
            string defaultHint,
            string customDescription,
            int minLength,
            int minItems,
            string[] enumValues)
        {
            Name = name;
            Kind = kind;
            Required = required;
            DefaultHint = defaultHint;
            CustomDescription = customDescription;
            MinLength = minLength;
            MinItems = minItems;
            EnumValues = enumValues;
        }

        /// <summary>Declares a string parameter (<c>"type": "string"</c>).</summary>
        /// <param name="name">Property name.</param>
        /// <param name="required">Whether required.</param>
        /// <param name="defaultHint">Optional default hint.</param>
        /// <param name="customDescription">Optional custom description.</param>
        /// <param name="minLength">Optional minimum string length.</param>
        /// <returns>Declarative parameter descriptor.</returns>
        public static ConduitParam String(
            string name,
            bool required,
            string defaultHint = null,
            string customDescription = null,
            int minLength = 0)
        {
            return new ConduitParam(name, ConduitParamKind.String, required, defaultHint, customDescription, minLength, 0, null);
        }

        /// <summary>Declares a numeric parameter (<c>"type": "number"</c>).</summary>
        /// <param name="name">Property name.</param>
        /// <param name="required">Whether required.</param>
        /// <param name="defaultHint">Optional default hint.</param>
        /// <param name="customDescription">Optional custom description.</param>
        /// <returns>Declarative parameter descriptor.</returns>
        public static ConduitParam Number(
            string name,
            bool required,
            string defaultHint = null,
            string customDescription = null)
        {
            return new ConduitParam(name, ConduitParamKind.Number, required, defaultHint, customDescription, 0, 0, null);
        }

        /// <summary>Declares an integer parameter (<c>"type": "integer"</c>).</summary>
        /// <param name="name">Property name.</param>
        /// <param name="required">Whether required.</param>
        /// <param name="defaultHint">Optional default hint.</param>
        /// <param name="customDescription">Optional custom description.</param>
        /// <returns>Declarative parameter descriptor.</returns>
        public static ConduitParam Integer(
            string name,
            bool required,
            string defaultHint = null,
            string customDescription = null)
        {
            return new ConduitParam(name, ConduitParamKind.Integer, required, defaultHint, customDescription, 0, 0, null);
        }

        /// <summary>Declares a closed string enum parameter (<c>"type": "string", "enum": [...]</c>).</summary>
        /// <param name="name">Property name.</param>
        /// <param name="values">Closed set of accepted string values.</param>
        /// <param name="required">Whether required.</param>
        /// <param name="customDescription">Optional custom description override.</param>
        /// <returns>Declarative parameter descriptor.</returns>
        public static ConduitParam Enum(
            string name,
            string[] values,
            bool required,
            string customDescription = null)
        {
            return new ConduitParam(name, ConduitParamKind.Enum, required, null, customDescription, 0, 0, values);
        }

        /// <summary>Declares a non-empty string or explicit JSON null parameter (<c>listenerComponent</c>).</summary>
        /// <param name="name">Property name.</param>
        /// <param name="required">Whether required.</param>
        /// <param name="description">Published property description.</param>
        /// <returns>Declarative parameter descriptor.</returns>
        public static ConduitParam NullableString(string name, bool required, string description)
        {
            return new ConduitParam(name, ConduitParamKind.NullableString, required, null, description, 1, 0, null);
        }

        /// <summary>Declares a non-empty integer array parameter (<c>entry.entries</c>).</summary>
        /// <param name="name">Property name.</param>
        /// <param name="required">Whether required.</param>
        /// <param name="minItems">Minimum item count.</param>
        /// <param name="description">Published property description.</param>
        /// <returns>Declarative parameter descriptor.</returns>
        public static ConduitParam IntArray(string name, bool required, int minItems, string description)
        {
            return new ConduitParam(name, ConduitParamKind.IntArray, required, null, description, 0, minItems, null);
        }

        /// <summary>Declares a unique array of closed-enum string modifiers (<c>editor-window-key.modifiers</c>).</summary>
        /// <param name="name">Property name.</param>
        /// <param name="values">Allowed modifier names.</param>
        /// <param name="required">Whether required.</param>
        /// <param name="description">Published property description.</param>
        /// <returns>Declarative parameter descriptor.</returns>
        public static ConduitParam EnumArray(string name, string[] values, bool required, string description)
        {
            return new ConduitParam(name, ConduitParamKind.EnumArray, required, null, description, 0, 0, values);
        }

        /// <summary>Declares the atomic batch-edit <c>edits</c> parameter (<c>udon-batch-edit</c> / <c>shader-batch-edit</c>).</summary>
        /// <param name="name">Property name.</param>
        /// <param name="required">Whether required.</param>
        /// <returns>Declarative parameter descriptor.</returns>
        public static ConduitParam BatchEdits(string name, bool required)
        {
            return new ConduitParam(name, ConduitParamKind.BatchEdits, required, null, BATCH_EDITS_DESCRIPTION, 0, 1, null);
        }

        /// <summary>Declares the atomic batch-script <c>files</c> parameter (<c>script-update-or-create-batch</c>).</summary>
        /// <param name="name">Property name.</param>
        /// <param name="required">Whether required.</param>
        /// <returns>Declarative parameter descriptor.</returns>
        public static ConduitParam BatchScripts(string name, bool required)
        {
            return new ConduitParam(name, ConduitParamKind.BatchScripts, required, null, BATCH_SCRIPTS_DESCRIPTION, 0, 1, null);
        }

        #endregion

        #region Schema & Signature Rendering

        /// <summary>
        /// Builds a fresh <see cref="JObject"/> representing this parameter's JSON Schema entry.
        /// </summary>
        /// <returns>JSON Schema property definition.</returns>
        public JObject BuildPropertySchema()
        {
            switch (Kind)
            {
                case ConduitParamKind.Enum:
                    return new JObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JArray(EnumValues),
                        ["description"] = CustomDescription ?? ("one of: " + string.Join(", ", EnumValues)),
                    };

                case ConduitParamKind.NullableString:
                    return new JObject
                    {
                        ["anyOf"] = new JArray
                        {
                            new JObject { ["type"] = "string", ["minLength"] = MinLength },
                            new JObject { ["type"] = "null" },
                        },
                        ["description"] = CustomDescription ?? Name,
                    };

                case ConduitParamKind.IntArray:
                    return new JObject
                    {
                        ["type"] = "array",
                        ["items"] = new JObject { ["type"] = "integer" },
                        ["minItems"] = MinItems,
                        ["description"] = CustomDescription ?? Name,
                    };

                case ConduitParamKind.EnumArray:
                    return new JObject
                    {
                        ["type"] = "array",
                        ["items"] = new JObject
                        {
                            ["type"] = "string",
                            ["enum"] = new JArray(EnumValues),
                        },
                        ["uniqueItems"] = true,
                        ["description"] = CustomDescription ?? Name,
                    };

                case ConduitParamKind.BatchEdits:
                    JObject editArray = new JObject
                    {
                        ["type"] = "array",
                        ["minItems"] = 1,
                        ["items"] = new JObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JObject
                            {
                                ["file_path"] = new JObject
                                {
                                    ["type"] = "string",
                                    ["minLength"] = 1,
                                    ["description"] = "Asset path of the file to edit, read this session and unchanged since.",
                                },
                                ["old_string"] = new JObject
                                {
                                    ["type"] = "string",
                                    ["minLength"] = 1,
                                    ["description"] = "Exact text to find, matched byte for byte apart from line-ending flavour.",
                                },
                                ["new_string"] = new JObject
                                {
                                    ["type"] = "string",
                                    ["description"] = "Replacement text. Empty deletes the matched text.",
                                },
                                ["replace_all"] = new JObject
                                {
                                    ["type"] = "boolean",
                                    ["description"] = "Replace every occurrence instead of requiring exactly one.",
                                },
                            },
                            ["required"] = new JArray { "file_path", "old_string", "new_string" },
                            ["additionalProperties"] = false,
                        },
                    };
                    return new JObject
                    {
                        ["description"] = CustomDescription,
                        ["anyOf"] = new JArray
                        {
                            editArray,
                            new JObject { ["type"] = "string", ["minLength"] = 1 },
                        },
                    };

                case ConduitParamKind.BatchScripts:
                    JObject fileArray = new JObject
                    {
                        ["type"] = "array",
                        ["minItems"] = 1,
                        ["items"] = new JObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JObject
                            {
                                ["assetPath"] = new JObject
                                {
                                    ["type"] = "string",
                                    ["minLength"] = 1,
                                    ["description"] = "Writable project path ending in .cs (Assets/... or a project-local embedded Packages/<id>/...).",
                                },
                                ["content"] = new JObject
                                {
                                    ["type"] = "string",
                                    ["minLength"] = 1,
                                    ["description"] = "Complete C# source text to write verbatim.",
                                },
                            },
                            ["required"] = new JArray { "assetPath", "content" },
                            ["additionalProperties"] = false,
                        },
                    };
                    return new JObject
                    {
                        ["description"] = CustomDescription,
                        ["anyOf"] = new JArray
                        {
                            fileArray,
                            new JObject { ["type"] = "string", ["minLength"] = 1 },
                        },
                    };

                default:
                    string jsonType = Kind == ConduitParamKind.Integer
                        ? "integer"
                        : (Kind == ConduitParamKind.Number ? "number" : "string");

                    string description = CustomDescription;
                    if (description == null)
                    {
                        description = Required ? Name : "(optional) " + Name;
                        if (!string.IsNullOrEmpty(DefaultHint))
                        {
                            description += ", default " + DefaultHint;
                        }
                    }

                    JObject prop = new JObject
                    {
                        ["type"] = jsonType,
                    };
                    if (MinLength > 0)
                    {
                        prop["minLength"] = MinLength;
                    }

                    prop["description"] = description;
                    return prop;
            }
        }

        /// <summary>
        /// Formats this parameter as a clean pipe-free human signature token (e.g. <c>&lt;target&gt;</c>,
        /// <c>[maxDepth=12]</c>, or <c>[report:full|summary]</c>) from which its exact property name derives.
        /// </summary>
        /// <returns>Human-readable signature placeholder.</returns>
        public string FormatSignatureToken()
        {
            char open = Required ? '<' : '[';
            char close = Required ? '>' : ']';

            switch (Kind)
            {
                case ConduitParamKind.Enum:
                    return open + Name + ":" + string.Join("|", EnumValues) + close;

                case ConduitParamKind.NullableString:
                    return open + Name + "|null" + close;

                case ConduitParamKind.IntArray:
                    return open + Name + "..." + close;

                case ConduitParamKind.EnumArray:
                    return open + Name + ":" + string.Join("|", EnumValues) + "..." + close;

                default:
                    if (!Required && !string.IsNullOrEmpty(DefaultHint))
                    {
                        return "[" + Name + "=" + DefaultHint + "]";
                    }

                    return open + Name + close;
            }
        }

        #endregion
    }

    /// <summary>
    /// Declarative descriptor for one canonical Conduit bridge verb, uniting its name, execution tier,
    /// VRChat SDK scope, Read/Control/Authoring classification, JSON Schema, and compiled C# delegate.
    /// </summary>
    internal sealed class ConduitVerb
    {
        #region Properties

        /// <summary>Canonical hyphenated bridge verb name.</summary>
        public string Name { get; }

        /// <summary>Execution tier (ThreadFree, Immediate, or Durable).</summary>
        public ConduitTier Tier { get; }

        /// <summary>VRChat SDK package scope required to publish and execute this verb.</summary>
        public ConduitProjectScope Scope { get; }

        /// <summary>Semantic operation kind (Read, Control, or Authoring).</summary>
        public ConduitVerbKind Kind { get; }

        /// <summary>True when this verb creates, modifies, restores, or deletes authored project content.</summary>
        public bool IsAuthoring => Kind == ConduitVerbKind.Authoring;

        /// <summary>Ordered declarative parameter list.</summary>
        public ConduitParam[] Params { get; }

        /// <summary>Optional schema post-processor for cross-property rules (such as <c>udon-exposure</c>).</summary>
        public Action<JObject> SchemaFinalizer { get; }

        /// <summary>Compiled C# delegate that executes this verb with typed <see cref="ConduitArgs"/>.</summary>
        public Func<ConduitArgs, string> Handler { get; private set; }

        #endregion

        #region Construction

        /// <summary>
        /// Initializes a declarative Conduit verb entry.
        /// </summary>
        /// <param name="name">Canonical verb name.</param>
        /// <param name="tier">Execution tier.</param>
        /// <param name="scope">Required project SDK scope.</param>
        /// <param name="kind">Read, Control, or Authoring classification.</param>
        /// <param name="parameters">Ordered parameter descriptors.</param>
        /// <param name="handler">Compiled execution delegate.</param>
        /// <param name="schemaFinalizer">Optional top-level JSON Schema rule hook.</param>
        public ConduitVerb(
            string name,
            ConduitTier tier,
            ConduitProjectScope scope,
            ConduitVerbKind kind,
            ConduitParam[] parameters,
            Func<ConduitArgs, string> handler,
            Action<JObject> schemaFinalizer = null)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("Verb name cannot be empty.", nameof(name));
            if (handler == null) throw new ArgumentNullException(nameof(handler));

            Name = name;
            Tier = tier;
            Scope = scope;
            Kind = kind;
            Params = parameters ?? Array.Empty<ConduitParam>();
            Handler = handler;
            SchemaFinalizer = schemaFinalizer;
        }

        #endregion

        #region Handler Binding & Scope Checks

        /// <summary>
        /// Replaces the compiled execution delegate for this verb during incremental batch migration.
        /// </summary>
        /// <param name="handler">Non-null static handler delegate.</param>
        public void BindHandler(Func<ConduitArgs, string> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            Handler = handler;
        }

        /// <summary>
        /// Reports whether the currently open Unity project satisfies this verb's VRChat SDK scope.
        /// </summary>
        /// <returns>True when the verb should be published and executable in this project.</returns>
        public bool IsAvailableInCurrentProject()
        {
            switch (Scope)
            {
                case ConduitProjectScope.Worlds:
                    return ConduitBridge.IsWorldsProject;

                case ConduitProjectScope.Avatars:
                    return ConduitBridge.IsAvatarsProject;

                case ConduitProjectScope.VrchatShared:
                    return ConduitBridge.IsVrchatProject;

                default:
                    return true;
            }
        }

        /// <summary>
        /// Builds the refusal message returned if this verb is invoked in a project lacking its required SDK.
        /// </summary>
        /// <returns>Refusal message, or null when the verb is supported in the open project.</returns>
        public string ProjectScopeRefusalOrNull()
        {
            if (IsAvailableInCurrentProject()) return null;

            switch (Scope)
            {
                case ConduitProjectScope.Worlds:
                    return Name + " requires a VRChat Worlds project (Packages/com.vrchat.worlds not found). Detected: "
                        + ConduitBridge.ProjectKindLabel() + ".";

                case ConduitProjectScope.Avatars:
                    return Name + " requires a VRChat Avatars project (Packages/com.vrchat.avatars not found). Detected: "
                        + ConduitBridge.ProjectKindLabel() + ".";

                case ConduitProjectScope.VrchatShared:
                    return Name + " requires a VRChat SDK project (Packages/com.vrchat.base not found). Detected: "
                        + ConduitBridge.ProjectKindLabel() + ".";

                default:
                    return null;
            }
        }

        #endregion

        #region Schema & Discovery Formatting

        /// <summary>
        /// Formats the pipe-free argument specification string (without the leading verb name).
        /// </summary>
        /// <returns>Space-separated argument tokens, or an empty string when the verb takes no arguments.</returns>
        public string FormatArgsSpec()
        {
            if (Params.Length == 0) return string.Empty;

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Params.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(Params[i].FormatSignatureToken());
            }

            return sb.ToString();
        }

        /// <summary>
        /// Formats the full human-readable signature (<c>verb &lt;arg1&gt; [arg2]</c>).
        /// </summary>
        /// <returns>Full signature line.</returns>
        public string FormatSignature()
        {
            string args = FormatArgsSpec();
            return args.Length == 0 ? Name : Name + " " + args;
        }

        /// <summary>
        /// Builds a fresh MCP <c>inputSchema</c> <see cref="JObject"/> for this verb.
        /// </summary>
        /// <returns>Closed JSON Schema object matching the verb's parameters.</returns>
        public JObject BuildInputSchema()
        {
            JObject properties = new JObject();
            JArray required = new JArray();

            for (int i = 0; i < Params.Length; i++)
            {
                ConduitParam param = Params[i];
                properties[param.Name] = param.BuildPropertySchema();
                if (param.Required)
                {
                    required.Add(param.Name);
                }
            }

            JObject schema = new JObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = required,
                ["additionalProperties"] = false,
            };

            if (SchemaFinalizer != null)
            {
                SchemaFinalizer(schema);
            }

            return schema;
        }

        /// <summary>
        /// Builds the complete MCP <c>tools/list</c> definition object for this verb.
        /// </summary>
        /// <param name="note">Optional per-verb guidance note.</param>
        /// <returns>MCP tool definition object.</returns>
        public JObject BuildToolDefinition(string note)
        {
            string argsSpec = FormatArgsSpec();
            string baseText = "Unity editor bridge command \"" + Name + "\". " +
                (argsSpec.Length > 0 ? "Signature: " + Name + " " + argsSpec : "Takes no arguments.");
            string description = !string.IsNullOrEmpty(note) ? baseText + " NOTE: " + note : baseText;

            return new JObject
            {
                ["name"] = Name,
                ["description"] = description,
                ["inputSchema"] = BuildInputSchema(),
            };
        }

        #endregion
    }

    /// <summary>
    /// Central O(1) declarative verb registry for Conduit. Owns all canonical bridge verb descriptors,
    /// schema generation, execution tier lookup, project-scope filtering, and Read/Control/Authoring metadata.
    /// </summary>
    internal static partial class ConduitVerbRegistry
    {
        #region Constants & Static State

        /// <summary>Shared zero-element parameter array for parameterless verbs.</summary>
        private static readonly ConduitParam[] EmptyParams = Array.Empty<ConduitParam>();

        /// <summary>Sanitizer matching the identifier rules used by catalogue signature checks.</summary>
        private static readonly Regex NonArgumentNamePattern = new Regex(@"[^A-Za-z0-9_]+", RegexOptions.Compiled);

        /// <summary>All compiled canonical bridge verbs in deterministic publication order.</summary>
        private static readonly List<ConduitVerb> _allVerbs;

        /// <summary>Case-insensitive lookup map from canonical verb name to descriptor.</summary>
        private static readonly Dictionary<string, ConduitVerb> _verbsByName;

        #endregion

        #region Initialization

        /// <summary>
        /// Populates the canonical Conduit bridge verb table declared in ConduitVerbRegistry.Catalog.cs.
        /// </summary>
        /// <param name="verbs">Target verb list to populate in registration order.</param>
        static partial void PopulateRegisteredVerbs(List<ConduitVerb> verbs);

        /// <summary>
        /// Builds and indexes the declarative verb table once per script domain load.
        /// </summary>
        static ConduitVerbRegistry()
        {
            _allVerbs = new List<ConduitVerb>(320);
            PopulateRegisteredVerbs(_allVerbs);
            _verbsByName = new Dictionary<string, ConduitVerb>(_allVerbs.Count, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < _allVerbs.Count; i++)
            {
                ConduitVerb verb = _allVerbs[i];
                if (_verbsByName.ContainsKey(verb.Name))
                {
                    throw new InvalidOperationException("Duplicate ConduitVerb registration: " + verb.Name);
                }

                _verbsByName[verb.Name] = verb;
            }
        }

        #endregion

        #region Lookup & Enumeration

        /// <summary>All compiled canonical bridge verbs in registration order (unfiltered by project kind).</summary>
        public static IReadOnlyList<ConduitVerb> AllVerbs => _allVerbs;

        /// <summary>
        /// Looks up a registered canonical verb by name (case-insensitive).
        /// </summary>
        /// <param name="verbName">Verb name to resolve.</param>
        /// <param name="verb">Receives the descriptor when found.</param>
        /// <returns>True when the verb is registered.</returns>
        public static bool TryGetVerb(string verbName, out ConduitVerb verb)
        {
            if (string.IsNullOrEmpty(verbName))
            {
                verb = null;
                return false;
            }

            return _verbsByName.TryGetValue(verbName, out verb);
        }

        /// <summary>
        /// Returns all verbs supported by the currently open Unity project, in canonical publication order.
        /// </summary>
        /// <returns>Filtered list of project-available verbs.</returns>
        public static List<ConduitVerb> EffectiveVerbs()
        {
            List<ConduitVerb> available = new List<ConduitVerb>(_allVerbs.Count);
            for (int i = 0; i < _allVerbs.Count; i++)
            {
                ConduitVerb verb = _allVerbs[i];
                if (verb.IsAvailableInCurrentProject())
                {
                    available.Add(verb);
                }
            }

            return available;
        }

        /// <summary>
        /// Resolves a verb's execution tier, defaulting unknown names to <see cref="ConduitTier.Durable"/>
        /// so unrecognized calls fail closed through normal validation and refusal paths.
        /// </summary>
        /// <param name="verbName">Verb name to classify.</param>
        /// <returns>Declared <see cref="ConduitTier"/>.</returns>
        public static ConduitTier GetTier(string verbName)
        {
            ConduitVerb verb;
            return TryGetVerb(verbName, out verb) ? verb.Tier : ConduitTier.Durable;
        }

        /// <summary>
        /// Reports whether the named verb is classified as <see cref="ConduitVerbKind.Authoring"/>.
        /// </summary>
        /// <param name="verbName">Verb name to check.</param>
        /// <returns>True only for genuine content-authoring verbs.</returns>
        public static bool IsAuthoring(string verbName)
        {
            ConduitVerb verb;
            return TryGetVerb(verbName, out verb) && verb.IsAuthoring;
        }

        /// <summary>
        /// Sanitizes a signature token into a canonical JSON property name.
        /// </summary>
        /// <param name="raw">Raw token text.</param>
        /// <param name="fallback">Fallback name when nothing remains after sanitization.</param>
        /// <returns>Sanitized identifier.</returns>
        public static string SanitizeArgumentName(string raw, string fallback)
        {
            string sanitized = NonArgumentNamePattern.Replace((raw ?? string.Empty).Trim(), "_").Trim('_');
            return sanitized.Length > 0 ? sanitized : fallback;
        }

        #endregion

        #region Special Schema Rules

        /// <summary>
        /// Attaches the cross-parameter <c>anyOf</c> and <c>allOf</c> rules for <c>udon-exposure</c>,
        /// requiring either <c>nameFragment</c> or <c>mode</c>, and coupling <c>path</c> to <c>dump</c>/<c>diff</c>.
        /// </summary>
        /// <param name="schema">Base <c>udon-exposure</c> object schema to finalize.</param>
        private static void ApplyUdonExposureSchemaRules(JObject schema)
        {
            schema["anyOf"] = new JArray
            {
                new JObject { ["required"] = new JArray { "nameFragment" } },
                new JObject { ["required"] = new JArray { "mode" } },
            };
            schema["allOf"] = new JArray
            {
                new JObject
                {
                    ["if"] = new JObject
                    {
                        ["properties"] = new JObject
                        {
                            ["mode"] = new JObject { ["enum"] = new JArray { "dump", "diff" } },
                        },
                        ["required"] = new JArray { "mode" },
                    },
                    ["then"] = new JObject { ["required"] = new JArray { "path" } },
                },
                new JObject
                {
                    ["if"] = new JObject { ["required"] = new JArray { "path" } },
                    ["then"] = new JObject
                    {
                        ["required"] = new JArray { "mode" },
                        ["properties"] = new JObject
                        {
                            ["mode"] = new JObject { ["enum"] = new JArray { "dump", "diff" } },
                        },
                    },
                },
            };
        }

        #endregion
    }
}
