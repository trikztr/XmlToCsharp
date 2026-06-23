using System.Text;
using System.Xml.Linq;

if (args.Length == 0)
{
    Console.Error.WriteLine(
        "Usage: XmlToCsharp <xmlFile1> [xmlFile2 ...] [-o out.cs] [-n Namespace]"
    );
    return;
}

var xmlPaths = new List<string>();
string outPath = "Generated.cs";
string ns = "Generated.Xml";

for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "-o" && i + 1 < args.Length)
    {
        outPath = args[++i];
        continue;
    }
    if (args[i] == "-n" && i + 1 < args.Length)
    {
        ns = args[++i];
        continue;
    }
    xmlPaths.Add(args[i]);
}

foreach (var p in xmlPaths)
{
    if (!File.Exists(p))
    {
        Console.Error.WriteLine($"File not found: {p}");
        return;
    }
}

var repo = new SchemaRepository();

foreach (var path in xmlPaths)
{
    var doc = XDocument.Load(path, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
    if (doc.Root == null)
        continue;

    repo.ObserveElement(doc.Root);
}

var code = CSharpEmitter.Emit(ns, repo);
File.WriteAllText(outPath, code, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
Console.WriteLine($"Wrote: {outPath}");
return;

internal sealed class SchemaRepository
{
    // Key by expanded name (namespace + local name) to avoid collisions.
    private readonly Dictionary<string, ElementDef> _elements = [];

    public IReadOnlyDictionary<string, ElementDef> Elements => _elements;

    public ElementDef GetOrCreate(XName name)
    {
        var key = KeyOf(name);
        if (!_elements.TryGetValue(key, out var def))
        {
            def = new ElementDef(name);
            _elements[key] = def;
        }
        return def;
    }

    public void ObserveElement(XElement el)
    {
        var def = GetOrCreate(el.Name);

        // Attributes
        foreach (var a in el.Attributes())
        {
            if (a.IsNamespaceDeclaration)
                continue;
            def.Attributes.Add(a.Name.LocalName);
        }

        // Text content
        var hasText = el.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value));
        if (hasText)
            def.CanHaveText = true;

        // Child elements
        var groupedChildren = el.Elements().GroupBy(c => c.Name);
        foreach (var grp in groupedChildren)
        {
            var childName = grp.Key;
            var count = grp.Count();

            // Observe child structure recursively
            foreach (var childEl in grp)
                ObserveElement(childEl);

            def.Children.TryGetValue(childName, out var childInfo);
            childInfo ??= new ChildInfo(childName);

            childInfo.Seen = true;
            if (count > 1)
                childInfo.CanRepeat = true;
            // If it appears at least once, it can be optional in unioned schema.
            // (We don't force [Required] in XmlSerializer anyway.)
            def.Children[childName] = childInfo;
        }

        // Also traverse descendants to ensure all nested types get observed.
        // (Already handled via recursion above for direct children; this is extra safety for mixed nodes.)
        foreach (var child in el.Elements())
            ObserveElement(child);
    }

    public static string KeyOf(XName name) => $"{name.NamespaceName}|{name.LocalName}";
}

internal sealed class ElementDef(XName name)
{
    public XName Name { get; } = name;
    public HashSet<string> Attributes { get; } = [with(StringComparer.Ordinal)];
    public Dictionary<XName, ChildInfo> Children { get; } = [];
    public bool CanHaveText { get; set; }
}

internal sealed class ChildInfo(XName name)
{
    public XName Name { get; } = name;
    public bool Seen { get; set; }
    public bool CanRepeat { get; set; }
}

internal static class CSharpEmitter
{
    private static readonly HashSet<string> CSharpKeywords =
    [
        with(StringComparer.Ordinal),
        "abstract",
        "as",
        "base",
        "bool",
        "break",
        "byte",
        "case",
        "catch",
        "char",
        "checked",
        "class",
        "const",
        "continue",
        "decimal",
        "default",
        "delegate",
        "do",
        "double",
        "else",
        "enum",
        "event",
        "explicit",
        "extern",
        "false",
        "finally",
        "fixed",
        "float",
        "for",
        "foreach",
        "goto",
        "if",
        "implicit",
        "in",
        "int",
        "interface",
        "internal",
        "is",
        "lock",
        "long",
        "namespace",
        "new",
        "null",
        "object",
        "operator",
        "out",
        "override",
        "params",
        "private",
        "protected",
        "public",
        "readonly",
        "ref",
        "return",
        "sbyte",
        "sealed",
        "short",
        "sizeof",
        "stackalloc",
        "static",
        "string",
        "struct",
        "switch",
        "this",
        "throw",
        "true",
        "try",
        "typeof",
        "uint",
        "ulong",
        "unchecked",
        "unsafe",
        "ushort",
        "using",
        "virtual",
        "void",
        "volatile",
        "while",
    ];

    public static string Emit(string targetNamespace, SchemaRepository repo)
    {
        // Deterministic ordering
        var defs = repo
            .Elements.Values.OrderBy(d => d.Name.NamespaceName, StringComparer.Ordinal)
            .ThenBy(d => d.Name.LocalName, StringComparer.Ordinal)
            .ToList();

        // Map element key -> class name
        var classNames = BuildClassNameMap(repo);

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using System.Xml.Serialization;");
        sb.AppendLine();
        sb.AppendLine($"namespace {targetNamespace};");
        sb.AppendLine();

        foreach (var def in defs)
        {
            var key = SchemaRepository.KeyOf(def.Name);
            var className = classNames[key];

            // XmlRoot: include namespace if present
            if (!string.IsNullOrEmpty(def.Name.NamespaceName))
            {
                sb.AppendLine(
                    $@"[XmlType(TypeName = ""{Escape(def.Name.LocalName)}"", Namespace = ""{Escape(def.Name.NamespaceName)}"")]"
                );
                sb.AppendLine(
                    $@"[XmlRoot(ElementName = ""{Escape(def.Name.LocalName)}"", Namespace = ""{Escape(def.Name.NamespaceName)}"")]"
                );
            }
            else
            {
                sb.AppendLine($@"[XmlType(TypeName = ""{Escape(def.Name.LocalName)}"")]");
                sb.AppendLine($@"[XmlRoot(ElementName = ""{Escape(def.Name.LocalName)}"")]");
            }

            sb.AppendLine($"public partial class {className}");
            sb.AppendLine("{");

            // Attributes -> string (safe default)
            foreach (var attr in def.Attributes.OrderBy(a => a, StringComparer.Ordinal))
            {
                var propName = ToPascalIdentifier(attr);
                sb.AppendLine($@"    [XmlAttribute(AttributeName = ""{Escape(attr)}"")]");
                sb.AppendLine($"    public string? {propName} {{ get; set; }}");
                sb.AppendLine();
            }

            // Children
            foreach (
                var child in def
                    .Children.Values.OrderBy(c => c.Name.NamespaceName, StringComparer.Ordinal)
                    .ThenBy(c => c.Name.LocalName, StringComparer.Ordinal)
            )
            {
                var childKey = SchemaRepository.KeyOf(child.Name);
                var childClass = classNames[childKey];

                var childPropName = ToPascalIdentifier(child.Name.LocalName);
                var elementName = child.Name.LocalName;

                if (child.CanRepeat)
                {
                    // List<T>
                    sb.AppendLine($@"    [XmlElement(ElementName = ""{Escape(elementName)}"")]");
                    sb.AppendLine(
                        $"    public List<{childClass}> {childPropName} {{ get; set; }} = new();"
                    );
                    sb.AppendLine();
                }
                else
                {
                    // Single
                    sb.AppendLine($@"    [XmlElement(ElementName = ""{Escape(elementName)}"")]");
                    sb.AppendLine($"    public {childClass}? {childPropName} {{ get; set; }}");
                    sb.AppendLine();
                }
            }

            // Text value if mixed content observed
            if (def.CanHaveText)
            {
                sb.AppendLine("    [XmlText]");
                sb.AppendLine("    public string? Value { get; set; }");
                sb.AppendLine();
            }

            sb.AppendLine("}");
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static Dictionary<string, string> BuildClassNameMap(SchemaRepository repo)
    {
        // Base name from local name, disambiguate collisions by namespace hash suffix.
        var temp = new Dictionary<string, string>();
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (
            var def in repo.Elements.Values.OrderBy(
                d => SchemaRepository.KeyOf(d.Name),
                StringComparer.Ordinal
            )
        )
        {
            var key = SchemaRepository.KeyOf(def.Name);
            var baseName = ToPascalIdentifier(def.Name.LocalName);

            var name = baseName;
            if (used.Contains(name))
            {
                // disambiguate using namespace hash (stable)
                var suffix = ShortStableHash(def.Name.NamespaceName);
                name = $"{baseName}_{suffix}";
            }

            // If still collides (rare), add incremental
            var i = 2;
            while (used.Contains(name))
            {
                name = $"{baseName}_{i++}";
            }

            used.Add(name);
            temp[key] = name;
        }

        return temp;
    }

    private static string ToPascalIdentifier(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Unnamed";

        // Split on non-alnum and capitalize parts
        var parts = new List<string>();
        var current = new StringBuilder();

        foreach (var ch in raw)
        {
            if (char.IsLetterOrDigit(ch))
                current.Append(ch);
            else if (current.Length > 0)
            {
                parts.Add(current.ToString());
                current.Clear();
            }
        }
        if (current.Length > 0)
            parts.Add(current.ToString());

        if (parts.Count == 0)
            parts.Add("Item");

        var sb = new StringBuilder();
        foreach (var p in parts)
        {
            if (p.Length == 0)
                continue;
            sb.Append(char.ToUpperInvariant(p[0]));
            if (p.Length > 1)
                sb.Append(p.AsSpan(1));
        }

        var ident = sb.ToString();
        if (!char.IsLetter(ident[0]) && ident[0] != '_')
            ident = "_" + ident;

        if (CSharpKeywords.Contains(ident))
            ident = "@" + ident;

        return ident;
    }

    private static string ShortStableHash(string s)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (var ch in s ?? "")
            {
                hash ^= ch;
                hash *= 16777619;
            }
            return (hash % 100000).ToString("D5");
        }
    }

    private static string Escape(string s) => s.Replace("\"", "\\\"");
}
