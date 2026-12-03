using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// The player's head floating above the back end of the cue: follows the cue point, sways slightly
    /// and looks the same way the cue points (along the shot). When the cue stands upright (waiting, or after the shot) the head
    /// moves beside its top, a little lower, and faces the table.
    /// Bad Angle: while the card holds a player, their head stays at the spot where they stand — inside the rope barriers —
    /// even when the cue turns out past the ropes, and faces the table instead of turning with the cue;
    /// when the card ends it glides back onto the cue's end.
    /// </summary>
    public sealed class CueHead : MonoBehaviour
    {
        public const float Scale = 0.8f;
        private const float HideDistance = 1.2f;
        private const float SideOffset = 0.2f; // from a standing cue to the head's center

        private PlayerCue _cue;
        private Renderer[] _renderers;

        /// <summary>The cards shown on this head (fog, blindfold, sunglasses…).</summary>
        public HeadCardFx Cards { get; private set; }

        public PlayerCue Cue => _cue;
        private Vector3 _headOffset;
        private float _seed;
        private bool _shown = true;
        private float _pin; // 0 — on the cue's end, 1 — at the pinned spot (smoothly between)

        /// <summary>
        /// Where this cue's head must stay (world point) and which way it faces, or null — it follows the cue.
        /// Set by the game (Bad Angle).
        /// </summary>
        public static System.Func<PlayerCue, (Vector3 spot, Vector3 facing)?> PinTo;

        public static CueHead Create(CharacterAvatar prefab, PlayerCue cue, PocketHex.Core.Appearance look)
        {
            var avatar = Instantiate(prefab);
            avatar.name = "Head_" + cue.name;
            avatar.Apply(look);
            avatar.HeadOnly();
            avatar.transform.localScale = Vector3.one * Scale;
            var head = avatar.gameObject.AddComponent<CueHead>();
            head._cue = cue;
            head._headOffset = avatar.HeadCenterLocal * Scale;
            head._seed = Random.Range(0f, 6f);
            head._renderers = avatar.GetComponentsInChildren<Renderer>(true);
            head.Cards = avatar.gameObject.AddComponent<HeadCardFx>();
            head.Cards.Init(avatar.Head);
            head.LateUpdate();
            return head;
        }

        private Vector3 _pinSpot;
        private Vector3 _pinFacing = Vector3.forward;

        private void LateUpdate()
        {
            if (_cue == null) return;
            float bob = Mathf.Sin(Time.time * 2.2f + _seed) * 0.015f;
            var center = _cue.HeadPoint + Vector3.up * (0.12f + bob);
            // a standing cue (waiting, or after the shot): the head is beside its top, a little lower, facing the table
            float up = Mathf.SmoothStep(0f, 1f, _cue.Upright);
            var toTable = _cue.transform.up;
            toTable.y = 0f;
            toTable = toTable.sqrMagnitude > 1e-4f ? toTable.normalized : Vector3.forward;
            if (up > 0f)
            {
                var side = Vector3.Cross(Vector3.up, toTable);
                var beside = _cue.ButtPoint + Vector3.down * (0.16f - bob) + side * SideOffset + toTable * 0.03f;
                center = Vector3.Lerp(center, beside, up);
            }
            var pinned = PinTo?.Invoke(_cue);
            _pin = Mathf.MoveTowards(_pin, pinned.HasValue ? 1f : 0f, Time.deltaTime * 3f);
            if (pinned.HasValue)
            {
                _pinSpot = pinned.Value.spot;
                if (pinned.Value.facing.sqrMagnitude > 1e-6f) _pinFacing = pinned.Value.facing;
            }
            if (_pin > 0f)
            {
                var spot = new Vector3(_pinSpot.x, center.y, _pinSpot.z);
                center = Vector3.Lerp(center, spot, Mathf.SmoothStep(0f, 1f, _pin));
            }
            var cam = Camera.main;

            // the head hides with the cue and when the camera is very close (for the shooter — otherwise it blocks the table)
            bool visible = _cue != null && _cue.gameObject.activeInHierarchy &&
                           (cam == null || (cam.transform.position - center).sqrMagnitude > HideDistance * HideDistance);
            if (visible != _shown)
            {
                _shown = visible;
                foreach (var r in _renderers) if (r != null) r.enabled = visible; // the head's own parts; the card effects follow it themselves
            }

            // looks along the cue — from the butt to the tip (the cue model's tip is at +Z)
            var along = _cue.AimForward;
            var look = Vector3.Lerp(new Vector3(along.x, 0f, along.z).normalized, toTable, up);
            var rot = look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look.normalized) : transform.rotation;
            var face = new Vector3(_pinFacing.x, 0f, _pinFacing.z);
            if (_pin > 0f && face.sqrMagnitude > 1e-6f) // Bad Angle: faces the table, the cue turns on its own
                rot = Quaternion.Slerp(rot, Quaternion.LookRotation(face.normalized), Mathf.SmoothStep(0f, 1f, _pin));
            transform.rotation = rot;
            transform.position = center - rot * _headOffset;
        }
    }
}
