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
    }
}
