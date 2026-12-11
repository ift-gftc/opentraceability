using Newtonsoft.Json.Linq;
using OpenTraceability.Interfaces;
using OpenTraceability.Mappers;
using OpenTraceability.Models.Events;
using OpenTraceability.Models.Events.KDEs;
using OpenTraceability.Models.Identifiers;
using OpenTraceability.Models.MasterData;
using OpenTraceability.Utility;
using System;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace OpenTraceability.Tests.Events
{
    /// <summary>
    /// EPCIS XML, EPCIS JSON and GS1 Web Vocab JSON-LD are culture-invariant by specification: "12.5" is
    /// twelve and a half everywhere. These tests pin that the SDK reads and writes numbers the same way
    /// whatever the culture of the process. The fixture runs under pt-BR, where "." is the thousands
    /// separator and "," the decimal separator, so a culture-sensitive conversion turns 12.5 into 125
    /// on the way in and "12,5" on the way out.
    /// </summary>
    [TestFixture]
    [Category("UnitTest")]
    [SetCulture("pt-BR")]
    [SetUICulture("pt-BR")]
    public class CultureInvariantParsingTests
    {
        private const string ExtNamespace = "http://example.com/ext";

        private const string XmlObjectEventWithFractionalNumbers = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<epcis:EPCISDocument schemaVersion=""2.0"" creationDate=""2024-01-01T00:00:00Z"" xmlns:epcis=""urn:epcglobal:epcis:xsd:2"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"" xmlns:ext=""http://example.com/ext"">
  <EPCISBody>
    <EventList>
      <ObjectEvent>
        <eventTime>2024-01-01T10:00:00Z</eventTime>
        <eventTimeZoneOffset>+00:00</eventTimeZoneOffset>
        <epcList/>
        <action>OBSERVE</action>
        <quantityList>
          <quantityElement>
            <epcClass>urn:epc:class:lgtin:4012345.012345.998877</epcClass>
            <quantity>12.5</quantity>
            <uom>KGM</uom>
          </quantityElement>
        </quantityList>
        <sensorElementList>
          <sensorElement>
            <sensorReport type=""gs1:Temperature"" value=""26.5"" uom=""CEL"" minValue=""20.25""/>
          </sensorElement>
        </sensorElementList>
        <ext:weight xsi:type=""number"">12.5</ext:weight>
      </ObjectEvent>
    </EventList>
  </EPCISBody>
</epcis:EPCISDocument>";

        private const string JsonObjectEventWithFractionalNumbers = @"{
  ""@context"": [""https://ref.gs1.org/standards/epcis/2.0.0/epcis-context.jsonld"", {""ext"": ""http://example.com/ext""}],
  ""type"": ""EPCISDocument"",
  ""schemaVersion"": ""2.0"",
  ""creationDate"": ""2024-01-01T00:00:00Z"",
  ""epcisBody"": {
    ""eventList"": [
      {
        ""type"": ""ObjectEvent"",
        ""eventTime"": ""2024-01-01T10:00:00Z"",
        ""eventTimeZoneOffset"": ""+00:00"",
        ""action"": ""OBSERVE"",
        ""quantityList"": [ { ""epcClass"": ""urn:epc:class:lgtin:4012345.012345.998877"", ""quantity"": 12.5, ""uom"": ""KGM"" } ],
        ""sensorElementList"": [ { ""sensorReport"": [ { ""type"": ""gs1:Temperature"", ""value"": 26.5, ""uom"": ""CEL"", ""minValue"": 20.25 } ] } ],
        ""ext:weight"": 12.5
      }
    ]
  }
}";

        [OneTimeSetUp]
        public void InitializeSdk()
        {
            Setup.Initialize();
        }

        /// <summary>
        /// Guards the fixture itself: the tests below only prove something if the culture really is pt-BR.
        /// </summary>
        [Test]
        public void Fixture_RunsUnderPortugueseBrazilCulture()
        {
            Assert.That(CultureInfo.CurrentCulture.Name, Is.EqualTo("pt-BR"));
            Assert.That(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, Is.EqualTo(","));
        }

        // ---- red: fail today ------------------------------------------------------------------

        /// <summary>T1. The XML quantity list reader must read "12.5" as twelve and a half.</summary>
        [Test]
        public void XmlMapper_ReadsFractionalQuantity_RegardlessOfCurrentCulture()
        {
            EPCISDocument doc = OpenTraceabilityMappers.EPCISDocument.XML.Map(XmlObjectEventWithFractionalNumbers);

            EventProduct product = doc.Events.Single().Products.Single();
            Assert.That(product.Quantity, Is.Not.Null);
            Assert.That(product.Quantity!.Value, Is.EqualTo(12.5));
        }

        /// <summary>T2. The XML scalar reader must read sensor report attributes as fractional numbers.</summary>
        [Test]
        public void XmlMapper_ReadsFractionalSensorReportValues_RegardlessOfCurrentCulture()
        {
            EPCISDocument doc = OpenTraceabilityMappers.EPCISDocument.XML.Map(XmlObjectEventWithFractionalNumbers);

            SensorReport report = doc.Events.Single().SensorElementList.Single().Reports.Single();
            Assert.That(report.Value, Is.EqualTo(26.5));
            Assert.That(report.MinValue, Is.EqualTo(20.25));
        }

        /// <summary>T3. An extension KDE typed xsi:type="number" must be read, and printed, with a dot.</summary>
        [Test]
        public void XmlMapper_ReadsNumberKde_RegardlessOfCurrentCulture()
        {
            EPCISDocument doc = OpenTraceabilityMappers.EPCISDocument.XML.Map(XmlObjectEventWithFractionalNumbers);

            EventKDEDouble kde = doc.Events.Single().KDEs.OfType<EventKDEDouble>().Single();
            Assert.That(kde.Value, Is.EqualTo(12.5));
            Assert.That(kde.ToString(), Is.EqualTo("12.5"));
        }

        /// <summary>T4. The XML scalar writer must write sensor report attributes with a dot.</summary>
        [Test]
        public void XmlMapper_WritesSensorReportValueWithDot_RegardlessOfCurrentCulture()
        {
            EPCISDocument doc = NewDocumentWithOneObjectEvent(out ObjectEvent<EventILMD> evt);
            SensorElement sensorElement = new SensorElement();
            sensorElement.Reports.Add(new SensorReport { Value = 26.5, MinValue = 20.25 });
            evt.SensorElementList.Add(sensorElement);

            string xml = OpenTraceabilityMappers.EPCISDocument.XML.Map(doc, checkSchema: false);

            XElement sensorReport = XDocument.Parse(xml).Descendants("sensorReport").Single();
            Assert.That(sensorReport.Attribute("value")?.Value, Is.EqualTo("26.5"));
            Assert.That(sensorReport.Attribute("minValue")?.Value, Is.EqualTo("20.25"));
        }

        /// <summary>T5. A numeric extension KDE read from JSON must keep its invariant text.</summary>
        [Test]
        public void JsonMapper_ReadsNumericKdeText_RegardlessOfCurrentCulture()
        {
            EPCISDocument doc = OpenTraceabilityMappers.EPCISDocument.JSON.Map(JsonObjectEventWithFractionalNumbers);

            IEventKDE kde = doc.Events.Single().KDEs.Single(k => k.Name == "weight");
            Assert.That(kde.GetJson()?.Value<string>(), Is.EqualTo("12.5"));
        }

        /// <summary>T6. GS1 Web Vocab geo coordinates are typed values whose "@value" is a string with a dot.</summary>
        [Test]
        public void GS1WebVocab_ReadsGeoCoordinatesFromStringValue_RegardlessOfCurrentCulture()
        {
            string json = OpenTraceabilityTests.ReadTestData("webvocab_location_geocoordinates.jsonld");

            Location loc = (Location)OpenTraceabilityMappers.MasterData.GS1WebVocab.Map<Location>(json);

            Assert.That(loc.Geo?.Latitude?.Value, Is.EqualTo(51.5175264).Within(0.0000001));
            Assert.That(loc.Geo?.Longitude?.Value, Is.EqualTo(-0.1134413).Within(0.0000001));
        }

        /// <summary>T7. EventKDEDouble must parse its text from XML and from a JSON string token with a dot.</summary>
        [Test]
        public void EventKDEDouble_SetFromXmlAndStringJson_RegardlessOfCurrentCulture()
        {
            EventKDEDouble fromXml = new EventKDEDouble(ExtNamespace, "weight");
            fromXml.SetFromXml(new XElement(XName.Get("weight", ExtNamespace), "12.5"));
            Assert.That(fromXml.Value, Is.EqualTo(12.5));

            EventKDEDouble fromJson = new EventKDEDouble(ExtNamespace, "weight");
            fromJson.SetFromJson(new JValue("12.5"));
            Assert.That(fromJson.Value, Is.EqualTo(12.5));
        }

        /// <summary>T8. Measurement text uses a dot in both directions.</summary>
        [Test]
        public void Measurement_ParseAndToString_UseDot_RegardlessOfCurrentCulture()
        {
            Assert.That(Measurement.Parse("12.5 KGM").Value, Is.EqualTo(12.5));
            Assert.That(new Measurement(12.5, "KGM").ToString(), Is.EqualTo("12.5 KGM"));

            XElement xml = new XElement("m", new XAttribute("Value", "12.5"), new XAttribute("UoM", "KGM"));
            Assert.That(new Measurement(xml).Value, Is.EqualTo(12.5));
        }

        /// <summary>T9. Unit conversion rounds through an invariant text and must keep the value.</summary>
        [Test]
        public void Measurement_ToBase_KeepsFractionalValue_RegardlessOfCurrentCulture()
        {
            Assert.That((12.5).Round(), Is.EqualTo(12.5));
            Assert.That(new Measurement(12.5, "KGM").ToBase().Value, Is.EqualTo(12.5));
        }

        /// <summary>T10. The XElement attribute helper must read a dotted attribute as a fraction.</summary>
        [Test]
        public void XElement_AttributeDouble_RegardlessOfCurrentCulture()
        {
            XElement x = new XElement("x", new XAttribute("v", "12.5"));

            Assert.That(x.AttributeDouble("v"), Is.EqualTo(12.5));
        }

        // ---- guards: pass today and must keep passing ------------------------------------------

        /// <summary>T11. The XML writers of the quantity list and of a number KDE already format with a dot.</summary>
        [Test]
        public void XmlMapper_WritesFractionalQuantityAndNumberKdeWithDot_RegardlessOfCurrentCulture()
        {
            EPCISDocument doc = NewDocumentWithOneObjectEvent(out ObjectEvent<EventILMD> evt);
            doc.Namespaces["ext"] = ExtNamespace;
            evt.AddProduct(new EventProduct(new EPC("urn:epc:class:lgtin:4012345.012345.998877"))
            {
                Type = EventProductType.Reference,
                Quantity = new Measurement(12.5, "KGM")
            });
            evt.KDEs.Add(new EventKDEDouble(ExtNamespace, "weight") { Value = 12.5 });

            string xml = OpenTraceabilityMappers.EPCISDocument.XML.Map(doc, checkSchema: false);

            XDocument written = XDocument.Parse(xml);
            Assert.That(written.Descendants("quantity").Single().Value, Is.EqualTo("12.5"));
            Assert.That(written.Descendants(XName.Get("weight", ExtNamespace)).Single().Value, Is.EqualTo("12.5"));
        }

        /// <summary>T12. The EPCIS JSON reader and writer already convert numeric tokens with the invariant culture.</summary>
        [Test]
        public void JsonMapper_ReadsAndWritesFractionalQuantityAndSensorValues_RegardlessOfCurrentCulture()
        {
            EPCISDocument doc = OpenTraceabilityMappers.EPCISDocument.JSON.Map(JsonObjectEventWithFractionalNumbers);
            IEvent evt = doc.Events.Single();
            Assert.That(evt.Products.Single().Quantity?.Value, Is.EqualTo(12.5));
            Assert.That(evt.SensorElementList.Single().Reports.Single().Value, Is.EqualTo(26.5));
            Assert.That(evt.SensorElementList.Single().Reports.Single().MinValue, Is.EqualTo(20.25));

            string json = OpenTraceabilityMappers.EPCISDocument.JSON.Map(doc, checkSchema: false);

            JObject written = JObject.Parse(json);
            Assert.That(written.SelectToken("$..quantity")?.ToString(Newtonsoft.Json.Formatting.None), Is.EqualTo("12.5"));
            Assert.That(written.SelectToken("$..sensorReport[0].value")?.ToString(Newtonsoft.Json.Formatting.None), Is.EqualTo("26.5"));
        }

        private static EPCISDocument NewDocumentWithOneObjectEvent(out ObjectEvent<EventILMD> evt)
        {
            EPCISDocument doc = new EPCISDocument { EPCISVersion = EPCISVersion.V2 };
            evt = new ObjectEvent<EventILMD>
            {
                EventTime = new DateTimeOffset(2024, 1, 1, 10, 0, 0, TimeSpan.Zero),
                EventTimeZoneOffset = TimeSpan.Zero,
                Action = EventAction.OBSERVE
            };
            doc.Events.Add(evt);
            return doc;
        }
    }
}
