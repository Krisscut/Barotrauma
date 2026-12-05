// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// One fabrication recipe, reduced to what the shipyard needs.
    /// </summary>
    /// <param name="Ingredients">What one fabrication consumes; tag ingredients as "tag:&lt;tag&gt;".</param>
    /// <param name="OutputAmount">How many items one fabrication makes (the recipe's <c>amount</c>, at least 1).</param>
    /// <param name="IsAvailable">False when the recipe must be unlocked and nobody in the crew has unlocked it.</param>
    public sealed record ShipyardRecipe(IReadOnlyList<ShipyardMaterial> Ingredients, int OutputAmount, bool IsAvailable);

    /// <summary>
    /// How the game-side material provider turns recipes and deconstruction outputs into the materials of one item.
    /// Pure logic, so that the choices are tested without game content.
    /// </summary>
    public static class ShipyardRecipes
    {
        /// <summary>
        /// The materials of one item:
        /// <list type="bullet">
        /// <item>the item has an available recipe: the cheapest one (<see cref="Cheapest"/>);</item>
        /// <item>it has recipes but none is available (all locked): null, the shipyard cannot build it
        /// (falling back to the deconstruction output would bypass the recipe lock);</item>
        /// <item>it has no recipe: its deconstruction output (merged per key), or null when it has none.</item>
        /// </list>
        /// </summary>
        public static IReadOnlyList<ShipyardMaterial>? BuildMaterials(IEnumerable<ShipyardRecipe> recipes, IEnumerable<ShipyardMaterial>? deconstructionOutput)
        {
            var recipeList = (recipes ?? Enumerable.Empty<ShipyardRecipe>()).ToList();
            if (recipeList.Count > 0) { return Cheapest(recipeList); }
            if (deconstructionOutput == null) { return null; }
            var output = Merge(deconstructionOutput.Where(m => m != null && m.Amount > 0));
            return output.Count > 0 ? output : null;
        }

        /// <summary>
        /// The cheapest available recipe, per item (<see cref="PerItem"/>), or null when none is available.
        /// "Cheapest" is the fewest total ingredient units per item, all materials counted alike (a recipe of 1 titanium and
        /// 1 steel beats one of 3 steel). Ties go to the recipe with fewer distinct ingredients, then to the first in ordinal
        /// order of its ingredient list, so that the result never depends on the order of the prefab's recipes.
        /// Material values are not compared: the shipyard has no price list for materials (materials only, no money).
        /// </summary>
        public static IReadOnlyList<ShipyardMaterial>? Cheapest(IEnumerable<ShipyardRecipe> recipes)
        {
            return (recipes ?? Enumerable.Empty<ShipyardRecipe>())
                .Where(r => r != null && r.IsAvailable)
                .Select(PerItem)
                .OrderBy(m => m.Sum(x => (long)x.Amount))
                .ThenBy(m => m.Count)
                .ThenBy(m => string.Join(";", m.Select(x => x.Key.ToLowerInvariant() + "=" + x.Amount)), StringComparer.Ordinal)
                .FirstOrDefault();
        }

        /// <summary>
        /// The ingredients of one item made by <paramref name="recipe"/>: each ingredient divided by the recipe's output amount,
        /// rounded up (a recipe making 2 items from 1 copper costs 1 copper per item: the shipyard never gives change).
        /// Ingredients with the same key are merged, ordered by key.
        /// </summary>
        public static IReadOnlyList<ShipyardMaterial> PerItem(ShipyardRecipe recipe)
        {
            if (recipe == null) { throw new ArgumentNullException(nameof(recipe)); }
            int output = Math.Max(1, recipe.OutputAmount);
            return Merge((recipe.Ingredients ?? Array.Empty<ShipyardMaterial>())
                .Where(m => m != null && m.Amount > 0)
                .Select(m => new ShipyardMaterial(m.Key, (int)((m.Amount + (long)output - 1) / output))));
        }

        private static IReadOnlyList<ShipyardMaterial> Merge(IEnumerable<ShipyardMaterial> materials)
        {
            var totals = new Dictionary<string, (string Key, long Amount)>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in materials)
            {
                if (string.IsNullOrWhiteSpace(m.Key)) { continue; }
                totals[m.Key] = totals.TryGetValue(m.Key, out var t) ? (t.Key, t.Amount + m.Amount) : (m.Key, m.Amount);
            }
            return totals.Values
                .OrderBy(t => t.Key, StringComparer.OrdinalIgnoreCase)
                .Select(t => new ShipyardMaterial(t.Key, (int)Math.Min(t.Amount, int.MaxValue)))
                .ToList();
        }
    }
}
