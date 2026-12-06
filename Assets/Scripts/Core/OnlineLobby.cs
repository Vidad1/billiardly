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
        public int team = -1;         // team mode: the side of the table they joined (0 / 1)
        public bool spectator;        // joined during a match — watches, plays from the next one
        public int score;             // points in the running match (seen by those in the room)
        public int money = -1;        // the player's money (shown next to the nickname in the room); −1 — unknown
        [NonSerialized] public string authId = ""; // the player in Unity's room service (host only: never sent to the others)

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
        public bool teamMode;
        public string[] teamNames = { "Team 1", "Team 2" };
        public int gameMode = (int)GameMode.Normal; // the host's pocket size (GameMode); read through GameModes.FromInt

        /// <summary>Match roster: slots = PlayerId, nicknames from the room.</summary>
        public PlayerRoster BuildRoster()
        {
            var roster = new PlayerRoster(PlayerRoster.AbsoluteMaxPlayers);
            foreach (var m in players.OrderBy(m => m.slot)) roster.AddAt(new PlayerId(m.slot), m.name).Team = teamMode ? m.team : -1;
            if (teamMode && teamNames != null && teamNames.Length == 2)
            {
                roster.TeamNames[0] = teamNames[0];
                roster.TeamNames[1] = teamNames[1];
            }

            if (!roster.TeamMode) roster.ClearTeams();
            return roster;
        }

        public static OnlineMatchStart From(OnlineLobby lobby, int seed, GameMode mode = GameModes.Default) =>
            new OnlineMatchStart
            {
                seed = seed, players = lobby.Players.Select(m => m.Clone()).ToList(),
                teamMode = lobby.TeamsReady, teamNames = new[] { lobby.TeamName(0), lobby.TeamName(1) },
                gameMode = (int)mode,
            };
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
        public bool teamMode;         // the host turned on team mode (Z at the table)
        public int[] teamFounders = { -1, -1 }; // slot of whoever joined each side first — the team is named after them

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

        public void SetReady(ulong clientId, bool ready, float startSeat, int team = -1)
        {
            var m = Find(clientId);
            if (m == null || m.spectator) return;
            m.ready = ready;
            m.startSeat = ready ? startSeat : -1f;
            m.team = ready && teamMode ? team : -1;
            if (teamFounders == null || teamFounders.Length != 2) teamFounders = new[] { -1, -1 };
            // the team is named after whoever joined the side first; if they left the side, the next one in
            for (int t = 0; t < 2; t++)
                if (teamFounders[t] >= 0 && !Players.Any(p => p.slot == teamFounders[t] && p.team == t)) teamFounders[t] = -1;
            if (m.team >= 0 && teamFounders[m.team] < 0) teamFounders[m.team] = m.slot;
        }

        /// <summary>Host: team mode on / off (off — everyone's team is cleared).</summary>
        public void SetTeamMode(bool on)
        {
            teamMode = on;
            teamFounders = new[] { -1, -1 };
            if (!on) foreach (var m in members) m.team = -1;
        }

        /// <summary>«Bob's team» — after whoever joined the side first.</summary>
        public string TeamName(int team)
        {
            var f = teamFounders != null && team >= 0 && team < teamFounders.Length ? FindSlot(teamFounders[team]) : null;
            return f != null ? Loc.F("{0}'s team", f.name) : Loc.F("Team {0}", team + 1);
        }

        /// <summary>Team mode can start: 4 players, 2 on each side.</summary>
        public bool TeamsReady => teamMode && Players.Count() == 4 && Players.Count(m => m.team == 0) == 2 && Players.Count(m => m.team == 1) == 2;

        /// <summary>Who plays in the next match (not spectators).</summary>
        public IEnumerable<LobbyMember> Players => members.Where(m => !m.spectator);

        public int ReadyCount => Players.Count(m => m.ready);

        /// <summary>All players at the table and at least two of them — the match can start.</summary>
        /// <summary>In team mode — only when the teams are 2 vs 2 (otherwise the host can switch back with Z).</summary>
        public bool AllReady => !matchRunning && Players.Count() >= 2 && Players.All(m => m.ready) && (!teamMode || TeamsReady);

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
                m.team = -1;
            }

            teamFounders = new[] { -1, -1 };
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
            teamMode = teamMode, teamFounders = (int[])teamFounders?.Clone() ?? new[] { -1, -1 },
            members = members.Select(m => m.Clone()).ToList(),
        };
    }
}
