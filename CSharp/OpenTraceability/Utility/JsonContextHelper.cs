using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace OpenTraceability.Utility
{
    internal enum JsonLDVocabTransformationType
    {
        Expand,
        Compress
    }

    /// <summary>
    /// A utility class for resolving the JSON-LD contexts listed in an EPCIS document.
    /// </summary>
    public static class JsonContextHelper
    {
        /// <summary>
        /// The GS1 EPCIS context URLs, all served from the embedded copy of the context.
        /// </summary>
        private static readonly HashSet<string> _gs1EpcisContextUrls = new HashSet<string>(StringComparer.Ordinal)
        {
            "https://ref.gs1.org/standards/epcis/epcis-context.jsonld",
            "https://ref.gs1.org/standards/epcis/2.0.0/epcis-context.jsonld",
            "https://gs1.github.io/EPCIS/epcis-context.jsonld",
        };

        private static readonly Lazy<JObject> _gs1EpcisContext = new Lazy<JObject>(() =>
        {
            EmbeddedResourceLoader loader = new EmbeddedResourceLoader();
            string json = loader.ReadString("OpenTraceability", "OpenTraceability.Utility.Data.EPCISJsonContext.jsonld");
            return JObject.Parse(json)["@context"] as JObject ?? throw new Exception("The embedded EPCIS JSON-LD context has no @context object.");
        });

        /// <summary>
        /// Resolves a JSON-LD context URL. The GS1 EPCIS context URLs resolve to the embedded copy of
        /// the context. Any other URL is never fetched, because it comes from the document being read
        /// and is chosen by its sender: it resolves to an empty context that contributes no namespaces.
        /// </summary>
        public static Task<JObject> GetJsonLDContextAsync(string contextURL)
        {
            if (_gs1EpcisContextUrls.Contains(contextURL))
            {
                return Task.FromResult(_gs1EpcisContext.Value);
            }

            return Task.FromResult(new JObject());
        }

        public static Dictionary<string, string> ScrapeNamespaces(JObject jContext)
        {
            Dictionary<string, string> namespaces = new Dictionary<string, string>();
            foreach (JProperty jprop in jContext.Properties())
            {
                if (jContext[jprop.Name] is JObject)
                {
                    continue;
                }
                string? value = jContext[jprop.Name]?.ToString();
                if (value != null && IsNamespace(value))
                {
                    namespaces.Add(jprop.Name, value.TrimEnd(':'));
                }
            }
            return namespaces;
        }

        public static bool IsNamespace(string value)
        {
            Regex reg = new Regex(@"^urn:[a-z0-9][a-z0-9-]{0,31}:[a-z0-9()+,\-.:=@;$_!*'%\/?#]+$");
            if (Uri.TryCreate(value, UriKind.Absolute, out Uri? uriResult) && (uriResult.Scheme == Uri.UriSchemeHttp || uriResult.Scheme == Uri.UriSchemeHttps))
            {
                return true;
            }
            else if (reg.IsMatch(value))
            {
                return true;
            }
            return false;
        }

        public static JToken? ExpandVocab(JToken json, JObject jcontext, Dictionary<string, string> namespaces, JObject? jvocabcontext = null)
        {
            // Note - Claude - 7/29/2026: The jvocabcontext argument was previously accepted but never
            // forwarded into ModifyVocab, so callers supplying a vocab context had it silently ignored.
            return ModifyVocab(json, jcontext, namespaces, namespaces.Reverse(), JsonLDVocabTransformationType.Expand, jvocabcontext);
        }

        public static JToken? CompressVocab(JToken json, JObject jcontext, Dictionary<string, string> namespaces, JObject? jvocabcontext = null)
        {
            return ModifyVocab(json, jcontext, namespaces, namespaces.Reverse(), JsonLDVocabTransformationType.Compress, jvocabcontext);
        }

        private static JToken? ModifyVocab(JToken json, JObject jcontext, Dictionary<string, string> namespaces, Dictionary<string, string> namespacesReverse, JsonLDVocabTransformationType transformType, JObject? jvocabcontext = null)
        {
            if (json is JObject)
            {
                JObject jobj = (JObject)json;

                // we will go through each property on the jEvent...
                foreach (JProperty jprop in jobj.Properties())
                {
                    JObject? jcontextprop = jcontext[jprop.Name] as JObject;
                    if (jcontextprop != null)
                    {
                        JToken? jpropvalue = jobj[jprop.Name];
                        JToken? jpropcontext = jcontextprop["@context"] ?? jvocabcontext;
                        if (jpropvalue != null && jpropcontext != null)
                        {
                            if (jcontextprop.Value<string>("@type") == "@vocab")
                            {
                                if (jpropcontext is JObject)
                                {
                                    JObject jpropcontextObj = (JObject)jpropcontext;

                                    if (jpropvalue is JArray)
                                    {
                                        JArray jarr = (JArray)jpropvalue;
                                        for (int i = 0; i < jarr.Count; i++)
                                        {
                                            JToken jt = jarr[i];
                                            JToken? newValue = ModifyVocab(jt, jpropcontextObj, namespaces, namespacesReverse, transformType, jvocabcontext);
                                            if (newValue != null)
                                            {
                                                jarr[i] = newValue;
                                            }
                                        }
                                    }
                                    else
                                    {
                                        JToken? newValue = ModifyVocab(jpropvalue, jpropcontextObj, namespaces, namespacesReverse, transformType, jvocabcontext);
                                        if (newValue != null)
                                        {
                                            jobj[jprop.Name] = newValue;
                                        }
                                    }
                                }
                                else throw new Exception($"jcontextprop has @type set to @vocab, but the @context is not a JObject. jcontextprop={jcontextprop} and jpropvalue={jpropvalue}");
                            }
                            else if (jpropvalue is JArray)
                            {
                                JArray jarr = (JArray)jpropvalue;
                                JObject jpropcontextObj = (JObject)jpropcontext;
                                for (int i = 0; i < jarr.Count; i++)
                                {
                                    JToken jt = jarr[i];
                                    if (jt is JObject)
                                    {
                                        JObject jitem = (JObject)jt;
                                        ModifyVocab(jitem, jpropcontextObj, namespaces, namespacesReverse, transformType, jvocabcontext);
                                    }
                                    else
                                    {
                                        JToken? newValue = ModifyVocab(jt, jpropcontextObj, namespaces, namespacesReverse, transformType, jvocabcontext);
                                        if (newValue != null)
                                        {
                                            jarr[i] = newValue;
                                        }
                                    }
                                }
                            }
                            else if (jpropvalue is JObject)
                            {
                                JObject jpropcontextObj;
                                if (jpropcontext is JArray)
                                {
                                    jvocabcontext = (JObject?)jpropcontext[0];
                                    jpropcontextObj = (JObject)(jpropcontext[1] ?? throw new Exception("The @context array does not contain a second element. jpropcontext=" + jpropcontext.ToString()));
                                }
                                else
                                {
                                    jvocabcontext = null;
                                    jpropcontextObj = (JObject)jpropcontext;
                                }

                                ModifyVocab(jpropvalue, jpropcontextObj, namespaces, namespacesReverse, transformType, jvocabcontext);
                            }
                        }
                    }
                }

                return jobj;
            }
            else
            {
                JObject jc = jvocabcontext ?? jcontext;
                string value = json.ToString();

                if (transformType == Utility.JsonLDVocabTransformationType.Expand)
                {
                    JToken? jmapping = jc[value];

                    if (jmapping != null)
                    {
                        string uri = jmapping.ToString();
                        string[] parts = uri.Split(':');
                        string ns = namespaces[parts[0]];
                        string newValue = ns + parts[1];
                        return JToken.FromObject(newValue);
                    }
                }
                else if (transformType == JsonLDVocabTransformationType.Compress)
                {
                    string ns = value.Substring(0, value.LastIndexOf('/') + 1);
                    if (namespacesReverse.ContainsKey(ns))
                    {
                        value = value.Replace(ns, namespacesReverse[ns] + ":");
                    }

                    string? compressedVocab = jc.Properties().FirstOrDefault(f => f.Value.ToString() == value)?.Name;
                    if (compressedVocab != null)
                    {
                        return JToken.FromObject(compressedVocab);
                    }
                }
                else
                {
                    throw new Exception("Unrecognized JSON-LD Vocab Transformation Type = " + transformType);
                }

                return null;
            }
        }

        // checks if this has properties that are not just namespaces...
        internal static bool IsComplexContext(JObject jobj)
        {
            foreach (JProperty jprop in jobj.Properties())
            {
                if (jobj[jprop.Name] is JObject)
                {
                    return true;
                }

                string? value = jobj[jprop.Name]?.ToString();
                if (value == null || !IsNamespace(value))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
