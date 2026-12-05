// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Client;

using System;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.Xna.Framework;
using Xunit;
using EditorCommandSerializer = Client::Barotrauma.EditorCommandSerializer;
using IEditorEntityResolver = Client::Barotrauma.IEditorEntityResolver;

namespace TestProject.Shipyard;

public class PropertyCommandSerializationTests
{
    private sealed class EmptyResolver : IEditorEntityResolver
    {
        public Client::Barotrauma.Entity? FindEntity(ushort id) => null;
    }

    [Fact]
    public void ElementNameIsProperty() => EditorCommandSerializer.PropertyElement.Should().Be("property");

    private static void RoundTrips(object value, string expectedText)
    {
        string text = EditorCommandSerializer.ValueToText(value);
        text.Should().Be(expectedText);
        EditorCommandSerializer.TextToValue(value.GetType(), text).Should().Be(value);
    }

    [Fact] public void Bool() { RoundTrips(true, "true"); RoundTrips(false, "false"); }
    [Fact] public void Float() { RoundTrips(0.1f, "0.1"); RoundTrips(-1234.5f, "-1234.5"); }
    [Fact] public void Int() => RoundTrips(42, "42");
    [Fact] public void Ushort() => RoundTrips((ushort)7, "7");
    [Fact] public void String() => RoundTrips("a b; c", "a b; c");
    [Fact] public void Enum() => RoundTrips(DayOfWeek.Friday, "Friday");
    [Fact] public void Vector2() => RoundTrips(new Vector2(1.5f, -2f), Client::Barotrauma.XMLExtensions.Vector2ToString(new Vector2(1.5f, -2f)));
    [Fact] public void Point() => RoundTrips(new Point(3, 4), "3,4");
    [Fact] public void Color() => RoundTrips(new Color(10, 20, 30, 255), Client::Barotrauma.XMLExtensions.ColorToString(new Color(10, 20, 30, 255)));

    [Fact]
    public void FloatTextIgnoresCulture()
    {
        var old = System.Threading.Thread.CurrentThread.CurrentCulture;
        try
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
            EditorCommandSerializer.ValueToText(1.5f).Should().Be("1.5");
            EditorCommandSerializer.TextToValue(typeof(float), "1.5").Should().Be(1.5f);
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = old; }
    }

    [Theory]
    [InlineData(typeof(bool), "yes")]
    [InlineData(typeof(float), "abc")]
    [InlineData(typeof(int), "1.5")]
    [InlineData(typeof(ushort), "-1")]
    [InlineData(typeof(DayOfWeek), "Nope")]
    [InlineData(typeof(object), "x")]
    public void BadTextGivesNull(Type type, string text) =>
        EditorCommandSerializer.TextToValue(type, text).Should().BeNull();

    [Theory]
    [InlineData("<property/>")]
    [InlineData("<property name=\"Range\" value=\"1\"/>")]
    [InlineData("<property name=\"Range\" receivers=\"x\" value=\"1\"/>")]
    [InlineData("<property name=\"Range\" receivers=\"12:3\" value=\"1\"/>")]
    [InlineData("<property receivers=\"12\" value=\"1\"/>")]
    public void MalformedOrUnresolvedGivesNull(string xml) =>
        EditorCommandSerializer.Deserialize(XElement.Parse(xml), new EmptyResolver()).Should().BeNull();
}
