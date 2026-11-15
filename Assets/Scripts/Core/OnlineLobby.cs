using System;
using System.Collections.Generic;
using System.Linq;

namespace PocketHex.Core
{
    /// <summary>Участник сетевой комнаты (то, что хост рассылает всем).</summary>
    [Serializable]
    public sealed class LobbyMember
    {
        public ulong clientId;
        public int slot;              // номер места 0..3 = PlayerId в матче = цвет игрока
        public string name = "Player";
        public Appearance look = new Appearance();
        public bool ready;            // нажал Ready у стола
        public float startSeat = -1f; // точка у стола, где нажал Ready
        public bool spectator;        // зашёл во время матча — смотрит, играет со следующего
        public int score;             // очки в идущем матче (видят те, кто в комнате)
        public string authId = "";    // игрок в сервисе комнат Unity (чтобы хост мог освободить место вылетевшего)

        public LobbyMember Clone()
        {
            var m = (LobbyMember)MemberwiseClone();
            m.look = look?.Clone() ?? new Appearance();
            return m;
        }
    }

    /// <summary>Начало сетевого матча (хост рассылает всем): общее зерно случайности для раздачи и состав.</summary>
    [Serializable]
    public sealed class OnlineMatchStart
    {
        public int seed;
        public List<LobbyMember> players = new List<LobbyMember>();

        /// <summary>Состав матча: места = PlayerId, ники из комнаты.</summary>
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
    /// Состав сетевой комнаты (ведёт хост): места 0..3 по порядку входа, готовность, зрители.
    /// Без Unity — проверяется тестами. Хост рассылает снимок (<see cref="Snapshot"/>) всем игрокам.
    /// </summary>
    [Serializable]
    public sealed class OnlineLobby
    {
        public const int MaxMembers = PlayerRoster.AbsoluteMaxPlayers;

        public List<LobbyMember> members = new List<LobbyMember>();
        public bool matchRunning;
        public int matchRound;        // круг идущего матча
        public int currentSlot = -1;  // чей сейчас ход

        public int Count => members.Count;
        public bool IsFull => members.Count >= MaxMembers;

        public LobbyMember Find(ulong clientId) => members.FirstOrDefault(m => m.clientId == clientId);
        public LobbyMember FindSlot(int slot) => members.FirstOrDefault(m => m.slot == slot);

        /// <summary>Добавить игрока на первое свободное место (или обновить ник и вид, если уже есть).</summary>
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

        /// <summary>Кто играет в ближайшем матче (не зрители).</summary>
        public IEnumerable<LobbyMember> Players => members.Where(m => !m.spectator);

        public int ReadyCount => Players.Count(m => m.ready);

        /// <summary>Все игроки у стола и их хотя бы двое — можно начинать.</summary>
        public bool AllReady => !matchRunning && Players.Count() >= 2 && Players.All(m => m.ready);

        /// <summary>Матч закончился: все снова в комнате, зрители становятся игроками, готовность сбрасывается.</summary>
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

        /// <summary>Одинаковые ники в комнате получают номер: «Alex», «Alex 2».</summary>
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
