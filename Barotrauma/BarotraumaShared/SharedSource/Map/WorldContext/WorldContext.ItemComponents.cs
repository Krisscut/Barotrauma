// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal List<DockingPort> DockingPorts { get; } = new List<DockingPort>();
        internal HashSet<Door> Doors { get; } = new HashSet<Door>();
        internal List<ElectricalDischarger> ElectricalDischargers { get; } = new List<ElectricalDischarger>();
        internal HashSet<IDrawableComponent> DrawInLightMap { get; } = new HashSet<IDrawableComponent>();
        internal List<Ladder> Ladders { get; } = new List<Ladder>();
        internal HashSet<LightComponent> ActivePlantLightSources { get; } = new HashSet<LightComponent>();
        internal List<Powered> PoweredList { get; } = new List<Powered>();
        internal HashSet<Connection> ChangedConnections { get; } = new HashSet<Connection>();
        internal Dictionary<int, GridInfo> PowerGrids { get; } = new Dictionary<int, GridInfo>();
        internal byte ProjectileSpreadCounter { get; set; }
        internal List<Sonar> SonarList { get; set; } = new List<Sonar>();
        internal List<WifiComponent> WifiComponents { get; } = new List<WifiComponent>();
    }
}
