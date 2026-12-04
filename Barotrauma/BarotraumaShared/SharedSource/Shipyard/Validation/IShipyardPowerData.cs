// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable

namespace Barotrauma.Shipyard
{
    /// <summary>Power figures per item identifier. The game will implement it later from the item prefabs.</summary>
    public interface IShipyardPowerData
    {
        /// <summary>Max power output of an item identifier (reactors, batteries...), or null if it produces none.</summary>
        float? GetMaxPowerOutput(string identifier);

        /// <summary>Power consumption of an item identifier, or null if it consumes none.</summary>
        float? GetPowerConsumption(string identifier);
    }
}
