using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// The player's head floating above the back end of the cue: follows the cue point, sways slightly
    /// and looks the same way the cue points (along the shot).
    /// </summary>
    public sealed class CueHead : MonoBehaviour
    {
        public const float Scale = 0.62f;
        private const float HideDistance = 1.2f;

        private Transform _anchor;
        private PlayerCue _cue;
        private Vector3 _headOffset;
        private float _seed;
        private bool _shown = true;

        public static CueHead Create(CharacterAvatar prefab, PlayerCue cue, PocketHex.Core.Appearance look)
        {
            var avatar = Instantiate(prefab);
            avatar.name = "Head_" + cue.name;
            avatar.Apply(look);
            avatar.HeadOnly();
            avatar.transform.localScale = Vector3.one * Scale;
            var head = avatar.gameObject.AddComponent<CueHead>();
            head._cue = cue;
            head._anchor = cue.HeadAnchor;
            head._headOffset = avatar.HeadCenterLocal * Scale;
            head._seed = Random.Range(0f, 6f);
            head.LateUpdate();
            return head;
        }

        private void LateUpdate()
        {
            if (_anchor == null) return;
            float bob = Mathf.Sin(Time.time * 2.2f + _seed) * 0.015f;
            var center = _anchor.position + Vector3.up * (0.12f + bob);
            var cam = Camera.main;

            // the head hides with the cue and when the camera is very close (for the shooter — otherwise it blocks the table)
            bool visible = _cue != null && _cue.gameObject.activeInHierarchy &&
                           (cam == null || (cam.transform.position - center).sqrMagnitude > HideDistance * HideDistance);
            if (visible != _shown)
            {
                _shown = visible;
                foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = visible;
            }

            // looks along the cue — from the butt to the tip (the cue model's tip is at +Z)
            var along = _anchor.parent != null ? _anchor.parent.forward : _cue != null ? _cue.transform.forward : Vector3.forward;
            var look = new Vector3(along.x, 0f, along.z);
            var rot = look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look.normalized) : transform.rotation;
            transform.rotation = rot;
            transform.position = center - rot * _headOffset;
        }
    }
}
