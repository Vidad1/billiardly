using System;
using System.Collections.Generic;

namespace PocketHex.Core
{
    /// <summary>Список участников матча (2–4 игрока, люди и боты).</summary>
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

        public event Action<PlayerInfo> PlayerAdded;
        public event Action<PlayerInfo> PlayerRemoved;

        /// <summary>Добавляет игрока с первым свободным идентификатором.</summary>
        public PlayerInfo Add(string displayName, bool isBot = false)
        {
            if (IsFull) throw new InvalidOperationException("Все места заняты");
            var player = new PlayerInfo(NextFreeId(), displayName, isBot);
            _players.Add(player);
            _players.Sort((a, b) => a.Id.Value.CompareTo(b.Id.Value));
            PlayerAdded?.Invoke(player);
            return player;
        }

        /// <summary>Добавляет игрока с заданным идентификатором (в сети — номер места в комнате).</summary>
        public PlayerInfo AddAt(PlayerId id, string displayName, bool isBot = false)
        {
            if (IsFull) throw new InvalidOperationException("Все места заняты");
            if (!id.IsValid || id.Value >= AbsoluteMaxPlayers || Find(id) != null) throw new ArgumentException($"Место {id} занято или неверно");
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
            throw new InvalidOperationException("Нет свободного идентификатора");
        }
    }
}
