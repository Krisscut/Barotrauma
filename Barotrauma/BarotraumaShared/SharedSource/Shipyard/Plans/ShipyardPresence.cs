// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>What a player is doing in the shipyard, as other players see it (T51).</summary>
    public enum ShipyardPresenceState : byte
    {
        None = 0,
        /// <summary>The submarine editor is open.</summary>
        Editing = 1,
        /// <summary>A submarine test is running (started from the editor).</summary>
        Testing = 2
    }

    /// <summary>
    /// Who is in the shipyard and doing what, by client session id (T51). The server keeps one and sends it to every client
    /// (<see cref="Encode"/>); clients decode it to draw the label next to each player's character. Pure logic.
    /// </summary>
    public sealed class ShipyardPresence
    {
        private readonly Dictionary<byte, ShipyardPresenceState> states = new Dictionary<byte, ShipyardPresenceState>();

        public int Count => states.Count;

        public IReadOnlyDictionary<byte, ShipyardPresenceState> States => states;

        public ShipyardPresenceState Get(byte sessionId) => states.TryGetValue(sessionId, out var state) ? state : ShipyardPresenceState.None;

        /// <summary>Sets the state of a player; <see cref="ShipyardPresenceState.None"/> removes it. Returns true if something changed.</summary>
        public bool Set(byte sessionId, ShipyardPresenceState state)
        {
            if (!Enum.IsDefined(typeof(ShipyardPresenceState), state)) { throw new ArgumentOutOfRangeException(nameof(state)); }
            if (Get(sessionId) == state) { return false; }
            if (state == ShipyardPresenceState.None) { states.Remove(sessionId); } else { states[sessionId] = state; }
            return true;
        }

        public void Clear() => states.Clear();

        /// <summary>The label shown next to the character, or null for <see cref="ShipyardPresenceState.None"/>.</summary>
        public static string? Label(ShipyardPresenceState state) => state switch
        {
            ShipyardPresenceState.Editing => "In the shipyard",
            ShipyardPresenceState.Testing => "Testing a submarine",
            _ => null
        };

        /// <summary>Count byte, then (session id, state) pairs in session id order.</summary>
        public byte[] Encode()
        {
            var entries = states.OrderBy(kv => kv.Key).Take(byte.MaxValue).ToList();
            var data = new byte[1 + entries.Count * 2];
            data[0] = (byte)entries.Count;
            for (int i = 0; i < entries.Count; i++)
            {
                data[1 + i * 2] = entries[i].Key;
                data[2 + i * 2] = (byte)entries[i].Value;
            }
            return data;
        }

        /// <summary>Replaces the content with data written by <see cref="Encode"/>. Throws <see cref="FormatException"/> on malformed data (and changes nothing).</summary>
        public void Decode(IReadOnlyList<byte> data)
        {
            if (data == null || data.Count < 1) { throw new FormatException("Empty presence data."); }
            int count = data[0];
            if (data.Count != 1 + count * 2) { throw new FormatException("Presence data has the wrong length."); }
            var decoded = new Dictionary<byte, ShipyardPresenceState>();
            for (int i = 0; i < count; i++)
            {
                byte id = data[1 + i * 2];
                var state = (ShipyardPresenceState)data[2 + i * 2];
                if (state == ShipyardPresenceState.None || !Enum.IsDefined(typeof(ShipyardPresenceState), state)) { throw new FormatException($"Invalid presence state {(byte)state}."); }
                if (decoded.ContainsKey(id)) { throw new FormatException($"Session {id} listed twice."); }
                decoded[id] = state;
            }
            states.Clear();
            foreach (var kv in decoded) { states[kv.Key] = kv.Value; }
        }
    }
}
