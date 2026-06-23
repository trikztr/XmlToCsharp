using System.Xml.Linq;

namespace XmlToCsharp.Tests;

public sealed class CSharpEmitterTests
{
    [Fact]
    public void EmitGeneratesSerializableTypesForObservedXml()
    {
        var repository = new global::SchemaRepository();
        repository.ObserveElement(
            XElement.Parse(
                """
                <invoice id="A-1">
                  <line sku="ABC">One</line>
                  <line sku="DEF">Two</line>
                </invoice>
                """
            )
        );

        var code = global::CSharpEmitter.Emit("Generated.Xml", repository);

        Assert.Contains("namespace Generated.Xml;", code);
        Assert.Contains("public partial class Invoice", code);
        Assert.Contains("""[XmlAttribute(AttributeName = "id")]""", code);
        Assert.Contains("public List<Line> Line { get; set; } = new();", code);
        Assert.Contains("""[XmlText]""", code);
        Assert.Contains("public string? Value { get; set; }", code);
    }
}
