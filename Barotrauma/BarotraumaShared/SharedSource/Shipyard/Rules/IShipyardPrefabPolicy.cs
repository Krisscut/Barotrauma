// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// What the balance rules need to know about item prefabs that a .sub file does not say. The game implements it from the
    /// loaded prefabs (<see cref="PrefabRulesPolicy"/>); tests use fakes. See docs/two-worlds/design/balance-rules.md.
    /// </summary>
    public interface IShipyardPrefabPolicy
    {
        /// <summary>
        /// True if a new item of this identifier must not be built even attached to a wall: a resource the game grows on cave
        /// walls (ores, minerals, plants), a catalogue item, or an item the crew carries more than installs.
        /// </summary>
        bool IsResourceOrCarried(string itemIdentifier);

        /// <summary>
        /// True if this attribute of an item is a saved property that the submarine editor can change but a crew cannot in game
        /// (editable, not in-game editable). <paramref name="elementName"/> is "Item" for the attributes of the &lt;Item&gt;
        /// element itself, else the element name of the component ("Reactor", "Engine"...). Names are case-insensitive.
        /// </summary>
        bool IsLockedProperty(string itemIdentifier, string elementName, string attributeName);

        /// <summary>
        /// The value a new item of this identifier has for this locked property, written as the game saves it; null when unknown
        /// (the check is then skipped for that property).
        /// </summary>
        string? GetPrefabValue(string itemIdentifier, string elementName, string attributeName);
    }
}
