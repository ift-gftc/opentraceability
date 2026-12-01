using System.Text.Json;
using Json.Schema;
using OpenTraceability.GDST.MasterData;
using OpenTraceability.Mappers;
using OpenTraceability.Models.Identifiers;

namespace OpenTraceability.Tests.Docs
{
    /// <summary>
    /// Validates GS1 Web Vocabulary location documents against <c>components.schemas.LocationMasterData</c> of the
    /// published GDST 2.0 OpenAPI definition (<c>docs/gdst/gdst_openapi.json</c>), the way an implementer's validator
    /// or a generated client does.
    /// </summary>
    [TestFixture]
    [Category("UnitTest")]
    public class GdstOpenApiLocationSchemaTests
    {
        /// <summary>
        /// Base URI the whole definition is registered under, so its internal <c>#/components/schemas/...</c>
        /// references resolve. Any absolute URI works; this one is where the article publishes the file.
        /// </summary>
        private static readonly Uri DocumentUri = new Uri("https://developer.thegdst.org/gdst_openapi.json");

        private JsonSchema _locationSchema = null!;

        [OneTimeSetUp]
        public void BuildLocationSchema()
        {
            var registry = new SchemaRegistry();

            // The default dialect of JsonSchema.Net 9 rejects the OpenAPI keywords (openapi, paths) while building;
            // draft 2020-12, which OpenAPI 3.1 schemas are written in, allows unknown keywords.
            var buildOptions = new BuildOptions
            {
                SchemaRegistry = registry,
                Dialect = Dialect.Draft202012
            };

            JsonSchema document = JsonSchema.FromText(OpenTraceabilityTests.ReadTestData("gdst_openapi.json"), buildOptions);
            registry.Register(DocumentUri, document);

            _locationSchema = JsonSchema.FromText(
                "{\"$ref\": \"" + DocumentUri + "#/components/schemas/LocationMasterData\"}",
                buildOptions);
        }

        // T1-T4: red before the fix.

        /// <summary>
        /// A vessel is identified by its registration details; the schema must not require an address or a geo.
        /// </summary>
        [Test]
        public void Vessel_WithoutAddressOrGeo_IsValid()
        {
            // Arrange
            string json = OpenTraceabilityTests.ReadTestData("gdst_location_vessel_registration_only.jsonld");

            // Act
            (bool isValid, List<(string Instance, string Path, string Keyword)> failures) = Validate(json);

            // Assert
            Assert.That(isValid, Is.True, Describe(failures));
        }

        /// <summary>
        /// A geofence travels as geo with a gs1:GeoShape, as the Core Module Master Data article shows.
        /// </summary>
        [Test]
        public void LandFacility_WithGeoShapePolygon_IsValid()
        {
            // Arrange
            string json = OpenTraceabilityTests.ReadTestData("gdst_location_land_facility_geoshape.jsonld");

            // Act
            (bool isValid, List<(string Instance, string Path, string Keyword)> failures) = Validate(json);

            // Assert
            Assert.That(isValid, Is.True, Describe(failures));
        }

        /// <summary>
        /// The geoFence array is not part of the module docs; a land facility carrying only it has no address and no geo.
        /// </summary>
        [Test]
        public void LandFacility_WithOnlyGeoFenceArray_IsInvalid()
        {
            // Arrange
            string json = OpenTraceabilityTests.ReadTestData("gdst_location_land_facility_geofence_array.jsonld");

            // Act
            (bool isValid, List<(string Instance, string Path, string Keyword)> failures) = Validate(json);

            // Assert
            Assert.That(isValid, Is.False, "A land facility with neither address nor geo must be rejected.");
            Assert.That(
                failures,
                Has.Some.Matches<(string Instance, string Path, string Keyword)>(f => f.Keyword == "required" && f.Path.Contains("/then/anyOf")),
                "The failure must be the address-or-geo rule for land facilities. " + Describe(failures));
            Assert.That(
                failures,
                Has.None.Matches<(string Instance, string Path, string Keyword)>(f => f.Instance.StartsWith("/geo")),
                "No failure may be reported under /geo. " + Describe(failures));
        }

        /// <summary>
        /// What the SDK serves for a land facility read from EPCIS master data with a geoFence attribute must validate.
        /// </summary>
        [Test]
        public void SdkLandFacilityWithEpcisGeoFence_SerializesToAValidLocation()
        {
            // Arrange
            var location = new GDSTLocation
            {
                GLN = new GLN("urn:gdst:example.org:location:loc:fish.farm"),
                LocationClassification = new List<GDSTClassification>
                {
                    new GDSTClassification { Type = "GDST", Value = "Land Facility" }
                },
                GeoFence = "[[-122.4194,37.7749],[-122.4194,37.7849],[-122.4094,37.7849],[-122.4194,37.7749]]"
            };

            // Act
            string json = OpenTraceabilityMappers.MasterData.GS1WebVocab.Map(location);
            (bool isValid, List<(string Instance, string Path, string Keyword)> failures) = Validate(json);

            // Assert
            Assert.That(isValid, Is.True, Describe(failures) + Environment.NewLine + json);
            Assert.That(failures, Is.Empty, Describe(failures));
        }

        // G1-G5: guards, green before and after the fix.

        [Test]
        public void LandFacility_WithoutAddressOrGeo_IsInvalid()
        {
            string json = OpenTraceabilityTests.ReadTestData("gdst_location_land_facility_no_address_no_geo.jsonld");

            (bool isValid, _) = Validate(json);

            Assert.That(isValid, Is.False, "A land facility needs an address or a geo.");
        }

        [Test]
        public void LandFacility_WithAddress_IsValid()
        {
            string json = OpenTraceabilityTests.ReadTestData("gdst_location_land_facility_address.jsonld");

            (bool isValid, List<(string Instance, string Path, string Keyword)> failures) = Validate(json);

            Assert.That(isValid, Is.True, Describe(failures));
        }

        [Test]
        public void LandFacility_WithGeoCoordinates_IsValid()
        {
            string json = OpenTraceabilityTests.ReadTestData("gdst_location_land_facility_geocoordinates.jsonld");

            (bool isValid, List<(string Instance, string Path, string Keyword)> failures) = Validate(json);

            Assert.That(isValid, Is.True, Describe(failures));
        }

        [Test]
        public void Vessel_WithAddress_IsValid()
        {
            string json = OpenTraceabilityTests.ReadTestData("gdst_location_vessel_address.jsonld");

            (bool isValid, List<(string Instance, string Path, string Keyword)> failures) = Validate(json);

            Assert.That(isValid, Is.True, Describe(failures));
        }

        [Test]
        public void Geo_WithUnknownType_IsInvalid()
        {
            string json = OpenTraceabilityTests.ReadTestData("gdst_location_land_facility_geo_unknown_type.jsonld");

            (bool isValid, _) = Validate(json);

            Assert.That(isValid, Is.False, "A geo whose @type is neither gs1:GeoCoordinates nor gs1:GeoShape must be rejected.");
        }

        // Helpers.

        /// <summary>
        /// Evaluates a document against LocationMasterData and returns the outcome with the failures that caused it:
        /// one entry per failing keyword, with the instance location and the evaluation path.
        /// </summary>
        private (bool IsValid, List<(string Instance, string Path, string Keyword)> Failures) Validate(string json)
        {
            using JsonDocument document = JsonDocument.Parse(json);

            EvaluationResults results = _locationSchema.Evaluate(
                document.RootElement,
                new EvaluationOptions { OutputFormat = OutputFormat.Hierarchical });

            var failures = new List<(string Instance, string Path, string Keyword)>();
            CollectFailures(results, anyAncestorValid: false, failures);

            return (results.IsValid, failures);
        }

        /// <summary>
        /// Keeps the failures that changed the outcome. A failing branch under a node that is valid (the losing side of
        /// an anyOf/oneOf, or a false if) did not reject the document and is left out.
        /// </summary>
        private static void CollectFailures(
            EvaluationResults node,
            bool anyAncestorValid,
            List<(string Instance, string Path, string Keyword)> failures)
        {
            if (node.Errors != null && node.Errors.Count > 0 && !anyAncestorValid)
            {
                foreach (KeyValuePair<string, string> error in node.Errors)
                {
                    failures.Add((node.InstanceLocation.ToString(), node.EvaluationPath.ToString(), error.Key));
                }
            }

            if (node.Details == null)
            {
                return;
            }

            foreach (EvaluationResults child in node.Details)
            {
                CollectFailures(child, anyAncestorValid || node.IsValid, failures);
            }
        }

        private static string Describe(List<(string Instance, string Path, string Keyword)> failures)
        {
            if (failures.Count == 0)
            {
                return "No failures.";
            }

            return "Failures: " + string.Join("; ", failures.Select(f => $"{f.Keyword} at instance '{f.Instance}' (schema {f.Path})"));
        }
    }
}
