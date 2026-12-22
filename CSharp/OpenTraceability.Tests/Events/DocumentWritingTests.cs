using Newtonsoft.Json.Linq;
using OpenTraceability.Mappers;
using OpenTraceability.Models.Events;
using System.Xml.Linq;

namespace OpenTraceability.Tests.Events
{
    [TestFixture]
    [Category("UnitTest")]
    public class DocumentWritingTests
    {
        private static EPCISDocument ReadJsonLd(string file)
        {
            return OpenTraceabilityMappers.EPCISDocument.JSON.Map(OpenTraceabilityTests.ReadTestData(file));
        }

        [Test]
        public void ConvertJsonLdToXml_WithoutSenderOrReceiver_PassesTheSchemaWithoutHeader()
        {
            EPCISDocument doc = ReadJsonLd("Example_9.6.1-ObjectEvent.jsonld");

            Assert.That(doc.Header, Is.Null);
            Assert.DoesNotThrow(() => OpenTraceabilityMappers.EPCISDocument.XML.Map(doc, checkSchema: true));
        }

        [Test]
        public void ConvertJsonLdToXml_WithSenderAndReceiver_PassesTheSchemaAndKeepsThem()
        {
            EPCISDocument doc = ReadJsonLd("Example_9.6.1-ObjectEvent-with-pseudo-SBDH-headers.jsonld");

            XDocument x = XDocument.Parse(OpenTraceabilityMappers.EPCISDocument.XML.Map(doc, checkSchema: true));

            XNamespace sbdh = Constants.SBDH_NAMESPACE;
            Assert.That(x.Descendants(sbdh + "Sender").Elements(sbdh + "Identifier").Single().Value, Is.EqualTo("urn:epc:id:sgln:0353579.00001.0"));
            Assert.That(x.Descendants(sbdh + "Receiver").Elements(sbdh + "Identifier").Single().Value, Is.EqualTo("urn:epc:id:sgln:5012345.00001.0"));
            Assert.That(x.Descendants(sbdh + "InstanceIdentifier").Single().Value, Is.EqualTo("1234567890"));
        }

        private static readonly XNamespace Rail = "urn:gs1:epcisapp:rail";

        private static string AllMessages(Exception ex)
        {
            var messages = new List<string>();
            for (Exception? e = ex; e != null; e = e.InnerException) messages.Add(e.Message);
            return string.Join(" | ", messages);
        }

        [Test]
        public void WriteXml_ListOfObjectsExtension_KeepsEveryItemWithItsValues()
        {
            EPCISDocument doc = ReadJsonLd("Example-TransactionEvents-2020_07_03y.jsonld");
            doc.Header = null;

            XDocument x = XDocument.Parse(OpenTraceabilityMappers.EPCISDocument.XML.Map(doc, checkSchema: false));

            List<XElement> vehicles = x.Descendants(Rail + "vehicle").ToList();
            Assert.That(vehicles.Select(v => v.Element(Rail + "vehicleAxleCount")?.Value), Is.EqualTo(new[] { "4", "4", "4" }));
            Assert.That(vehicles.Select(v => v.Element(Rail + "vehiclePosition")?.Value), Is.EqualTo(new[] { "1", "2", "3" }));
        }

        [Test]
        public void WriteXml_ListOfObjectsExtension_ReadsBackEveryItem()
        {
            EPCISDocument doc = ReadJsonLd("Example-TransactionEvents-2020_07_03y.jsonld");
            doc.Header = null;

            string xml = OpenTraceabilityMappers.EPCISDocument.XML.Map(doc, checkSchema: true);
            EPCISDocument back = OpenTraceabilityMappers.EPCISDocument.XML.Map(xml);

            var vehicles = back.Events.SelectMany(e => e.KDEs).Where(k => k.Namespace == Rail.NamespaceName && k.Name == "vehicle").ToList();
            Assert.That(vehicles, Has.Count.EqualTo(3));
            Assert.That(vehicles.All(k => k.GetXml()?.Element(Rail + "vehiclePosition") != null), Is.True);
        }

        [Test]
        public void WriteXml_ExtensionKeyWithUnknownPrefix_FailsNamingTheFieldAndTheKey()
        {
            string text = OpenTraceabilityTests.ReadTestData("Example-TransactionEvents-2020_07_03y.jsonld");
            int i = text.IndexOf("\"rail:vehiclePosition\"");
            text = text.Substring(0, i) + "\"zzz:vehiclePosition\"" + text.Substring(i + "\"rail:vehiclePosition\"".Length);
            EPCISDocument doc = OpenTraceabilityMappers.EPCISDocument.JSON.Map(text);
            doc.Header = null;

            Exception ex = Assert.Catch(() => OpenTraceabilityMappers.EPCISDocument.XML.Map(doc, checkSchema: false));

            Assert.That(AllMessages(ex), Does.Contain("field vehicle ").And.Contain("'zzz:vehiclePosition'"));
        }

        [Test]
        public void WriteXml_AllPossibleFieldsSample_PassesTheSchema()
        {
            EPCISDocument doc = ReadJsonLd("object_event_all_possible_fields.jsonld");
            doc.Header = null;

            XDocument x = XDocument.Parse(OpenTraceabilityMappers.EPCISDocument.XML.Map(doc, checkSchema: true));

            XNamespace ext1 = "http://example.com/ext1/";
            XNamespace ext2 = "http://example.com/ext2/";
            Assert.That(x.Descendants(ext1 + "object").Elements(ext2 + "string").Any(), Is.True);
        }

        [Test]
        public void WriteJsonLd_SameDocumentTwice_GivesTheSameText()
        {
            EPCISDocument doc = ReadJsonLd("gdst_data_withmasterdata.jsonld");

            string first = OpenTraceabilityMappers.EPCISDocument.JSON.Map(doc, checkSchema: false);
            string second = OpenTraceabilityMappers.EPCISDocument.JSON.Map(doc, checkSchema: false);

            Assert.That(second, Is.EqualTo(first));
        }

        [Test]
        public void WriteJsonLd_LeavesTheDocumentNamespacesAndContextsUnchanged()
        {
            EPCISDocument doc = ReadJsonLd("gdst_data_withmasterdata.jsonld");
            var namespacesBefore = new Dictionary<string, string>(doc.Namespaces);
            var contextsBefore = new List<string>(doc.Contexts);

            OpenTraceabilityMappers.EPCISDocument.JSON.Map(doc, checkSchema: false);

            Assert.That(doc.Namespaces, Is.EquivalentTo(namespacesBefore));
            Assert.That(doc.Contexts, Is.EqualTo(contextsBefore));
        }

        [Test]
        public void ConvertXmlToJsonLd_ObjectExtension_KeepsThePrefixes()
        {
            EPCISDocument doc = OpenTraceabilityMappers.EPCISDocument.XML.Map(OpenTraceabilityTests.ReadTestData("object_event_all_possible_fields.xml"));

            JObject json = JObject.Parse(OpenTraceabilityMappers.EPCISDocument.JSON.Map(doc, checkSchema: false));

            JToken sensor = json["epcisBody"]!["eventList"]![0]!["sensorElementList"]![0]!;
            Assert.That((string?)sensor["ext1:object"]?["ext2:string"], Is.EqualTo("stringInObject"));
            Assert.That((string?)sensor["ext1:object"]?["ext2:object"]?["ext3:string"], Is.EqualTo("stringInObjectInObject"));
        }

        [Test]
        public void ConvertXmlToJsonLd_RepeatedObjectExtension_KeepsEveryItem()
        {
            EPCISDocument doc = ReadJsonLd("Example-TransactionEvents-2020_07_03y.jsonld");
            doc.Header = null;
            EPCISDocument fromXml = OpenTraceabilityMappers.EPCISDocument.XML.Map(OpenTraceabilityMappers.EPCISDocument.XML.Map(doc, checkSchema: false));

            JObject json = JObject.Parse(OpenTraceabilityMappers.EPCISDocument.JSON.Map(fromXml, checkSchema: false));

            JToken? vehicles = json.SelectToken("$..['rail:vehicle']");
            Assert.That(vehicles, Is.InstanceOf<JArray>());
            Assert.That(vehicles!.Select(v => (string?)v["rail:vehiclePosition"]), Is.EqualTo(new[] { "1", "2", "3" }));
        }
    }
}
