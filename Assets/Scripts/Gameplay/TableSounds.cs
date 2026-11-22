using PocketHex.Audio;
using PocketHex.Simulation;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Table sounds: ball on ball, ball on cushion, ball into a pocket — from physics events (volume follows impact speed).
    /// Online clients have no physics: the same sounds come from the host along with the ball positions (NetMatch).
    /// </summary>
    public sealed class TableSounds : MonoBehaviour
    {
        private TablePhysics _table;

        public void Init(TablePhysics table)
        {
            _table = table;
            _table.EventRaised += OnEvent;
        }

        private void OnDestroy()
        {
            if (_table != null) _table.EventRaised -= OnEvent;
        }

        private void OnEvent(ShotEvent e)
        {
            var ball = _table.Find(e.BallA);
            var at = ball != null ? ball.transform.position : _table.transform.position;
            Play(e.Type, at, e.ImpactSpeed);
        }

        /// <summary>Sound of a table event (also for events received over the network).</summary>
        public static void Play(ShotEventType type, Vector3 at, float speed)
        {
            switch (type)
            {
                case ShotEventType.BallBall:
                    Sfx.Play(SoundId.BallClack, at, Mathf.Clamp(speed / 2.2f, 0.06f, 1f), Mathf.Lerp(0.95f, 1.06f, Mathf.Clamp01(speed / 3f)));
                    break;
                case ShotEventType.Cushion:
                    Sfx.Play(SoundId.Cushion, at, Mathf.Clamp(speed / 2.5f, 0.05f, 1f));
                    break;
                default:
                    Sfx.Play(SoundId.Pocket, at);
                    break;
            }
        }
    }
}
