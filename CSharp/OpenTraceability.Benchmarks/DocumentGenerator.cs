using Newtonsoft.Json.Linq;
using OpenTraceability.Mappers;
using OpenTraceability.Models.Events;

namespace OpenTraceability.Benchmarks
{
    /// <summary>
    /// Builds an EPCIS 2.0 document with a given number of events, and the same document as XML and as JSON-LD.
    /// </summary>
    public static class DocumentGenerator
    {
        private const string BaseTemplate = "gdst_data_withmasterdata.jsonld";
        private static readonly string[] ExtraTemplates = { "Example-TransactionEvents-2020_07_03y.jsonld", "AssociationEvent-a.jsonld" };

        public static (EPCISDocument Document, string Xml, string Json) Generate(int size)
        {
            JObject root = Load(BaseTemplate);
            JArray context = (JArray)root["@context"]!;
            List<JObject> templates = Events(root);

            foreach (string file in ExtraTemplates)
            {
                JObject extra = Load(file);
                foreach (JObject contextObject in ((JArray)extra["@context"]!).OfType<JObject>())
                {
                    context.Add(contextObject);
                }
                templates.AddRange(Events(extra));
            }

            JArray eventList = new JArray();
            for (int i = 0; i < size; i++)
            {
                JObject copy = (JObject)templates[i % templates.Count].DeepClone();
                copy["eventID"] = $"urn:uuid:00000000-0000-4000-8000-{i:D12}";
                eventList.Add(copy);
            }
            root["epcisBody"]!["eventList"] = eventList;

            EPCISDocument document = OpenTraceabilityMappers.EPCISDocument.JSON.Map(root.ToString());

            // A document read from JSON-LD always gets a header that the EPCIS 2.0 XSD rejects when written as XML.
            document.Header = null;

            // Writing JSON-LD removes namespaces from the document, so the document is handed back as it was read.
            Dictionary<string, string> namespaces = new Dictionary<string, string>(document.Namespaces);
            List<string> contexts = new List<string>(document.Contexts);

            string xml = OpenTraceabilityMappers.EPCISDocument.XML.Map(document, checkSchema: true);
            string json = OpenTraceabilityMappers.EPCISDocument.JSON.Map(document, checkSchema: true);

            document.Namespaces = namespaces;
            document.Contexts = contexts;
            return (document, xml, json);
        }

        private static JObject Load(string file)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Data", file);
            return JObject.Parse(File.ReadAllText(path));
        }

        private static List<JObject> Events(JObject document)
        {
            return ((JArray)document["epcisBody"]!["eventList"]!).OfType<JObject>().ToList();
        }
    }
}
