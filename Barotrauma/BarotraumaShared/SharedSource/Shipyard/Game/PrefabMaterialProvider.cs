// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// Game-side <see cref="IShipyardMaterialProvider"/>: what an entity of a new design costs, from the loaded prefabs.
    /// <list type="bullet">
    /// <item>&lt;Item&gt;: the cheapest fabrication recipe the crew can use (see <see cref="ShipyardRecipes"/>), divided by the
    /// recipe's output amount and rounded up; ingredients by identifier as the identifier, by tag as "tag:&lt;tag&gt;". Skill
    /// requirements, fabricator type, required money and fabrication time are ignored (the shipyard does the work).
    /// An item with no recipe costs its deconstruction output; with neither, or with only locked recipes, it is unbuildable (null).</item>
    /// <item>&lt;Structure&gt;: walls (prefabs with a body) cost <see cref="WallMaterial"/> by area
    /// (<see cref="ShipyardBill.ByArea"/>, one per <see cref="WallAreaPerMaterial"/> square pixels); structures with no body
    /// (backgrounds, decorations) cost nothing.</item>
    /// <item>Anything else, or an unknown prefab: null.</item>
    /// </list>
    /// See docs/two-worlds/design/balance-rules.md ("Materials").
    /// </summary>
    public sealed class PrefabMaterialProvider : IShipyardMaterialProvider
    {
        /// <summary>The material walls are paid with.</summary>
        public const string WallMaterial = "steel";

        /// <summary>
        /// Square pixels of wall per <see cref="WallMaterial"/> bar. 8192 is a 256 px long section of a 32 px thick wall (a
        /// typical 512×48 wall piece costs 3 bars). Vanilla never prices walls; with this value the walls of a vanilla submarine
        /// cost about 40 to 110 steel bars (measured on the vanilla .sub files: Dugong 41, Humpback 60, Typhon 112), that is
        /// 1 100 to 3 100 marks at the base steel price (28 mk), roughly 13 to 22% of the submarine's purchase price, the rest
        /// being its machines (billed with their own recipes). To tune in a playtest (open question in the design doc).
        /// </summary>
        public const int WallAreaPerMaterial = 8192;

        private readonly Func<Identifier, bool> isRecipeUnlocked;

        /// <param name="isRecipeUnlocked">
        /// True if the crew may use the recipes of this item identifier that require unlocking (<c>RequiresRecipe</c>).
        /// Recipes that need no unlocking are always usable.
        /// </param>
        public PrefabMaterialProvider(Func<Identifier, bool> isRecipeUnlocked)
        {
            this.isRecipeUnlocked = isRecipeUnlocked ?? throw new ArgumentNullException(nameof(isRecipeUnlocked));
        }

        /// <summary>
        /// The provider of the running campaign: a recipe is unlocked when any crew character (players and bots, like the
        /// fabricator in single player) has it (<see cref="Character.HasRecipeForItem"/>).
        /// </summary>
        public static PrefabMaterialProvider ForSessionCrew() =>
            new PrefabMaterialProvider(id => GameSession.GetSessionCrewCharacters(CharacterType.Both).Any(c => c.HasRecipeForItem(id)));

        public IReadOnlyList<ShipyardMaterial>? GetBuildMaterials(XElement entity)
        {
            if (entity == null) { return null; }
            Identifier identifier = ((string?)entity.Attribute("identifier") ?? "").ToIdentifier();
            if (identifier.IsEmpty) { return null; }
            switch (entity.Name.LocalName)
            {
                case "Item":
                    return ItemPrefab.Prefabs.TryGet(identifier, out ItemPrefab? itemPrefab) && itemPrefab != null
                        ? GetItemMaterials(itemPrefab)
                        : null;
                case "Structure":
                    if (!StructurePrefab.Prefabs.TryGet(identifier, out StructurePrefab? structurePrefab) || structurePrefab == null) { return null; }
                    return structurePrefab.Body
                        ? ShipyardBill.ByArea(entity, WallMaterial, WallAreaPerMaterial)
                        : Array.Empty<ShipyardMaterial>();
                default:
                    return null;
            }
        }

        /// <summary>Materials of one item of this prefab (see the class summary).</summary>
        public IReadOnlyList<ShipyardMaterial>? GetItemMaterials(ItemPrefab prefab)
        {
            if (prefab == null) { throw new ArgumentNullException(nameof(prefab)); }
            var recipes = prefab.FabricationRecipes.Values
                .Where(r => !r.HideForNonTraitors) // traitor-only recipes are not the crew's
                .Select(r => new ShipyardRecipe(
                    r.RequiredItems.Select(ToMaterial).Where(m => m != null).Select(m => m!).ToList(),
                    r.Amount,
                    IsAvailable: !r.RequiresRecipe || isRecipeUnlocked(prefab.Identifier)))
                .ToList();
            // All the outputs, even when the prefab picks some at random (chooserandom): building an item must never cost less than
            // what deconstructing it can give back, or the shipyard would turn materials into better ones.
            var deconstruction = prefab.AllowDeconstruct
                ? prefab.DeconstructItems.Select(d => new ShipyardMaterial(d.ItemIdentifier.Value, d.Amount)).ToList()
                : null;
            return ShipyardRecipes.BuildMaterials(recipes, deconstruction);
        }

        private static ShipyardMaterial? ToMaterial(FabricationRecipe.RequiredItem required) => required switch
        {
            FabricationRecipe.RequiredItemByIdentifier byIdentifier => new ShipyardMaterial(byIdentifier.ItemPrefabIdentifier.Value, required.Amount),
            FabricationRecipe.RequiredItemByTag byTag => new ShipyardMaterial("tag:" + byTag.Tag.Value, required.Amount),
            _ => null
        };
    }
}
