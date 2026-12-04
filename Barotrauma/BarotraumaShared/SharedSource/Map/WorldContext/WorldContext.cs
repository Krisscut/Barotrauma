#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System;

namespace Barotrauma
{
    /// <summary>
    /// What a <see cref="WorldContext"/> is used for.
    /// </summary>
    public enum WorldContextKind
    {
        /// <summary>The world of a game round (or the lobby / menus when no round is running).</summary>
        Game,
        /// <summary>A world edited in the submarine editor.</summary>
        Editor,
        /// <summary>A temporary world used to test a submarine from the editor.</summary>
        Test
    }

    /// <summary>
    /// Holds the state that defines one "world": entities, entity IDs, physics, level, lights...
    /// Static accessors of the game (e.g. Item.ItemList) are redirected to <see cref="Current"/>,
    /// so several worlds can exist at the same time and be updated one after the other.
    /// <para>
    /// Each domain (entities, items, characters...) adds its state in its own partial file,
    /// named WorldContext.&lt;Domain&gt;.cs, to keep changes isolated.
    /// See docs/two-worlds/conventions.md.
    /// </para>
    /// </summary>
    public sealed partial class WorldContext
    {
        /// <summary>
        /// The context used when no other context has been entered on the current thread.
        /// Until several contexts are used, this is the only context and holds the whole game state.
        /// </summary>
        public static WorldContext Default { get; } = new WorldContext("Default", kind: null);

        [ThreadStatic]
        private static WorldContext? threadCurrent;

        /// <summary>
        /// The context the current thread is working in.
        /// </summary>
        public static WorldContext Current => threadCurrent ?? Default;

        /// <summary>
        /// Human-readable name, for logs and debugging.
        /// </summary>
        public string Name { get; }

        private readonly WorldContextKind? fixedKind;

        /// <summary>
        /// What this context is used for. For the default context, this is derived from the selected screen
        /// (same behavior as the original game) until contexts get an explicit kind.
        /// </summary>
        public WorldContextKind Kind => fixedKind ?? DeriveKindFromGameState();

        /// <param name="name">Human-readable name, for logs and debugging.</param>
        /// <param name="kind">Fixed kind of the context, or null to derive it from the game state (default context only).</param>
        public WorldContext(string name, WorldContextKind? kind)
        {
            Name = name;
            fixedKind = kind;
        }

        /// <summary>
        /// Makes <paramref name="context"/> the current context of this thread until the returned scope is disposed.
        /// Usage: <c>using (WorldContext.Enter(ctx)) { ... }</c>
        /// </summary>
        public static Scope Enter(WorldContext context)
        {
            if (context == null) { throw new ArgumentNullException(nameof(context)); }
            if (context.IsDisposed) { throw new ObjectDisposedException(nameof(WorldContext), $"The context \"{context.Name}\" has been disposed."); } // MODIFIED (two worlds): see WorldContext.Lifecycle
            var previous = threadCurrent;
            threadCurrent = context;
            return new Scope(previous);
        }

        /// <summary>
        /// Restores the previous context when disposed. See <see cref="Enter"/>.
        /// </summary>
        public readonly struct Scope : IDisposable
        {
            private readonly WorldContext? previous;

            internal Scope(WorldContext? previous)
            {
                this.previous = previous;
            }

            public void Dispose()
            {
                threadCurrent = previous;
            }
        }

        private static partial WorldContextKind DeriveKindFromGameState();

        public override string ToString() => $"WorldContext \"{Name}\" ({Kind})";
    }
}
