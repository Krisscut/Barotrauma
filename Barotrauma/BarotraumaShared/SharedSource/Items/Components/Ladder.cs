using System.Collections.Generic;
using System.Xml.Linq;

namespace Barotrauma.Items.Components
{
    public partial class Ladder : ItemComponent
    {
        // MODIFIED (two worlds): moved to WorldContext.ItemComponents
        public static List<Ladder> List => WorldContext.Current.Ladders;

        public Ladder(Item item, ContentXElement element)
            : base(item, element)
        {
            InitProjSpecific(element);
            List.Add(this);
        }

        partial void InitProjSpecific(ContentXElement element);

        public override bool Select(Character character)
        {
            if (character == null || character.BothHandsDisabled || character.Removed ) { return false; }
            if (!character.CanClimb) { return false; }
            character.AnimController.StartClimbing();
            return true;
        }

        protected override void RemoveComponentSpecific()
        {
            base.RemoveComponentSpecific();
            RemoveProjSpecific();
            List.Remove(this);
        }

        partial void RemoveProjSpecific();
    }
}
