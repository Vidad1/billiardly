using System;
using System.Collections.Generic;

namespace PocketHex.Core
{
    /// <summary>Match participants (2–4 players, humans and bots).</summary>
    public sealed class PlayerRoster
    {
        public const int AbsoluteMaxPlayers = 4;

        private readonly List<PlayerInfo> _players = new List<PlayerInfo>(AbsoluteMaxPlayers);
        private readonly int _maxPlayers;

        public PlayerRoster(int maxPlayers = AbsoluteMaxPlayers)
        {
            if (maxPlayers < 1 || maxPlayers > AbsoluteMaxPlayers)
                throw new ArgumentOutOfRangeException(nameof(maxPlayers));
            _maxPlayers = maxPlayers;
        }

        public IReadOnlyList<PlayerInfo> Players => _players;
        public int Count => _players.Count;
        public int MaxPlayers => _maxPlayers;
        public bool IsFull => _players.Count >= _maxPlayers;

        /// <summary>Team names («Bob's team» — after whoever joined that side first).</summary>
        public readonly string[] TeamNames = { Loc.T("Team 1"), Loc.T("Team 2") };

        /// <summary>Team mode: exactly 4 players, 2 in each team.</summary>
        public bool TeamMode
        {
            get
            {
                if (_players.Count != 4) return false;
                int a = 0, b = 0;
                foreach (var p in _players)
                    if (p.Team == 0) a++;
                    else if (p.Team == 1) b++;
                return a == 2 && b == 2;
            }
        }

        /// <summary>Back to everyone for themselves.</summary>
        public void ClearTeams()
        {
            foreach (var p in _players) p.Team = -1;
            TeamNames[0] = Loc.T("Team 1");
            TeamNames[1] = Loc.T("Team 2");
        }

        public event Action<PlayerInfo> PlayerAdded;
        public event Action<PlayerInfo> PlayerRemoved;

        /// <summary>Adds a player with the first free id.</summary>
        public PlayerInfo Add(string displayName, bool isBot = false)
        {
            if (IsFull) throw new InvalidOperationException("All seats are taken");
            var player = new PlayerInfo(NextFreeId(), displayName, isBot);
            _players.Add(player);
            _players.Sort((a, b) => a.Id.Value.CompareTo(b.Id.Value));
            PlayerAdded?.Invoke(player);
            return player;
        }

        /// <summary>Adds a player with the given id (online — the room slot number).</summary>
        public PlayerInfo AddAt(PlayerId id, string displayName, bool isBot = false)
        {
            if (IsFull) throw new InvalidOperationException("All seats are taken");
            if (!id.IsValid || id.Value >= AbsoluteMaxPlayers || Find(id) != null) throw new ArgumentException($"Slot {id} is taken or invalid");
            var player = new PlayerInfo(id, displayName, isBot);
            _players.Add(player);
            _players.Sort((a, b) => a.Id.Value.CompareTo(b.Id.Value));
            PlayerAdded?.Invoke(player);
            return player;
        }

        public bool Remove(PlayerId id)
        {
            var player = Find(id);
            if (player == null) return false;
            _players.Remove(player);
            PlayerRemoved?.Invoke(player);
            return true;
        }

        public PlayerInfo Find(PlayerId id)
        {
            foreach (var p in _players)
                if (p.Id == id) return p;
            return null;
        }

        private PlayerId NextFreeId()
        {
            for (int i = 0; i < _maxPlayers; i++)
                if (Find(new PlayerId(i)) == null) return new PlayerId(i);
            throw new InvalidOperationException("No free id");
        }
    }
}
