// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
extern alias Server;

using System;
using System.Linq;
using FluentAssertions;
using Microsoft.Xna.Framework;
using Xunit;
using Server::Barotrauma;

namespace TestProject;

/// <summary>
/// Proves that two <see cref="WorldContext"/>s hold separate entities, entity IDs and lists,
/// and that unloading / disposing one does not touch the other.
/// </summary>
public class WorldContextIsolationTests
{
    private static WorldContext NewContext(string name) => new WorldContext(name, WorldContextKind.Test);

    private static void Populate(WorldContext ctx, int hullCount)
    {
        using (WorldContext.Enter(ctx))
        {
            for (int i = 0; i < hullCount; i++)
            {
                new Hull(new Rectangle(i * 1000, 0, 800, 400), null);
            }
            new WayPoint(WayPoint.Type.WayPoint, new Rectangle(0, 0, 10, 10), null);
        }
    }

    private static (int hulls, int waypoints, int entities) Counts(WorldContext ctx)
    {
        using (WorldContext.Enter(ctx))
        {
            return (Hull.HullList.Count, WayPoint.WayPointList.Count, Entity.GetEntities().Count);
        }
    }

    [Fact]
    public void ContextsHoldSeparateEntitiesAndLists()
    {
        var defaultBefore = Counts(WorldContext.Default);
        using var a = NewContext("A");
        using var b = NewContext("B");

        Populate(a, 3);
        Populate(b, 1);

        Counts(a).Should().Be((3, 1, 4));
        Counts(b).Should().Be((1, 1, 2));
        Counts(WorldContext.Default).Should().Be(defaultBefore);

        using (WorldContext.Enter(a))
        {
            Hull.HullList.Should().OnlyContain(h => Entity.FindEntityByID(h.ID) == h);
            WayPoint.WayPointList.Should().ContainSingle();
        }
        using (WorldContext.Enter(b))
        {
            Hull.HullList.Should().ContainSingle();
        }
        Hull aHull, bHull;
        using (WorldContext.Enter(a)) { aHull = Hull.HullList[0]; }
        using (WorldContext.Enter(b)) { bHull = Hull.HullList[0]; }
        using (WorldContext.Enter(a)) { Hull.HullList.Should().NotContain(bHull); }
        using (WorldContext.Enter(b)) { Hull.HullList.Should().NotContain(aHull); }
    }

    [Fact]
    public void EntityIdsAreAllocatedIndependently()
    {
        using var a = NewContext("A");
        using var b = NewContext("B");
        Populate(a, 2);
        Populate(b, 2);

        ushort[] idsA, idsB;
        using (WorldContext.Enter(a)) { idsA = Entity.GetEntities().Select(e => e.ID).OrderBy(i => i).ToArray(); }
        using (WorldContext.Enter(b)) { idsB = Entity.GetEntities().Select(e => e.ID).OrderBy(i => i).ToArray(); }

        idsA.Should().Equal(idsB, "each world allocates IDs from its own dictionary, so both start at the same ID");
        idsA.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void UnloadEmptiesOnlyThatContext()
    {
        var defaultBefore = Counts(WorldContext.Default);
        using var a = NewContext("A");
        using var b = NewContext("B");
        Populate(a, 3);
        Populate(b, 2);

        a.Unload();

        Counts(a).Should().Be((0, 0, 0));
        Counts(b).Should().Be((2, 1, 3));
        Counts(WorldContext.Default).Should().Be(defaultBefore);

        //the unloaded context can be reused
        Populate(a, 1);
        Counts(a).Should().Be((1, 1, 2));
    }

    [Fact]
    public void DisposeUnloadsAndPreventsEntering()
    {
        var a = NewContext("A");
        using var b = NewContext("B");
        Populate(a, 2);
        Populate(b, 2);

        a.IsDisposed.Should().BeFalse();
        a.Dispose();
        a.IsDisposed.Should().BeTrue();

        Action enter = () => WorldContext.Enter(a);
        enter.Should().Throw<ObjectDisposedException>();
        Counts(b).Should().Be((2, 1, 3));

        a.Invoking(c => c.Dispose()).Should().NotThrow("Dispose is idempotent");
        a.Invoking(c => c.Unload()).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void DefaultContextCannotBeDisposed()
    {
        WorldContext.Default.Invoking(c => c.Dispose()).Should().Throw<InvalidOperationException>();
        WorldContext.Default.IsDisposed.Should().BeFalse();
    }

    [Fact]
    public void EnterRestoresPreviousContext()
    {
        using var a = NewContext("A");
        WorldContext.Current.Should().BeSameAs(WorldContext.Default);
        using (WorldContext.Enter(a)) { WorldContext.Current.Should().BeSameAs(a); }
        WorldContext.Current.Should().BeSameAs(WorldContext.Default);
    }
}
