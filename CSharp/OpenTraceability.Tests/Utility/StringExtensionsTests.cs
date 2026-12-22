using OpenTraceability.Utility;

namespace OpenTraceability.Tests.Utility
{
    [TestFixture]
    [Category("UnitTest")]
    public class StringExtensionsTests
    {
        [TestCase("eventTime", "eventTime")]
        [TestCase("extension/ilmd", "extension|ilmd")]
        [TestCase("baseExtension/eventID", "baseExtension|eventID")]
        [TestCase("{urn:gdst}productOwner", "{urn:gdst}productOwner")]
        [TestCase("{https://example.com/a/b}field", "{https://example.com/a/b}field")]
        [TestCase("extension/{https://x.org/p/q}item/sub", "extension|{https://x.org/p/q}item|sub")]
        [TestCase("a/{b/c}/d", "a|{b/c}|d")]
        [TestCase("", "")]
        [TestCase("/", "|")]
        [TestCase("a//b", "a||b")]
        [TestCase("{a}/{b/c}", "{a}|{b/c}")]
        public void SplitXPath_SplitsOnlyOnSlashesOutsideBraces(string name, string expected)
        {
            Assert.That(string.Join("|", name.SplitXPath()), Is.EqualTo(expected));
        }
    }
}
