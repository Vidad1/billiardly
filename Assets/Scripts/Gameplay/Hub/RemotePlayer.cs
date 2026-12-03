using PocketHex.Audio;
using PocketHex.Net;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Another person's character in the online room: smoothly walks to the last received position,
    /// sits on the chair or stool their player sits on. Hidden until a position arrives.
    /// </summary>
    public sealed class RemotePlayer : MonoBehaviour
    {
        public CharacterAvatar Avatar { get; private set; }
        public int Slot { get; private set; }
        public string Name { get; set; }
        public string LookJson { get; set; }
        public int Seat { get; private set; } = -1;
        public bool HasPose { get; private set; }

        private HubPose _target;

        public void Init(CharacterAvatar avatar, int slot)
        {
            Avatar = avatar;
            Slot = slot;
            gameObject.SetActive(false);
        }

        public void SetTarget(HubPose pose)
        {
            _target = pose;
            if (HasPose) return;
            // first position — straight to the spot, without "driving" across the whole room
            HasPose = true;
            transform.SetPositionAndRotation(new Vector3(pose.X, HubLayout.FloorY, pose.Z), Quaternion.Euler(0f, pose.Yaw, 0f));
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (!HasPose) return;
            int seat = _target.Seat >= 0 && _target.Seat < HubLayout.Seats.Length ? _target.Seat : -1;
            if (seat != Seat)
            {
                Sfx.Play(SoundId.Chair, transform.position, seat >= 0 ? 1f : 0.7f);
                if (seat >= 0)
                {
                    var s = HubLayout.Seats[seat];
                    transform.SetPositionAndRotation(new Vector3(s.seat.x, HubLayout.FloorY - CharacterAvatar.SitDrop(s.height), s.seat.z),
                        Quaternion.LookRotation(new Vector3(s.look.x, 0f, s.look.z)));
                    Avatar.Sit(s.legs);
                }
                else
                {
                    Avatar.Stand();
                    transform.position = new Vector3(_target.X, HubLayout.FloorY, _target.Z);
                }

                Seat = seat;
            }

            if (Seat >= 0)
            {
                Avatar.Walk = 0f;
                return;
            }

            // smoothing: catch up with the last position (arrives ~15 times per second)
            float k = 1f - Mathf.Exp(-12f * Time.deltaTime);
            var target = new Vector3(_target.X, HubLayout.FloorY, _target.Z);
            transform.position = Vector3.Lerp(transform.position, target, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _target.Yaw, 0f), k);
            Avatar.Walk = _target.Walk;
        }

        private Renderer[] _renderers;

        /// <summary>Above the character's highest point (hat, cap) — for the name tag.</summary>
        public Vector3 TagPosition
        {
            get
            {
                _renderers ??= Avatar.GetComponentsInChildren<Renderer>();
                float top = transform.position.y + 1.9f;
                foreach (var r in _renderers)
                    if (r != null && r.enabled && r.gameObject.activeInHierarchy) top = Mathf.Max(top, r.bounds.max.y);
                return new Vector3(transform.position.x, top + 0.14f, transform.position.z);
            }
        }

        /// <summary>Appearance changed — recompute the height (a different hat).</summary>
        public void ResetBounds() => _renderers = null;
    }
}
