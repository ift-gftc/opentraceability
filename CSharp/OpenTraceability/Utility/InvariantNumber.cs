using Newtonsoft.Json.Linq;
using System.Globalization;
using System.Xml;

namespace OpenTraceability.Utility
{
    /// <summary>
    /// Conversions between <see cref="double"/> and text for EPCIS XML, EPCIS JSON and GS1 Web Vocab, which
    /// always use the invariant dot as decimal separator whatever the culture of the current process.
    /// The culture-sensitive overloads of double.Parse, Convert.ToDouble, double.ToString and
    /// JToken.ToString read "12.5" as 125 and write 12.5 as "12,5" on a host whose culture uses a comma.
    /// </summary>
    internal static class InvariantNumber
    {
        /// <summary>
        /// Parses a number written with a dot. NumberStyles.Float accepts a sign, a decimal point, an exponent
        /// and surrounding whitespace, and rejects a thousands separator, so "12,5" throws instead of becoming 125.
        /// </summary>
        public static double ParseDouble(string text)
        {
            return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Reads a JSON token as a number. Newtonsoft converts numeric and string tokens with the invariant culture.
        /// </summary>
        public static double ParseDouble(JToken token)
        {
            return token.Value<double>();
        }

        /// <summary>
        /// Formats a number with a dot, exactly as XElement and XAttribute format a double (XmlConvert).
        /// </summary>
        public static string ToText(double value)
        {
            return XmlConvert.ToString(value);
        }

        /// <summary>
        /// ToString() for values that may be a double: a double is formatted with a dot, anything else as before.
        /// </summary>
        public static string? ToText(object? value)
        {
            return value is double d ? ToText(d) : value?.ToString();
        }

        /// <summary>
        /// The text of a JSON value token. A numeric token is formatted with the invariant culture (JValue.ToString()
        /// uses the current one); every other token, dates and strings included, keeps JToken.ToString(). Null is empty.
        /// </summary>
        public static string ValueText(JToken? token)
        {
            if (token == null)
            {
                return string.Empty;
            }
            if (token is JValue value && (value.Type == JTokenType.Float || value.Type == JTokenType.Integer))
            {
                return value.ToString(CultureInfo.InvariantCulture);
            }
            return token.ToString();
        }
    }
}
