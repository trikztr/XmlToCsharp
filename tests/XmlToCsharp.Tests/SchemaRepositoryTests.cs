using System.Xml.Linq;

namespace XmlToCsharp.Tests;

public sealed class SchemaRepositoryTests
{
    [Fact]
    public void ObserveElementTracksAttributesTextAndRepeatingChildren()
    {
        var xml = XElement.Parse(
            """
            <invoice id="A-1">
              <line sku="ABC">One</line>
              <line sku="DEF">Two</line>
            </invoice>
            """
        );
        var repository = new global::SchemaRepository();

        repository.ObserveElement(xml);

        var invoice = repository.Elements["|invoice"];
        var line = repository.Elements["|line"];

        Assert.Contains("id", invoice.Attributes);
        Assert.True(invoice.Children[XName.Get("line")].CanRepeat);
        Assert.Contains("sku", line.Attributes);
        Assert.True(line.CanHaveText);
    }
}
