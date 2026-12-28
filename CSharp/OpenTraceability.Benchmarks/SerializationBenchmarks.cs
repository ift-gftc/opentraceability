using BenchmarkDotNet.Attributes;
using OpenTraceability.Mappers;
using OpenTraceability.Models.Events;

namespace OpenTraceability.Benchmarks
{
    /// <summary>
    /// Measures reading and writing the same EPCIS 2.0 document as XML and as JSON-LD.
    /// </summary>
    [MemoryDiagnoser]
    public class SerializationBenchmarks
    {
        private EPCISDocument _document = null!;
        private string _xml = string.Empty;
        private string _json = string.Empty;
        private Dictionary<string, string> _namespaces = new Dictionary<string, string>();
        private List<string> _contexts = new List<string>();

        [Params(100, 1_000, 10_000)]
        public int Size { get; set; }

        [GlobalSetup]
        public void Setup()
        {
            OpenTraceability.Setup.Initialize();
            OpenTraceability.GDST.Setup.Initialize();

            (_document, _xml, _json) = DocumentGenerator.Generate(Size);
            _namespaces = new Dictionary<string, string>(_document.Namespaces);
            _contexts = new List<string>(_document.Contexts);

            // Reading both texts back also loads the schemas before the warmup starts.
            Check("XML", OpenTraceabilityMappers.EPCISDocument.XML.Map(_xml));
            Check("JSON-LD", OpenTraceabilityMappers.EPCISDocument.JSON.Map(_json));

            // A second write of the same document must give the same text as the first one.
            if (WriteXml(true) != _xml || WriteJson(true).GetAwaiter().GetResult() != _json)
            {
                throw new InvalidOperationException("Writing the same document twice gave a different text.");
            }
        }

        [Benchmark]
        public EPCISDocument ReadXml()
        {
            return OpenTraceabilityMappers.EPCISDocument.XML.Map(_xml);
        }

        [Benchmark]
        [Arguments(true)]
        [Arguments(false)]
        public string WriteXml(bool checkSchema)
        {
            RestoreNamespaces();
            return OpenTraceabilityMappers.EPCISDocument.XML.Map(_document, checkSchema);
        }

        [Benchmark]
        public Task<EPCISDocument> ReadJson()
        {
            return OpenTraceabilityMappers.EPCISDocument.JSON.MapAsync(_json);
        }

        [Benchmark]
        [Arguments(true)]
        [Arguments(false)]
        public Task<string> WriteJson(bool checkSchema)
        {
            RestoreNamespaces();
            return OpenTraceabilityMappers.EPCISDocument.JSON.MapAsync(_document, checkSchema);
        }

        /// <summary>
        /// Writing JSON-LD removes from the document the namespaces that its contexts already define, and a second write of the
        /// same document then fails. Every write starts from the namespaces and contexts the document had when it was read.
        /// </summary>
        private void RestoreNamespaces()
        {
            _document.Namespaces = new Dictionary<string, string>(_namespaces);
            _document.Contexts = new List<string>(_contexts);
        }

        private void Check(string format, EPCISDocument readBack)
        {
            if (readBack.Events.Count != Size)
            {
                throw new InvalidOperationException($"The {format} document has {readBack.Events.Count} events instead of {Size}.");
            }

            if (CountByType(readBack) != CountByType(_document))
            {
                throw new InvalidOperationException($"The {format} document has events by type {CountByType(readBack)} instead of {CountByType(_document)}.");
            }
        }

        private static string CountByType(EPCISDocument document)
        {
            return string.Join(", ", document.Events
                .GroupBy(e => e.EventType)
                .OrderBy(g => g.Key)
                .Select(g => $"{g.Key}={g.Count()}"));
        }
    }
}
