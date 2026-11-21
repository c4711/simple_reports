using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;
using System.Xml.Schema;

namespace SimpleReports.Definition
{
    /// <summary>
    /// The embedded XSD (architecture §4) and the per-element facts the reader takes from it:
    /// allowed attributes, required attributes, enumerations and allowed children. The reader uses
    /// these to report problems with English, actionable messages; full XSD validation runs
    /// afterwards as a backstop. Built once per process; immutable.
    /// </summary>
    public static class ReportSchema
    {
        public const string Namespace = "urn:simplereports:v1";

        private const string ResourceName = "SimpleReports.Definition.simplereports-v1.xsd";

        private static readonly Lazy<string> TextValue = new Lazy<string>(ReadResource);
        private static readonly Lazy<IReadOnlyDictionary<string, SchemaElement>> ElementsValue = new Lazy<IReadOnlyDictionary<string, SchemaElement>>(BuildElements);

        /// <summary>The XSD text, as printed by <c>sr schema</c>.</summary>
        public static string Text => TextValue.Value;

        /// <summary>A new compiled schema set (XmlSchemaSet is not thread-safe, so every caller gets its own).</summary>
        public static XmlSchemaSet CreateSchemaSet()
        {
            var set = new XmlSchemaSet { XmlResolver = null };
            using (var reader = XmlReader.Create(new StringReader(Text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                set.Add(Namespace, reader);
            set.Compile();
            return set;
        }

        /// <summary>Facts about the element <paramref name="name"/> inside <paramref name="parent"/> ("" for the root), or null if it is not allowed there.</summary>
        internal static SchemaElement? Element(string parent, string name) =>
            ElementsValue.Value.TryGetValue(parent + "/" + name, out SchemaElement? e) ? e : null;

        /// <summary>Every (parent/element) context the schema declares; used by the sync test (T-DEF-01).</summary>
        internal static IReadOnlyDictionary<string, SchemaElement> AllElements => ElementsValue.Value;

        private static string ReadResource()
        {
            using (Stream? stream = typeof(ReportSchema).GetTypeInfo().Assembly.GetManifestResourceStream(ResourceName))
            {
                if (stream == null) throw new InvalidOperationException("Embedded schema " + ResourceName + " not found.");
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    return reader.ReadToEnd();
            }
        }

        private static IReadOnlyDictionary<string, SchemaElement> BuildElements()
        {
            XmlSchemaSet set = CreateSchemaSet();
            var result = new Dictionary<string, SchemaElement>(StringComparer.Ordinal);
            foreach (XmlSchemaElement root in set.GlobalElements.Values.Cast<XmlSchemaElement>())
                Visit("", root, result);
            return result;
        }

        private static void Visit(string parent, XmlSchemaElement element, Dictionary<string, SchemaElement> result)
        {
            string key = parent + "/" + element.QualifiedName.Name;
            if (result.ContainsKey(key)) return;

            var attributes = new Dictionary<string, SchemaAttribute>(StringComparer.Ordinal);
            var children = new List<XmlSchemaElement>();
            bool text = false;
            if (element.ElementSchemaType is XmlSchemaComplexType complex)
            {
                foreach (XmlSchemaAttribute a in complex.AttributeUses.Values.Cast<XmlSchemaAttribute>())
                    attributes[a.QualifiedName.Name] = new SchemaAttribute(a.QualifiedName.Name, a.Use == XmlSchemaUse.Required, Enumeration(a.AttributeSchemaType));
                Collect(complex.ContentTypeParticle, children);
                text = complex.IsMixed || complex.ContentType == XmlSchemaContentType.TextOnly;
            }
            else
            {
                text = true;
            }

            result[key] = new SchemaElement(element.QualifiedName.Name, attributes, children.Select(c => c.QualifiedName.Name).Distinct().ToArray(), text);
            foreach (XmlSchemaElement child in children)
                Visit(element.QualifiedName.Name, child, result);
        }

        private static void Collect(XmlSchemaParticle? particle, List<XmlSchemaElement> children)
        {
            switch (particle)
            {
                case XmlSchemaElement e:
                    children.Add(e);
                    break;
                case XmlSchemaGroupBase group:
                    foreach (XmlSchemaObject item in group.Items)
                        Collect(item as XmlSchemaParticle, children);
                    break;
                case XmlSchemaGroupRef groupRef:
                    Collect(groupRef.Particle, children);
                    break;
            }
        }

        private static IReadOnlyList<string>? Enumeration(XmlSchemaSimpleType? type)
        {
            if (!(type?.Content is XmlSchemaSimpleTypeRestriction restriction)) return null;
            string[] values = restriction.Facets.OfType<XmlSchemaEnumerationFacet>().Select(f => f.Value!).ToArray();
            return values.Length == 0 ? null : values;
        }
    }

    /// <summary>An element declaration in one parent context.</summary>
    internal sealed class SchemaElement
    {
        public SchemaElement(string name, IReadOnlyDictionary<string, SchemaAttribute> attributes, IReadOnlyList<string> children, bool allowsText)
        {
            Name = name;
            Attributes = attributes;
            Children = children;
            AllowsText = allowsText;
        }

        public string Name { get; }
        public IReadOnlyDictionary<string, SchemaAttribute> Attributes { get; }
        public IReadOnlyList<string> Children { get; }
        public bool AllowsText { get; }
    }

    internal sealed class SchemaAttribute
    {
        public SchemaAttribute(string name, bool required, IReadOnlyList<string>? values)
        {
            Name = name;
            Required = required;
            Values = values;
        }

        public string Name { get; }
        public bool Required { get; }

        /// <summary>The allowed values of an enumeration, or null.</summary>
        public IReadOnlyList<string>? Values { get; }
    }
}
