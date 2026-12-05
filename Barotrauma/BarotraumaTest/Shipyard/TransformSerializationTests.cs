// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Client;

using System.Globalization;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.Xna.Framework;
using Xunit;
using EditorCommandSerializer = Client::Barotrauma.EditorCommandSerializer;
using IEditorEntityResolver = Client::Barotrauma.IEditorEntityResolver;

namespace TestProject.Shipyard;

public class TransformSerializationTests
{
    private sealed class EmptyWorld : IEditorEntityResolver
    {
        public Client::Barotrauma.Entity? FindEntity(ushort id) => null;
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1.5f)]
    [InlineData(-0.1f)]
    [InlineData(123456.789f)]
    [InlineData(1e-7f)]
    public void FloatsRoundTripExactly(float value)
    {
        EditorCommandSerializer.TryParseFloat(EditorCommandSerializer.FormatFloat(value), out float back).Should().BeTrue();
        back.Should().Be(value);
    }

    [Fact]
    public void FormattingIgnoresCurrentCulture()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            EditorCommandSerializer.FormatFloat(1.5f).Should().Be("1.5");
            EditorCommandSerializer.FormatVector(new Vector2(1.5f, -2f)).Should().Be("1.5,-2");
            EditorCommandSerializer.TryParseFloat("1.5", out float f).Should().BeTrue();
            f.Should().Be(1.5f);
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("1,2,3")]
    [InlineData("a,b")]
    [InlineData("NaN,1")]
    [InlineData("1,Infinity")]
    public void RejectsMalformedVector(string? text)
    {
        EditorCommandSerializer.TryParseVector(text, out _).Should().BeFalse();
    }

    [Fact]
    public void VectorListsRoundTrip()
    {
        var nodes = new[] { new Vector2(1, 2), new Vector2(-3.25f, 4) };
        string text = EditorCommandSerializer.FormatVectors(nodes);
        text.Should().Be("1,2;-3.25,4");
        EditorCommandSerializer.TryParseVectors(text, out var back).Should().BeTrue();
        back.Should().Equal(nodes);
        EditorCommandSerializer.TryParseVectors("", out var empty).Should().BeTrue();
        empty.Should().BeEmpty();
        EditorCommandSerializer.TryParseVectors("1,2;", out _).Should().BeFalse();
    }

    [Fact]
    public void RectsRoundTrip()
    {
        var rects = new[] { new Rectangle(-10, 20, 30, 40), new Rectangle(0, 0, 1, 1) };
        string text = EditorCommandSerializer.FormatRects(rects);
        text.Should().Be("-10,20,30,40 0,0,1,1");
        EditorCommandSerializer.TryParseRects(text, out var back).Should().BeTrue();
        back.Should().Equal(rects);
    }

    [Theory]
    [InlineData("1,2,3")]
    [InlineData("1,2,3,x")]
    [InlineData("1.5,2,3,4")]
    public void RejectsMalformedRects(string text)
    {
        EditorCommandSerializer.TryParseRects(text, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("<transform/>")]
    [InlineData("<transform resized='true' receivers='1 2' new='0,0,1,1' old='0,0,1,1'/>")]  // counts differ
    [InlineData("<transform resized='maybe' receivers='1' new='0,0,1,1' old='0,0,1,1'/>")]
    [InlineData("<transform resized='false' receivers='x' new='0,0,1,1' old='0,0,1,1'/>")]
    [InlineData("<transform resized='false' receivers='1' new='0,0,1,1' old='0,0,1,1'/>")]  // entity 1 does not exist
    [InlineData("<transformtool/>")]
    [InlineData("<transformtool pivot='0,0' wirepivot='0,0'/>")]  // no entities
    [InlineData("<transformtool pivot='0,0' wirepivot='0,0'><entity ref='1' scale='1' rotation='0' pos='0,0' rect='0,0,1,1'/></transformtool>")]
    [InlineData("<transformtool pivot='0,0' wirepivot='0,0' scalemult='x'><entity ref='1' scale='1' rotation='0' pos='0,0' rect='0,0,1,1'/></transformtool>")]
    public void MalformedOrUnresolvableGivesNull(string xml)
    {
        EditorCommandSerializer.Deserialize(XElement.Parse(xml), new EmptyWorld()).Should().BeNull();
    }
}
