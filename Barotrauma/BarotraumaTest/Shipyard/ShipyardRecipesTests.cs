// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Server;

using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Server::Barotrauma.Shipyard;
using Xunit;

namespace TestProject.Shipyard;

public class ShipyardRecipesTests
{
    private static ShipyardMaterial M(string key, int amount) => new ShipyardMaterial(key, amount);

    private static ShipyardRecipe Recipe(int output = 1, bool available = true, params ShipyardMaterial[] ingredients) =>
        new ShipyardRecipe(ingredients, output, available);

    [Fact]
    public void PerItem_DividesByOutputAmount_RoundingUp()
    {
        var perItem = ShipyardRecipes.PerItem(Recipe(4, true, M("copper", 1), M("plastic", 6)));

        perItem.Should().Equal(M("copper", 1), M("plastic", 2));
    }

    [Fact]
    public void PerItem_MergesSameKeys_AndDropsZeroAmounts()
    {
        var perItem = ShipyardRecipes.PerItem(Recipe(1, true, M("Steel", 1), M("steel", 2), M("tag:wire", 0)));

        perItem.Should().Equal(M("Steel", 3));
    }

    [Fact]
    public void Cheapest_IsFewestUnitsPerItem_AmongAvailableRecipes()
    {
        var cheapButLocked = Recipe(1, false, M("steel", 1));
        var expensive = Recipe(1, true, M("steel", 4));
        var batch = Recipe(2, true, M("titanium", 2), M("copper", 2)); // 2 per item

        ShipyardRecipes.Cheapest(new[] { cheapButLocked, expensive, batch }).Should().Equal(M("copper", 1), M("titanium", 1));
    }

    [Fact]
    public void Cheapest_TieGoesToFewerIngredients_ThenToOrdinalOrder_WhateverTheRecipeOrder()
    {
        var two = Recipe(1, true, M("copper", 1), M("plastic", 1));
        var oneB = Recipe(1, true, M("steel", 2));
        var oneA = Recipe(1, true, M("iron", 2));

        ShipyardRecipes.Cheapest(new[] { two, oneB, oneA }).Should().Equal(M("iron", 2));
        ShipyardRecipes.Cheapest(new[] { oneA, oneB, two }).Should().Equal(M("iron", 2));
    }

    [Fact]
    public void BuildMaterials_UsesRecipe_ElseDeconstruction_ElseNull()
    {
        var deconstruction = new[] { M("steel", 2), M("copper", 1), M("steel", 1) };

        ShipyardRecipes.BuildMaterials(new[] { Recipe(1, true, M("tag:wire", 1)) }, deconstruction).Should().Equal(M("tag:wire", 1));
        ShipyardRecipes.BuildMaterials(Enumerable.Empty<ShipyardRecipe>(), deconstruction).Should().Equal(M("copper", 1), M("steel", 3));
        ShipyardRecipes.BuildMaterials(Enumerable.Empty<ShipyardRecipe>(), null).Should().BeNull();
        ShipyardRecipes.BuildMaterials(Enumerable.Empty<ShipyardRecipe>(), new[] { M("steel", 0) }).Should().BeNull("an empty deconstruction output pays nothing");
    }

    [Fact]
    public void BuildMaterials_OnlyLockedRecipes_IsUnbuildable_EvenWithDeconstructionOutput()
    {
        ShipyardRecipes.BuildMaterials(new[] { Recipe(1, false, M("steel", 1)) }, new[] { M("steel", 1) }).Should().BeNull();
    }

    [Fact]
    public void MaterialsOnlyPriceProvider_IsFree()
    {
        var provider = new MaterialsOnlyPriceProvider();
        var pump = new XElement("Item", new XAttribute("identifier", "pump"));

        provider.GetBuildPrice(pump).Should().Be(0);
        provider.GetModificationPrice(pump, pump).Should().Be(0);
    }

    [Fact]
    public void PrefabMaterialProvider_UnknownPrefabOrElement_IsUnbuildable()
    {
        var provider = new PrefabMaterialProvider(_ => true);

        provider.GetBuildMaterials(new XElement("Item", new XAttribute("identifier", "shipyardtest_noprefab"))).Should().BeNull();
        provider.GetBuildMaterials(new XElement("Structure", new XAttribute("identifier", "shipyardtest_noprefab"), new XAttribute("rect", "0,0,64,64"))).Should().BeNull();
        provider.GetBuildMaterials(new XElement("Hull", new XAttribute("rect", "0,0,64,64"))).Should().BeNull();
        provider.GetBuildMaterials(new XElement("Item")).Should().BeNull();
    }

    [Fact]
    public void WallArea_IsAStandardWallSection()
    {
        // 512x48 wall piece: 3 steel bars
        var wall = new XElement("Structure", new XAttribute("rect", "0,0,512,48"));
        ShipyardBill.ByArea(wall, PrefabMaterialProvider.WallMaterial, PrefabMaterialProvider.WallAreaPerMaterial)
            .Should().Equal(M("steel", 3));
    }
}
