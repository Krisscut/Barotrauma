// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System;
using System.Collections.Generic;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        /// <summary>ID registry of entities (Entity.dictionary).</summary>
        internal Dictionary<ushort, Entity> EntityDictionary { get; } = new Dictionary<ushort, Entity>();

        /// <summary>ID allocation counter (Entity.creationCounter).</summary>
        internal UInt64 EntityCreationCounter { get; set; } = 0;

        /// <summary>Lock protecting ID allocation and moves with the counter (Entity.creationCounterMutex).</summary>
        internal object EntityCreationCounterMutex { get; } = new object();

        /// <summary>EntitySpawner of the current round (Entity.Spawner).</summary>
        internal EntitySpawner EntitySpawner { get; set; }
    }
}
