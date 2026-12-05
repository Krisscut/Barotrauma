// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// Game-side <see cref="IShipyardPriceProvider"/>: the shipyard is paid in materials only (owner's decision, 2026-12-04),
    /// so every money price is 0. The money code (<see cref="ShipyardDiff"/> prices, ledger charges and refunds) is kept for
    /// playtests and a possible mix later (a labour fee, money for what has no material cost...): replace this provider then.
    /// See docs/two-worlds/design/balance-rules.md ("Money").
    /// </summary>
    public sealed class MaterialsOnlyPriceProvider : IShipyardPriceProvider
    {
        public int GetBuildPrice(XElement entity) => 0;

        public int GetModificationPrice(XElement before, XElement after) => 0;
    }
}
