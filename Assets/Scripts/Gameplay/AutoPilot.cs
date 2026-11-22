using System.Linq;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Debug: "autopilot" for your own player — takes the first draft card, ends the card window at once
    /// and shoots like a medium bot. Used to test an online match without a second person:
    /// a copy of the game is started with -bl-autoplay (with -bl-trace it logs the match state every 2 s).
    /// In the Editor it is toggled by the DevBridge command AutoPilot.DebugToggle.
    /// </summary>
    public sealed class AutoPilot : MonoBehaviour
    {
        private static bool _forced;

        // in this project static fields survive between Play runs — an autopilot turned on for a test is switched off
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay() => _forced = false;
        private static bool CommandLine(string key) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), key) >= 0;

        public static bool Enabled => _forced || CommandLine("-bl-autoplay");

        private GameManager _game;
        private float _next, _nextTrace;
        private int _shotTurn = -1;
        private float _overSince = -1f;
        private readonly System.Random _rng = new System.Random();
        private bool _trace;

        public void Init(GameManager game)
        {
            _game = game;
            _trace = CommandLine("-bl-trace");
        }

        private void Update()
        {
            if (_game == null || _game.Match == null) return;
            float now = Time.unscaledTime;
            if (_trace && now >= _nextTrace)
            {
                _nextTrace = now + 2f;
                Debug.Log("[Матч-трасса] " + GameManager.DebugState() + " | " + CardController.DebugState() + " | звуки: " + PocketHex.Audio.Sfx.DebugStats());
            }

            if (!Enabled || now < _next) return;
            if (_game.Match.IsOver)
            {
                // match results — back to the room after 3 s
                if (_overSince < 0f) _overSince = now;
                else if (now - _overSince > 3f) _game.BackToRoom();
                return;
            }
            var me = _game.LocalPlayer;
            var cards = _game.Cards;
            if (me == null || cards == null) return;

            if (cards.Cards.DraftInProgress && cards.Cards.PendingDraft.Contains(me.Id))
            {
                _game.Submit(new PickCardCommand(me.Id, 0));
                _next = now + 1f;
                return;
            }

            if (cards.WindowOpen && !cards.IsDone(me.Id))
            {
                _game.Submit(new EndCardsCommand(me.Id));
                _next = now + 1f;
                return;
            }

            if (_game.AimingNow && _game.Match.Current == me && _shotTurn != _game.Match.TurnNumber)
            {
                _shotTurn = _game.Match.TurnNumber;
                var shot = BotBrain.ChooseQuick(_game.Table, BotLevel.Medium, _rng);
                _game.Submit(new ShotCommand(me.Id, shot.Angle, shot.Power));
                _next = now + 1f;
            }
        }

        public static string DebugToggle()
        {
            _forced = !_forced;
            return _forced ? "автопилот включён" : "автопилот выключен";
        }
    }
}
