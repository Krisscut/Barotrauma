// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Client;

using System.Xml.Linq;
using FluentAssertions;
using Xunit;
using EditorRef = Client::Barotrauma.EditorRef;
using EditorCommandSerializer = Client::Barotrauma.EditorCommandSerializer;

namespace TestProject.Shipyard;

public class EditorRefTests
{
    [Theory]
    [InlineData("12", 12, -1)]
    [InlineData("12:3", 12, 3)]
    [InlineData("65535:0", 65535, 0)]
    public void Parses(string text, int id, int component)
    {
        EditorRef.TryParse(text, out EditorRef r).Should().BeTrue();
        r.Should().Be(new EditorRef((ushort)id, component));
        r.ToString().Should().Be(text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("-1")]
    [InlineData("65536")]
    [InlineData("1:2:3")]
    [InlineData("1:")]
    [InlineData("1:-2")]
    public void RejectsMalformed(string? text)
    {
        EditorRef.TryParse(text, out _).Should().BeFalse();
    }

    [Fact]
    public void RefsAttribute_RoundTrips()
    {
        var refs = new[] { new EditorRef(12), new EditorRef(15, 2), new EditorRef(40) };
        var element = new XElement("transform", EditorCommandSerializer.RefsAttribute("receivers", refs));
        element.Attribute("receivers")!.Value.Should().Be("12 15:2 40");
        EditorCommandSerializer.ReadRefs(element, "receivers").Should().Equal(refs);
    }

    [Fact]
    public void ReadRefs_MissingOrMalformed_IsNull()
    {
        EditorCommandSerializer.ReadRefs(new XElement("x"), "receivers").Should().BeNull();
        EditorCommandSerializer.ReadRefs(new XElement("x", new XAttribute("receivers", "1 a")), "receivers").Should().BeNull();
    }

    [Fact]
    public void UnknownElement_DeserializesToNull()
    {
        EditorCommandSerializer.Deserialize(new XElement("nothing"), null!).Should().BeNull();
    }
}
