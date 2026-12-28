using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using OpenTraceability.Utility;

namespace OpenTraceability.Tests.Utility
{
    /// <summary>
    /// The EPCIS XML schemas must load from the assembly alone, so validation never depends on the network.
    /// </summary>
    [TestFixture]
    [Category("UnitTest")]
    public class EmbeddedXmlSchemaResolverTests
    {
        private static IEnumerable<string> BundledUrls => EmbeddedXmlSchemaResolver.BundledSchemas.Keys;

        /// <summary>
        /// A schema that points outside the bundle would be downloaded, and a failed download rejects valid documents.
        /// </summary>
        [TestCaseSource(nameof(BundledUrls))]
        public void BundledSchema_ImportsAndIncludes_AreAllBundled(string url)
        {
            // Arrange
            EmbeddedXmlSchemaResolver resolver = new EmbeddedXmlSchemaResolver();
            using Stream stream = (Stream)resolver.GetEntity(new Uri(url), null, typeof(Stream))!;
            XDocument schema = XDocument.Load(stream);

            // Act
            List<string> references = schema.Root!.Elements().Attributes("schemaLocation").Select(a => resolver.ResolveUri(new Uri(url), a.Value).AbsoluteUri).ToList();

            // Assert
            Assert.That(references, Is.SubsetOf(BundledUrls), "The schema references a URL that is not bundled, so it would be downloaded.");
        }

        /// <summary>
        /// Each schema the library validates against compiles from the bundle and declares its document element.
        /// </summary>
        [TestCase("https://raw.githubusercontent.com/ift-gftc/doc.gdst/master/schemas/xml/epcis_1_2/EPCglobal-epcis-1_2.xsd", "EPCISDocument", "urn:epcglobal:epcis:xsd:1")]
        [TestCase("https://raw.githubusercontent.com/ift-gftc/doc.gdst/master/schemas/xml/epcis_1_2/EPCglobal-epcis-query-1_2.xsd", "EPCISQueryDocument", "urn:epcglobal:epcis-query:xsd:1")]
        [TestCase("https://ref.gs1.org/standards/epcis/epcglobal-epcis-2_0.xsd", "EPCISDocument", "urn:epcglobal:epcis:xsd:2")]
        [TestCase("https://ref.gs1.org/standards/epcis/epcglobal-epcis-query-2_0.xsd", "EPCISQueryDocument", "urn:epcglobal:epcis-query:xsd:2")]
        public void BundledSchema_Compiles_AndDeclaresTheDocumentElement(string url, string elementName, string elementNamespace)
        {
            // Arrange
            Assert.That(BundledUrls, Does.Contain(url), "The schema is not bundled, so it would be downloaded.");
            XmlSchemaSet schemaSet = new XmlSchemaSet { XmlResolver = new EmbeddedXmlSchemaResolver() };

            // Act
            schemaSet.Add(null, url);
            schemaSet.Compile();

            // Assert
            Assert.That(schemaSet.GlobalElements.Contains(new XmlQualifiedName(elementName, elementNamespace)), Is.True);
        }
    }
}
