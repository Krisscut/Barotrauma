// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable disable
using FarseerPhysics.Dynamics;
using System.Collections.Generic;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        /// <summary>Farseer physics world, created lazily by GameMain.World.</summary>
        internal World PhysicsWorld;

        internal readonly List<PhysicsBody> PhysicsBodies = new List<PhysicsBody>(2000);

        internal readonly List<PhysicsBody> ActivePhysicsBodies = new List<PhysicsBody>(1000);
    }
}
