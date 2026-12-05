// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using Barotrauma.Shipyard;
using System.Xml.Linq;

namespace Barotrauma
{
    public partial class MultiPlayerCampaign
    {
        /// <summary>
        /// The shipyard plan of this campaign (T51): the design being edited and the ledger. Kept in the campaign save
        /// (<see cref="Save"/>), empty for saves made before T51. Changed by <see cref="Networking.ShipyardServer"/>; written to disk
        /// with the rest of the campaign at the next save.
        /// </summary>
        public ShipyardCampaignPlan ShipyardPlan { get; private set; } = new ShipyardCampaignPlan();

        private void LoadShipyardPlan(XElement campaignElement)
        {
            ShipyardPlan = ShipyardCampaignPlan.FromCampaignElement(campaignElement, out string? error);
            if (error != null)
            {
                DebugConsole.ThrowError($"Shipyard: the plan in the campaign save could not be read and was ignored ({error}).");
            }
        }
    }
}
