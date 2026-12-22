using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Schema;
using System.Xml;
using System.Xml.Linq;
using System.IO;

namespace OpenTraceability.Utility
{
    public class XmlSchemaChecker
    {
        // Schemas whose own xsd:import points at a location that no longer resolves: the listed schemas
        // are added to the set first, so the import is satisfied from the set.
        private static readonly Dictionary<string, string[]> CompanionSchemas = new Dictionary<string, string[]>
        {
            { "https://ref.gs1.org/standards/epcis/epcglobal-epcis-query-2_0.xsd", new[] { "https://ref.gs1.org/standards/epcis/epcglobal-epcis-2_0.xsd" } },
        };

        private readonly object _cacheLock = new object();
        private Dictionary<string, CachedXmlSchema> _cache = new Dictionary<string, CachedXmlSchema>();

        public bool Validate(XDocument xml, string schemaURL, out string error)
        {
            StringBuilder validationError = new StringBuilder();
            bool completed = false;
            try
            {
                XmlReaderSettings settings = new XmlReaderSettings();
                settings.DtdProcessing = DtdProcessing.Ignore;
                settings.ValidationType = ValidationType.Schema;
                settings.ValidationEventHandler += new ValidationEventHandler((o, args) =>
                {
                    if (args.Severity == XmlSeverityType.Warning)
                    {
                        validationError.AppendLine("Warning: Matching schema not found.  No validation occurred." + args.Message);
                    }
                    else
                    {
                        validationError.AppendLine("Validation error: " + args.Message);
                    }
                });
                settings.Schemas = GetSchema(schemaURL);

                using (StringReader stringReader = new StringReader(xml.ToString()))
                using (XmlReader reader = XmlReader.Create(stringReader, settings))
                {
                    while (reader.Read())
                    {
                    }
                }
                completed = true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                OTLogger.Error(ex);
                validationError.AppendLine("Schema validation could not run: " + ex.GetType().Name + ": " + ex.Message);
            }

            error = validationError.ToString();
            return completed && string.IsNullOrWhiteSpace(error);
        }

        private XmlSchemaSet GetSchema(string url)
        {
            lock (_cacheLock)
            {
                _cache.TryGetValue(url, out CachedXmlSchema? cached);
                if (cached != null && (DateTime.UtcNow - cached.LastUpdated).TotalHours <= 1)
                {
                    return cached.SchemaSet;
                }

                try
                {
                    XmlSchemaSet schemaSet = LoadSchema(url);
                    _cache[url] = new CachedXmlSchema(url, schemaSet);
                    return schemaSet;
                }
                catch (Exception ex) when (cached != null)
                {
                    // A published schema does not change: keep the copy already loaded and try again in an hour.
                    OTLogger.Error(ex);
                    cached.LastUpdated = DateTime.UtcNow;
                    return cached.SchemaSet;
                }
            }
        }

        private static XmlSchemaSet LoadSchema(string url)
        {
            try
            {
                XmlSchemaSet schemaSet = new XmlSchemaSet();
                schemaSet.XmlResolver = new XmlUrlResolver();
                if (CompanionSchemas.TryGetValue(url, out string[] companions))
                {
                    foreach (string companion in companions)
                    {
                        schemaSet.Add(ReadSchema(companion));
                    }
                }
                schemaSet.Add(ReadSchema(url));
                schemaSet.Compile();
                return schemaSet;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Failed to load the XML schema from " + url + ": " + ex.Message, ex);
            }
        }

        private static XmlSchema ReadSchema(string url)
        {
            using (XmlReader reader = XmlReader.Create(url))
            {
                return XmlSchema.Read(reader, null) ?? throw new InvalidOperationException("The XML schema at " + url + " is empty.");
            }
        }
    }

    class CachedXmlSchema
    {
        public CachedXmlSchema(string url, XmlSchemaSet schemaSet)
        {
            URL = url;
            SchemaSet = schemaSet;
        }

        public DateTime LastUpdated { get; set; } = DateTime.UtcNow;
        public string URL { get; }
        public XmlSchemaSet SchemaSet { get; }
    }
}
