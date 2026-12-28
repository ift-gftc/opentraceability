using System.Net;
using System.Text;
using OpenTraceability.Mappers;
using OpenTraceability.Models.Events;
using OpenTraceability.Queries;
using OpenTraceability.Utility;

namespace OpenTraceability.Tests.Events
{
    /// <summary>
    /// A document's @context is attacker-controlled input. Reading or writing a document must not make
    /// the process fetch arbitrary URLs listed there (SSRF from any sender of an EPCIS document).
    /// </summary>
    [TestFixture]
    [Category("UnitTest")]
    public class JsonLdContextFetchTests
    {
        /// <summary>
        /// Stands in for an internal address the sender should never reach. Requests under /internal/
        /// are counted. When an events body is given, /events answers it, so the same listener can play
        /// a remote EPCIS query server whose response names the internal address.
        /// </summary>
        private sealed class CountingServer : IDisposable
        {
            private readonly HttpListener _listener = new HttpListener();
            private readonly string? _eventsBody;
            private int _internalHits;

            public int Port { get; }
            public string InternalUrl { get; }
            public int InternalHits => Volatile.Read(ref _internalHits);

            public CountingServer(Func<string, string>? eventsBody = null)
            {
                Port = new Random().Next(20000, 40000);
                // A unique path per run defeats the static context cache.
                InternalUrl = $"http://localhost:{Port}/internal/{Guid.NewGuid():N}";
                _eventsBody = eventsBody?.Invoke(InternalUrl);

                _listener.Prefixes.Add($"http://localhost:{Port}/");
                _listener.Start();
                _ = Task.Run(ServeAsync);
            }

            private async Task ServeAsync()
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext ctx;
                    try { ctx = await _listener.GetContextAsync(); }
                    catch { break; }

                    string path = ctx.Request.Url?.AbsolutePath ?? string.Empty;
                    string body;
                    if (_eventsBody != null && path.StartsWith("/events"))
                    {
                        body = _eventsBody;
                        ctx.Response.ContentType = "application/json";
                    }
                    else
                    {
                        if (path.StartsWith("/internal/"))
                        {
                            Interlocked.Increment(ref _internalHits);
                        }

                        // Answer with a valid context so a fetching mapper carries on and the test reaches its assertion.
                        body = "{\"@context\":{\"ex\":\"http://example.com/\"}}";
                        ctx.Response.ContentType = "application/ld+json";
                    }

                    byte[] bytes = Encoding.UTF8.GetBytes(body);
                    await ctx.Response.OutputStream.WriteAsync(bytes);
                    ctx.Response.Close();
                }
            }

            public void Dispose()
            {
                _listener.Stop();
                _listener.Close();
            }
        }

        private static string WithExtraContext(string json, string url)
        {
            return json.Replace("\"@context\": [", "\"@context\": [\"" + url + "\",");
        }

        [Test]
        public void JsonMapper_DoesNotFetchUrlsListedInTheDocumentContext()
        {
            // Arrange
            using var server = new CountingServer();
            string json = WithExtraContext(OpenTraceabilityTests.ReadTestData("object_event_all_possible_fields.jsonld"), server.InternalUrl);

            // Act
            EPCISDocument doc = OpenTraceabilityMappers.EPCISDocument.JSON.Map(json);

            // Assert
            Assert.That(doc.Events, Has.Count.GreaterThan(0), "The document was not parsed.");
            Assert.That(server.InternalHits, Is.EqualTo(0), "The mapper fetched a URL taken from the document's @context.");
        }

        [Test]
        public void JsonMapper_DoesNotFetchUrlsListedInDocumentContexts_WhenWriting()
        {
            // Arrange: read the unmodified fixture, then add the URL the way a read document carries it.
            using var server = new CountingServer();
            EPCISDocument doc = OpenTraceabilityMappers.EPCISDocument.JSON.Map(OpenTraceabilityTests.ReadTestData("object_event_all_possible_fields.jsonld"));
            doc.Contexts.Add(server.InternalUrl);

            // Act
            string output = OpenTraceabilityMappers.EPCISDocument.JSON.Map(doc);

            // Assert
            Assert.That(output, Does.Contain(server.InternalUrl), "The writer dropped the context URL instead of writing it back.");
            Assert.That(server.InternalHits, Is.EqualTo(0), "The writer fetched a URL taken from the document's contexts.");
        }

        [Test]
        public async Task QueryEvents_DoesNotFetchUrlsListedInTheResponseContext()
        {
            // Arrange: the listener plays a remote EPCIS server whose response names an internal address.
            string template = OpenTraceabilityTests.ReadTestData("EPCISQUERYDOCUMENT_advanced_1.jsonld");
            using var server = new CountingServer(internalUrl => WithExtraContext(template, internalUrl));

            var options = new EPCISQueryInterfaceOptions
            {
                URL = new Uri($"http://localhost:{server.Port}/"),
                Version = EPCISVersion.V2,
                Format = EPCISDataFormat.JSON
            };
            using var client = new HttpClient();

            // Act
            EPCISQueryResults results = await EPCISTraceabilityResolver.QueryEvents(options, new EPCISQueryParameters(), client);

            // Assert
            Assert.That(results.Errors, Is.Empty, "The query response was not read.");
            Assert.That(results.Document?.Events, Has.Count.GreaterThan(0), "The query response was not parsed.");
            Assert.That(server.InternalHits, Is.EqualTo(0), "Reading a query response fetched a URL taken from its @context.");
        }

        [TestCase("https://ref.gs1.org/standards/epcis/epcis-context.jsonld")]
        [TestCase("https://gs1.github.io/EPCIS/epcis-context.jsonld")]
        [TestCase("https://ref.gs1.org/standards/epcis/2.0.0/epcis-context.jsonld")]
        public async Task GS1ContextUrls_ResolveToTheEmbeddedContext(string url)
        {
            // Arrange
            var expected = JsonContextHelper.ScrapeNamespaces(
                await JsonContextHelper.GetJsonLDContextAsync("https://ref.gs1.org/standards/epcis/epcis-context.jsonld"));

            // Act
            var actual = JsonContextHelper.ScrapeNamespaces(await JsonContextHelper.GetJsonLDContextAsync(url));

            // Assert
            Assert.That(actual, Is.EquivalentTo(expected));
            Assert.That(actual.Keys, Does.Contain("epcis").And.Contain("cbv"));
        }
    }
}
