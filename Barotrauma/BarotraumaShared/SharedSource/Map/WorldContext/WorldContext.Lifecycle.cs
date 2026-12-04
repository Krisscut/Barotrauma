#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System;

namespace Barotrauma
{
    public sealed partial class WorldContext : IDisposable
    {
        /// <summary>
        /// True once <see cref="Dispose"/> has been called. A disposed context cannot be entered anymore.
        /// </summary>
        public bool IsDisposed { get; private set; }

        /// <summary>
        /// Removes everything this world holds (entities, submarines, ragdolls, physics bodies, physics world,
        /// power grids, status effects...) without touching any other context. The context stays usable afterwards.
        /// Process-wide state (round sounds, camera, coroutines, GC) is left alone, see Submarine.UnloadWorldState.
        /// <para>
        /// Not handled yet: if <c>LightManager</c> is set on a context (client only), its raycast thread is not stopped here.
        /// </para>
        /// </summary>
        public void Unload()
        {
            if (IsDisposed) { throw new ObjectDisposedException(nameof(WorldContext), $"The context \"{Name}\" has been disposed."); }
            UnloadInternal();
        }

        private void UnloadInternal()
        {
            using (Enter(this))
            {
                Submarine.UnloadWorldState();
            }
        }

        /// <summary>
        /// Unloads this world and marks the context as disposed. The default context is never disposed.
        /// </summary>
        public void Dispose()
        {
            if (this == Default)
            {
                throw new InvalidOperationException("The default world context cannot be disposed.");
            }
            if (IsDisposed) { return; }
            UnloadInternal();
            IsDisposed = true;
        }
    }
}
