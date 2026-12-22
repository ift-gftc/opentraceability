using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenTraceability.Interfaces;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace OpenTraceability.Models.Events.KDEs
{
    public class EventKDEObject : EventKDEBase, IEventKDE
    {
        private XElement? _xml = null;
        private JToken? _json = null;

        private Dictionary<string, string> _jsonNamespaces = new Dictionary<string, string>();

        internal void SetJsonNamespaces(Dictionary<string, string> namespaces)
        {
            _jsonNamespaces = namespaces;
        }

        internal IEnumerable<XElement> GetXmlElements()
        {
            if (_xml != null)
            {
                return new[] { _xml };
            }
            if (_json == null)
            {
                return Enumerable.Empty<XElement>();
            }
            return ToElements((XNamespace)Namespace + Name, _json);
        }

        private IEnumerable<XElement> ToElements(XName name, JToken token)
        {
            if (token is JArray array)
            {
                return array.SelectMany(item => ToElements(name, item)).ToList();
            }
            if (token is JObject obj)
            {
                XElement x = new XElement(name);
                foreach (JProperty p in obj.Properties().Where(p => !p.Name.StartsWith("@")))
                {
                    x.Add(ToElements(ResolveName(p.Name), p.Value));
                }
                return new[] { x };
            }
            return new[] { new XElement(name, ToText(token)) };
        }

        private XName ResolveName(string key)
        {
            int colon = key.IndexOf(':');
            if (colon < 0)
            {
                return XmlConvert.EncodeLocalName(key);
            }
            string prefix = key.Substring(0, colon);
            if (!_jsonNamespaces.TryGetValue(prefix, out string ns))
            {
                throw new Exception($"The extension field {Name} has a key '{key}' whose prefix '{prefix}' is not a known namespace.");
            }
            return (XNamespace)ns + key.Substring(colon + 1);
        }

        private static string ToText(JToken token)
        {
            if (token.Type == JTokenType.Null) return string.Empty;
            if (token.Type == JTokenType.String) return (string)token!;
            if (token.Type == JTokenType.Boolean) return ((bool)token) ? "true" : "false";
            return JsonConvert.DeserializeObject<string>(token.ToString(Newtonsoft.Json.Formatting.None), new JsonSerializerSettings { DateParseHandling = DateParseHandling.None }) ?? string.Empty;
        }

        public Type ValueType => typeof(object);
        public object? Value
        {
            get
            {
                if (_xml != null)
                {
                    return _xml;
                }
                else
                {
                    return _json;
                }
            }
        }

        internal EventKDEObject()
        {

        }

        public EventKDEObject(string ns, string name)
        {
            this.Namespace = ns;
            this.Name = name;
        }

        public void SetFromJson(JToken json)
        {
            _xml = null;
            _json = json;
        }

        public JToken? GetJson()
        {
            try
            {
                if (_xml != null)
                {
                    // convert _xml to JObject
                    using (XmlReader xmlReader = _xml.CreateReader())
                    {
                        XmlDocument xmlDoc = new XmlDocument();
                        xmlDoc.Load(xmlReader);

                        var j = Newtonsoft.Json.JsonConvert.SerializeXmlNode(xmlDoc, Newtonsoft.Json.Formatting.Indented, true);
                        return JToken.Parse(j);
                    }
                }
                else if (_json != null)
                {
                    return _json;
                }
                else
                {
                    return null;
                }
            }
            catch (Exception ex)
            {
                OTLogger.Error(ex);
                return null;
            }
        }

        public void SetFromXml(XElement xml)
        {
            _xml = xml;
            _json = null;
        }

        /// <summary>
        /// Returns the value as XML. A JSON array gives several elements; this returns the first.
        /// </summary>
        public XElement? GetXml()
        {
            return GetXmlElements().FirstOrDefault();
        }
    }
}
