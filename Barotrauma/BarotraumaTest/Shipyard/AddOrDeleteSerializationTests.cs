// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Client;

using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;
using Command = Client::Barotrauma.Command;
using EditorCommandSerializer = Client::Barotrauma.EditorCommandSerializer;
using IEditorEntityResolver = Client::Barotrauma.IEditorEntityResolver;
using IReplicableCommand = Client::Barotrauma.IReplicableCommand;

namespace TestProject.Shipyard;

/// <summary>T61c: what can be checked without a running game (XML shape, malformed input). The world side is checked in game with "shipyard roundtrip".</summary>
public class AddOrDeleteSerializationTests
{
    /// <summary>A world with no entity at all.</summary>
    private sealed class EmptyWorld : IEditorEntityResolver
    {
        public Client::Barotrauma.Entity? FindEntity(ushort id) => null;
    }

    private static readonly IEditorEntityResolver Empty = new EmptyWorld();

    private static XElement Entity(int id) =>
        new XElement("Item", new XAttribute("name", "Junction Box"), new XAttribute("identifier", "junctionbox"), new XAttribute("ID", id),
            new XAttribute("rect", "10,-20,30,40"), new XAttribute("linked", "7"));

    private static XElement Valid(bool deleted = false) =>
        new XElement("addordelete",
            new XAttribute("deleted", deleted),
            new XAttribute("receivers", "12 15"),
            new XElement("entities", Entity(12), Entity(15)),
            new XElement("inventories", new XElement("slot", new XAttribute("index", "2"), new XAttribute("item", "15"), new XAttribute("inventory", "9:1"))),
            new XElement("circuitboxes", new XElement("root", new XAttribute("a", "b"))),
            new XElement("contained",
                new XElement("addordelete",
                    new XAttribute("deleted", deleted),
                    new XAttribute("receivers", "20"),
                    new XElement("entities", Entity(20)),
                    new XElement("inventories", new XElement("slot", new XAttribute("index", "-1"), new XAttribute("item", "20"), new XAttribute("inventory", "12:0"))))));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WellFormed_RoundTripsWithoutTouchingTheWorld(bool deleted)
    {
        // the empty world proves nothing is looked up when the command is built
        Command? command = EditorCommandSerializer.Deserialize(Valid(deleted), Empty);
        command.Should().NotBeNull();
        var result = EditorCommandSerializer.RoundTrip(command!, Empty);
        result.State.Should().Be(Client::Barotrauma.RoundTripState.Ok, result.Detail);
        ((IReplicableCommand)command!).Serialize().ToString(SaveOptions.DisableFormatting)
            .Should().Be(Valid(deleted).ToString(SaveOptions.DisableFormatting));
    }

    private static XElement Without(string child)
    {
        XElement e = Valid();
        e.Element(child)!.Remove();
        return e;
    }

    public static TheoryData<XElement> Malformed => new()
    {
        new XElement("addordelete"),
        With(e => e.SetAttributeValue("deleted", "maybe")),
        With(e => e.SetAttributeValue("deleted", null)),
        With(e => e.SetAttributeValue("receivers", null)),
        With(e => e.SetAttributeValue("receivers", "")),
        With(e => e.SetAttributeValue("receivers", "12 x")),
        With(e => e.SetAttributeValue("receivers", "12:1 15")),
        With(e => e.SetAttributeValue("receivers", "12")),                    // fewer ids than entities
        With(e => e.SetAttributeValue("receivers", "12 16")),                 // id differs from the entity's ID
        Without("entities"),
        With(e => e.Element("entities")!.Elements().First().SetAttributeValue("ID", null)),
        With(e => e.Element("inventories")!.Elements().First().SetAttributeValue("item", "99")),     // not a receiver
        With(e => e.Element("inventories")!.Elements().First().SetAttributeValue("inventory", "z")),
        With(e => e.Element("inventories")!.Elements().First().SetAttributeValue("index", "x")),
        With(e => e.Element("contained")!.Add(new XElement("addordelete"))),
        With(e => e.Element("contained")!.Elements().First().SetAttributeValue("deleted", !bool.Parse(e.Attribute("deleted")!.Value))), // nested with the other mode
    };

    private static XElement With(System.Action<XElement> change)
    {
        XElement e = Valid();
        change(e);
        return e;
    }

    [Theory]
    [MemberData(nameof(Malformed))]
    public void AddOrDelete_Malformed_IsNull(XElement element)
    {
        EditorCommandSerializer.Deserialize(element, Empty).Should().BeNull();
    }

    [Theory]
    [InlineData("<inventoryplace/>")]
    [InlineData("<inventoryplace dropped=\"true\"/>")]
    [InlineData("<inventoryplace dropped=\"x\" inventory=\"1:0\"><item slot=\"0\" ref=\"2\"/></inventoryplace>")]
    [InlineData("<inventoryplace dropped=\"true\" inventory=\"bad\"><item slot=\"0\" ref=\"2\"/></inventoryplace>")]
    [InlineData("<inventoryplace dropped=\"true\" inventory=\"1:0\"><item slot=\"0\" ref=\"2\"/></inventoryplace>")]    // no such inventory in the world
    [InlineData("<inventorymove/>")]
    [InlineData("<inventorymove item=\"2\" oldslot=\"0\" newslot=\"1\"/>")]                                           // no such item
    [InlineData("<inventorymove item=\"2:1\" oldslot=\"0\" newslot=\"1\"/>")]                                         // a component, not an item
    [InlineData("<inventorymove item=\"2\" oldslot=\"x\" newslot=\"1\"/>")]
    [InlineData("<inventorymove item=\"2\" oldslot=\"0\" newslot=\"1\" old=\"bad\"/>")]
    public void Inventory_Malformed_Or_Unresolvable_IsNull(string xml)
    {
        EditorCommandSerializer.Deserialize(XElement.Parse(xml), Empty).Should().BeNull();
    }
}
