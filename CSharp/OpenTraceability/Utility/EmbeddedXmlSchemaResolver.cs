using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;

namespace OpenTraceability.Utility
{
    /// <summary>
    /// Resolves the EPCIS 1.2 and 2.0 XML schemas from copies embedded in this assembly, and every other
    /// URL from its actual location.
    /// </summary>
    /// <remarks>
    /// Each EPCIS schema imports several others by URL. Downloading them made validation depend on the
    /// hosts being reachable: one failed download was enough to reject a valid document. The schemas keep
    /// their published URLs as identity, so callers and the imports inside the schemas are unchanged.
    /// </remarks>
    internal class EmbeddedXmlSchemaResolver : XmlUrlResolver
    {
        private const string ResourcePrefix = "OpenTraceability.Utility.Data.XmlSchemas.";
        private const string Epcis12Url = "https://raw.githubusercontent.com/ift-gftc/doc.gdst/master/schemas/xml/epcis_1_2/";
        private const string Epcis20Url = "https://ref.gs1.org/standards/epcis/";

        /// <summary>
        /// The embedded resource name of each bundled schema, by the URL it is published at.
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, string> BundledSchemas = new Dictionary<string, string>
        {
            { Epcis12Url + "EPCglobal-epcis-query-1_2.xsd", ResourcePrefix + "epcis_1_2.EPCglobal-epcis-query-1_2.xsd" },
            { Epcis12Url + "EPCglobal-epcis-1_2.xsd", ResourcePrefix + "epcis_1_2.EPCglobal-epcis-1_2.xsd" },
            { Epcis12Url + "EPCglobal.xsd", ResourcePrefix + "epcis_1_2.EPCglobal.xsd" },
            { Epcis12Url + "StandardBusinessDocumentHeader.xsd", ResourcePrefix + "epcis_1_2.StandardBusinessDocumentHeader.xsd" },
            { Epcis12Url + "DocumentIdentification.xsd", ResourcePrefix + "epcis_1_2.DocumentIdentification.xsd" },
            { Epcis12Url + "Partner.xsd", ResourcePrefix + "epcis_1_2.Partner.xsd" },
            { Epcis12Url + "Manifest.xsd", ResourcePrefix + "epcis_1_2.Manifest.xsd" },
            { Epcis12Url + "BusinessScope.xsd", ResourcePrefix + "epcis_1_2.BusinessScope.xsd" },
            { Epcis12Url + "BasicTypes.xsd", ResourcePrefix + "epcis_1_2.BasicTypes.xsd" },

            { Epcis20Url + "epcglobal-epcis-query-2_0.xsd", ResourcePrefix + "epcis_2_0.epcglobal-epcis-query-2_0.xsd" },
            { Epcis20Url + "epcglobal-epcis-2_0.xsd", ResourcePrefix + "epcis_2_0.epcglobal-epcis-2_0.xsd" },
            // The 2.0 query schema imports the event schema from this URL, where GS1 does not publish it.
            { Epcis20Url + "2.0.1/epcglobal-epcis.xsd", ResourcePrefix + "epcis_2_0.epcglobal-epcis-2_0.xsd" },
            { Epcis20Url + "2.0.1/epcglobal.xsd", ResourcePrefix + "epcis_2_0.epcglobal.xsd" },
            { Epcis20Url + "2.0.1/StandardBusinessDocumentHeader.xsd", ResourcePrefix + "epcis_2_0.StandardBusinessDocumentHeader.xsd" },
            { Epcis20Url + "2.0.1/DocumentIdentification.xsd", ResourcePrefix + "epcis_2_0.DocumentIdentification.xsd" },
            { Epcis20Url + "2.0.1/Partner.xsd", ResourcePrefix + "epcis_2_0.Partner.xsd" },
            { Epcis20Url + "2.0.1/Manifest.xsd", ResourcePrefix + "epcis_2_0.Manifest.xsd" },
            { Epcis20Url + "2.0.1/BusinessScope.xsd", ResourcePrefix + "epcis_2_0.BusinessScope.xsd" },
            { Epcis20Url + "2.0.1/BasicTypes.xsd", ResourcePrefix + "epcis_2_0.BasicTypes.xsd" },
        };

        /// <summary>
        /// Opens the bundled copy of the schema, or the URL itself when the schema is not bundled.
        /// </summary>
        /// <param name="absoluteUri">The URL of the schema.</param>
        /// <param name="role">Not used.</param>
        /// <param name="ofObjectToReturn">The type to return; only streams are supported.</param>
        /// <returns>A stream over the schema.</returns>
        /// <exception cref="FileNotFoundException">Thrown when a bundled schema is missing from the assembly.</exception>
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            if (!BundledSchemas.TryGetValue(absoluteUri.AbsoluteUri, out string resourceName))
            {
                return base.GetEntity(absoluteUri, role, ofObjectToReturn);
            }

            return typeof(EmbeddedXmlSchemaResolver).Assembly.GetManifestResourceStream(resourceName)
                ?? throw new FileNotFoundException("The embedded XML schema " + resourceName + " is missing.", resourceName);
        }
    }
}
