#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System.Threading;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        /// <summary>
        /// Wraps a thread entry point so that the new thread works in the context that is current now
        /// (the creator's context), instead of falling back to <see cref="Default"/>.
        /// Usage: <c>new Thread(WorldContext.BindToCurrent(Run))</c>
        /// </summary>
        public static ThreadStart BindToCurrent(ThreadStart start)
        {
            var context = Current;
            return () =>
            {
                using (Enter(context))
                {
                    start();
                }
            };
        }
    }
}
