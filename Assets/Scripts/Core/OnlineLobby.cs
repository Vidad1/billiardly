using System;
using System.Collections.Generic;
using System.Linq;

namespace PocketHex.Core
{
    /// <summary>A member of the online room (what the host broadcasts to everyone).</summary>
    [Serializable]
    public sealed class LobbyMember
    {
        public ulong clientId;
        public int slot;              // slot number 0..3 = PlayerId in the match = player color
        public string name = "Player";
        public Appearance look = new Appearance();
        public bool ready;            // pressed Ready at the table
        public float startSeat = -1f; // the table spot where Ready was pressed
        public bool spectator;        // joined during a match — watches, plays from the next one
        public int score;             // points in the running match (seen by those in the room)
        public string authId = "";    // the player in Unity's room service (so the host can free a dropped player's slot)

        public LobbyMember Clone()
        {
            var m = (LobbyMember)MemberwiseClone();
            m.look = look?.Clone() ?? new Appearance();
            return m;
        }
    }

    /// <summary>Start of an online match (the host broadcasts it): a shared random seed for the draft and the roster.</summary>
    [Serializable]
    public sealed class OnlineMatchStart
    {
        public int seed;
        public List<LobbyMember> players = new List<LobbyMember>();

        /// <summary>Match roster: slots = PlayerId, nicknames from the room.</summary>
        public PlayerRoster BuildRoster()
        {
            var roster = new PlayerRoster(PlayerRoster.AbsoluteMaxPlayers);
            foreach (var m in players.OrderBy(m => m.slot)) roster.AddAt(new PlayerId(m.slot), m.name);
            return roster;
        }

        public static OnlineMatchStart From(OnlineLobby lobby, int seed) =>
            new OnlineMatchStart { seed = seed, players = lobby.Players.Select(m => m.Clone()).ToList() };
    }

    /// <summary>
    /// Online room roster (run by the host): slots 0..3 in join order, readiness, spectators.
    /// Without Unity — covered by tests. The host broadcasts a snapshot (<see cref="Snapshot"/>) to all players.
    /// </summary>
    [Serializable]
    public sealed class OnlineLobby
    {
        public const int MaxMembers = PlayerRoster.AbsoluteMaxPlayers;

        public List<LobbyMember> members = new List<LobbyMember>();
        public bool matchRunning;
        public int matchRound;        // round of the running match
        public int currentSlot = -1;  // whose turn it is now

        public int Count => members.Count;
        public bool IsFull => members.Count >= MaxMembers;

        public LobbyMember Find(ulong clientId) => members.FirstOrDefault(m => m.clientId == clientId);
        public LobbyMember FindSlot(int slot) => members.FirstOrDefault(m => m.slot == slot);

        /// <summary>Add a player to the first free slot (or update the nickname and look if already there).</summary>
        public LobbyMember Join(ulong clientId, string name, Appearance look)
        {
            var m = Find(clientId);
            if (m == null)
            {
                if (IsFull) return null;
                int slot = Enumerable.Range(0, MaxMembers).First(s => FindSlot(s) == null);
                m = new LobbyMember { clientId = clientId, slot = slot, spectator = matchRunning };
                members.Add(m);
                members.Sort((a, b) => a.slot.CompareTo(b.slot));
            }

            m.name = UniqueName(PlayerProfile.CleanName(name), clientId);
            m.look = look?.Clone() ?? new Appearance();
            return m;
        }

        public bool Leave(ulong clientId) => members.RemoveAll(m => m.clientId == clientId) > 0;

        public void SetReady(ulong clientId, bool ready, float startSeat)
        {
            var m = Find(clientId);
            if (m == null || m.spectator) return;
            m.ready = ready;
            m.startSeat = ready ? startSeat : -1f;
        }

        /// <summary>Who plays in the next match (not spectators).</summary>
        public IEnumerable<LobbyMember> Players => members.Where(m => !m.spectator);

        public int ReadyCount => Players.Count(m => m.ready);

        /// <summary>All players at the table and at least two of them — the match can start.</summary>
        public bool AllReady => !matchRunning && Players.Count() >= 2 && Players.All(m => m.ready);

        /// <summary>The match ended: everyone is back in the room, spectators become players, readiness resets.</summary>
        public void EndMatch()
        {
            matchRunning = false;
            matchRound = 0;
            currentSlot = -1;
            foreach (var m in members)
            {
                m.spectator = false;
                m.score = 0;
                m.ready = false;
                m.startSeat = -1f;
            }
        }

        /// <summary>Identical nicknames in the room get a number: «Alex», «Alex 2».</summary>
        private string UniqueName(string name, ulong clientId)
        {
            string candidate = name;
            for (int i = 2; members.Any(m => m.clientId != clientId && m.name == candidate); i++)
            {
                string suffix = " " + i;
                candidate = (name.Length + suffix.Length > PlayerProfile.MaxNameLength ? name.Substring(0, PlayerProfile.MaxNameLength - suffix.Length) : name) + suffix;
            }

            return candidate;
        }

        public OnlineLobby Snapshot() => new OnlineLobby
        {
            matchRunning = matchRunning, matchRound = matchRound, currentSlot = currentSlot,
            members = members.Select(m => m.Clone()).ToList(),
        };
    }
}
