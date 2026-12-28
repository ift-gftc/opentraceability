using Json.Schema;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OpenTraceability.Utility
{
    public static class JsonSchemaChecker
    {
        private const string EpcisSchemaUrl = "https://ref.gs1.org/standards/epcis/epcis-json-schema.json";
        private const string DigitalLinkSchemaKey = "DigitalLink";
        private const string LinksetSchemaKey = "Linkset";
        private const string GdstSchemaKey = "GDST";
        private const string EpcisBaseSchemaKey = "EPCIS_BASE";

        /// <summary>
        /// Upper bound on how many errors a single validation reports. High enough that a realistic
        /// document is never truncated, low enough that a pathological one cannot flood a response.
        /// </summary>
        public const int DefaultMaxErrors = 50;

        private static readonly HttpClient _httpClient = new HttpClient();

        private static readonly IReadOnlyDictionary<string, JsonSchema> _builtInSchemas;

        private static readonly ConcurrentDictionary<string, Lazy<Task<JsonSchema>>> _remoteSchemaCache =
            new ConcurrentDictionary<string, Lazy<Task<JsonSchema>>>(StringComparer.Ordinal);

        static JsonSchemaChecker()
        {
            var loader = new EmbeddedResourceLoader();

            _builtInSchemas = new Dictionary<string, JsonSchema>(StringComparer.Ordinal)
            {
                [EpcisSchemaUrl] = BuildSchema(
                    loader.ReadString(
                        "OpenTraceability",
                        "OpenTraceability.Utility.Data.EPCISJsonSchema.jsonld")),

                [DigitalLinkSchemaKey] = BuildSchema(
                    loader.ReadString(
                        "OpenTraceability",
                        "OpenTraceability.Utility.Data.DigitalLinkSchema.json")),

                [LinksetSchemaKey] = BuildSchema(
                    loader.ReadString(
                        "OpenTraceability",
                        "OpenTraceability.Utility.Data.LinksetSchema.json")),

                [GdstSchemaKey] = BuildSchema(
                    loader.ReadString(
                        "OpenTraceability",
                        "OpenTraceability.Utility.Data.gdst_json_schema.json")),

                [EpcisBaseSchemaKey] = BuildSchema(
                    loader.ReadString(
                        "OpenTraceability",
                        "OpenTraceability.Utility.Data.epcis_schema.json"))
            };
        }

        /// <summary>
        /// Validates a document and returns one entry per offending element, naming the element, the
        /// value found there and every reason it was rejected. An empty list means the document is
        /// valid.
        ///
        /// This is a rendering of <see cref="ValidateAsync"/>. Callers that need the parts separately
        /// should use that instead of parsing these strings.
        /// </summary>
        public static async Task<List<string>> IsValidAsync(string jsonStr, string schemaURL)
        {
            JsonSchemaValidationResult result = await ValidateAsync(jsonStr, schemaURL).ConfigureAwait(false);

            var messages = new List<string>(result.Errors.Count + 1);

            foreach (JsonSchemaValidationError error in result.Errors)
            {
                messages.Add(error.ToString());
            }

            if (result.OmittedErrorCount > 0)
            {
                string plural = result.OmittedErrorCount == 1 ? "error" : "errors";
                messages.Add($"... and {result.OmittedErrorCount} more {plural} not shown.");
            }

            return messages;
        }

        /// <summary>
        /// Validates a document and reports each failure against the location that caused it.
        ///
        /// Keeps the instance location and the offending value that the validator calculates, groups
        /// every reason under the element it belongs to, and discards the failures that did not
        /// affect the outcome.
        /// </summary>
        /// <param name="maxErrors">
        /// How many errors to report at most. The full count is kept in
        /// <see cref="JsonSchemaValidationResult.TotalErrorCount"/> so callers can say how many were
        /// left out.
        /// </param>
        public static async Task<JsonSchemaValidationResult> ValidateAsync(
            string jsonStr,
            string schemaURL,
            int maxErrors = DefaultMaxErrors)
        {
            if (string.IsNullOrWhiteSpace(jsonStr))
                throw new ArgumentException("JSON cannot be null or empty.", nameof(jsonStr));

            if (string.IsNullOrWhiteSpace(schemaURL))
                throw new ArgumentException("Schema URL cannot be null or empty.", nameof(schemaURL));

            if (maxErrors < 1)
                throw new ArgumentOutOfRangeException(nameof(maxErrors), "At least one error must be reported.");

            JsonSchema schema = await GetSchemaAsync(schemaURL).ConfigureAwait(false);

            using JsonDocument jDoc = JsonDocument.Parse(jsonStr);

            // Most documents are valid. The flag format stops at the first failure and builds no
            // messages; the hierarchical report below is only needed to explain a rejection.
            EvaluationResults quickResults = schema.Evaluate(
                jDoc.RootElement,
                new EvaluationOptions
                {
                    OutputFormat = OutputFormat.Flag
                });

            if (quickResults.IsValid)
                return JsonSchemaValidationResult.Valid;

            // The hierarchical format keeps the parent/child relationship between evaluation nodes.
            // The list format flattens it away, and that relationship is what tells a real failure
            // apart from a branch that did not matter.
            EvaluationResults results = schema.Evaluate(
                jDoc.RootElement,
                new EvaluationOptions
                {
                    OutputFormat = OutputFormat.Hierarchical
                });

            if (results.IsValid)
                return JsonSchemaValidationResult.Valid;

            var reasonsByLocation = new Dictionary<string, List<JsonSchemaValidationReason>>(StringComparer.Ordinal);
            var locationOrder = new List<string>();

            CollectReasons(results, anyAncestorValid: false, reasonsByLocation, locationOrder);

            // Everything is collected before the cap is applied, so the total stays truthful.
            int totalErrorCount = locationOrder.Count;
            var errors = new List<JsonSchemaValidationError>(Math.Min(totalErrorCount, maxErrors));

            foreach (string location in locationOrder.Take(maxErrors))
            {
                errors.Add(new JsonSchemaValidationError(
                    location,
                    ReadValueAt(jDoc.RootElement, location),
                    reasonsByLocation[location]));
            }

            return new JsonSchemaValidationResult(errors, totalErrorCount);
        }

        private static void CollectReasons(
            EvaluationResults node,
            bool anyAncestorValid,
            Dictionary<string, List<JsonSchemaValidationReason>> reasonsByLocation,
            List<string> locationOrder)
        {
            if (node.Errors != null && node.Errors.Count > 0 && IsRealFailure(node, anyAncestorValid))
            {
                string location = node.InstanceLocation.ToString();

                if (!reasonsByLocation.TryGetValue(location, out List<JsonSchemaValidationReason> reasons))
                {
                    reasons = new List<JsonSchemaValidationReason>();
                    reasonsByLocation[location] = reasons;
                    locationOrder.Add(location);
                }

                foreach (var error in node.Errors)
                {
                    reasons.Add(new JsonSchemaValidationReason(error.Key, error.Value));
                }
            }

            if (node.Details == null)
                return;

            foreach (EvaluationResults child in node.Details)
            {
                CollectReasons(child, anyAncestorValid || node.IsValid, reasonsByLocation, locationOrder);
            }
        }

        /// <summary>
        /// A failing node is only worth reporting when it contributed to the document being rejected.
        /// Two kinds of failure do not.
        /// </summary>
        private static bool IsRealFailure(EvaluationResults node, bool anyAncestorValid)
        {
            // A failing "if" is how a schema picks a branch - here, by event type. It means "this is
            // not an AggregationEvent, move on", not "your document is wrong".
            if (IsUnderIfKeyword(node.EvaluationPath.ToString()))
                return false;

            // A branch that failed inside a parent that succeeded did not change the outcome. This is
            // the losing side of an "anyOf" whose other side matched.
            return !anyAncestorValid;
        }

        private static bool IsUnderIfKeyword(string evaluationPath)
        {
            string[] segments = evaluationPath.Split('/');

            for (int i = 0; i < segments.Length; i++)
            {
                // A schema may legitimately declare a property named "if", in which case the segment
                // is a field name rather than the conditional keyword.
                if (segments[i] == "if" && (i == 0 || segments[i - 1] != "properties"))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Resolves a JSON Pointer against the document and returns the value as text. Returns null
        /// for the root, for objects and arrays, or when the pointer does not resolve.
        /// </summary>
        private static string? ReadValueAt(JsonElement root, string pointer)
        {
            if (string.IsNullOrEmpty(pointer))
                return null;

            JsonElement current = root;

            foreach (string rawSegment in pointer.Split('/'))
            {
                if (rawSegment.Length == 0)
                    continue;

                // JSON Pointer escaping: "~1" is a slash, "~0" is a tilde. Order matters.
                string segment = rawSegment.Replace("~1", "/").Replace("~0", "~");

                if (current.ValueKind == JsonValueKind.Object)
                {
                    if (!current.TryGetProperty(segment, out JsonElement property))
                        return null;

                    current = property;
                }
                else if (current.ValueKind == JsonValueKind.Array && int.TryParse(segment, out int index))
                {
                    if (index < 0 || index >= current.GetArrayLength())
                        return null;

                    current = current.EnumerateArray().ElementAt(index);
                }
                else
                {
                    return null;
                }
            }

            if (current.ValueKind == JsonValueKind.Object || current.ValueKind == JsonValueKind.Array)
                return null;

            return current.ToString();
        }

        private static Task<JsonSchema> GetSchemaAsync(string schemaURL)
        {
            if (_builtInSchemas.TryGetValue(schemaURL, out JsonSchema builtInSchema))
                return Task.FromResult(builtInSchema);

            Lazy<Task<JsonSchema>> lazySchema = _remoteSchemaCache.GetOrAdd(
                schemaURL,
                key => new Lazy<Task<JsonSchema>>(
                    () => DownloadAndBuildSchemaAsync(key),
                    LazyThreadSafetyMode.ExecutionAndPublication));

            return lazySchema.Value;
        }

        private static async Task<JsonSchema> DownloadAndBuildSchemaAsync(string schemaURL)
        {
            string schemaStr = await _httpClient
                .GetStringAsync(schemaURL)
                .ConfigureAwait(false);

            return BuildSchema(schemaStr);
        }

        private static JsonSchema BuildSchema(string schemaStr)
        {
            var buildOptions = new BuildOptions
            {
                // Fresh registry per built schema avoids:
                // JsonSchemaException: Overwriting registered schemas is not permitted.
                SchemaRegistry = new SchemaRegistry()
            };

            return JsonSchema.FromText(schemaStr, buildOptions);
        }
    }
}