using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// How a player is represented in the world. For now it's a cue; a character could be added later
    /// who walks around the room and "turns into" a cue at the table — the match works with this interface.
    /// </summary>
    public interface IPlayerAvatar
    {
        PlayerId Owner { get; }
        void PlaceAt(Vector3 position, Quaternion rotation);
        void SetActiveTurn(bool active);
        void SetVisible(bool visible);
    }

    /// <summary>
    /// The player's cue (component on the Cue prefab). The root is the cue tip; the cue extends back along −Z.
    /// The player color tints the renderers in accentRenderers (in the model — the inlays on the butt).
    /// </summary>
    public sealed class PlayerCue : MonoBehaviour, IPlayerAvatar
    {
        [Tooltip("Model parts painted in the player color")]
        [SerializeField] private Renderer[] accentRenderers;

        [Tooltip("Default cue tilt: the butt is raised (degrees)")]
        [SerializeField] private float elevation = 5f;

        [SerializeField] private Transform model;

        public PlayerId Owner { get; private set; }

        public void Init(PlayerInfo player, Color color)
        {
            Owner = player.Id;
            name = $"Cue_{player.DisplayName}";
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            // Only the inlay materials are tinted (name contains "Accent"); other cue parts are left alone.
            foreach (var r in accentRenderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name.Contains("Accent")) r.SetPropertyBlock(block, i);
            }
            SetElevation(elevation);
        }

        public float DefaultElevation => elevation;

        /// <summary>
        /// Cue skin (cosmetics): inlay color, gold / neon. Classic — the player color.
        /// </summary>
        public void ApplySkin(CosmeticItem skin, Color playerColor)
        {
            var block = CosmeticLook.Block(skin, playerColor);
            foreach (var r in accentRenderers)
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name.Contains("Accent")) r.SetPropertyBlock(block, i);
            }
        }

        private float _elev, _lift, _flip, _flipTarget;
        private float? _back;
        private GameObject _rays;

        /// <summary>How far the butt reaches back from the tip (local −Z of the model, a negative number).</summary>
        private float Back
        {
            get
            {
                if (_back.HasValue) return _back.Value;
                var parent = model != null ? model : transform;
                float back = 0f;
                foreach (var mf in parent.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    var b = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                        var local = parent.InverseTransformPoint(mf.transform.TransformPoint(corner));
                        back = Mathf.Min(back, local.z);
                    }
                }

                _back = back;
                return back;
            }
        }

        /// <summary>
        /// A point above the back end of the cue — the player's head floats there. Moves with the cue elevation; stays at the
        /// back when Mouse Inverse turns the cue round (the player then strikes with the butt).
        /// </summary>
        public Vector3 HeadPoint => transform.TransformPoint(Quaternion.Euler(_elev, 0f, 0f) * new Vector3(0f, 0.13f, Back + 0.06f));

        /// <summary>Where the cue points (from the back end to the ball), with its elevation.</summary>
        public Vector3 AimForward => transform.TransformDirection(Quaternion.Euler(_elev, 0f, 0f) * Vector3.forward);

        /// <summary>
        /// Cue elevation in degrees: the back end rises (the cue extends back along −Z,
        /// a +angle rotation around X lifts it above the table).
        /// </summary>
        public void SetElevation(float degrees)
        {
            _elev = degrees;
            ApplyModel();
        }

        /// <summary>Mouse Inverse: the cue flips over (up and round) and the player strikes with the butt; false — back.</summary>
        public void SetFlipped(bool flipped)
        {
            float target = flipped ? 1f : 0f;
            if (Mathf.Approximately(target, _flipTarget)) return;
            _flipTarget = target;
            if (isActiveAndEnabled) PocketHex.Audio.Sfx.Play(PocketHex.Audio.SoundId.Whoosh, transform.position);
        }

        /// <summary>Double Points: golden rays come off the cue.</summary>
        public void SetGoldRays(bool on)
        {
            if (on && _rays == null) _rays = CardVisuals.CueRays(model != null ? model : transform, Back);
            if (_rays != null) _rays.SetActive(on);
        }

        private void Update()
        {
            if (Mathf.Approximately(_flip, _flipTarget)) return;
            _flip = Mathf.MoveTowards(_flip, _flipTarget, Time.deltaTime / FlipSeconds);
            ApplyModel();
        }

        private const float FlipSeconds = 0.7f;

        /// <summary>The model's pose: the elevation (around the tip) over the flip (around the cue's middle, lifted so it clears the table).</summary>
        private void ApplyModel()
        {
            if (model == null) return;
            var e = Quaternion.Euler(_elev, 0f, 0f);
            float t = Mathf.SmoothStep(0f, 1f, _flip);
            var center = new Vector3(0f, 0f, Back * 0.5f);
            var f = Quaternion.Euler(180f * t, 0f, 0f);
            var raise = Vector3.up * (Mathf.Sin(Mathf.PI * t) * -Back * 0.55f + _lift);
            model.localRotation = e * f;
            model.localPosition = e * (center - f * center) + raise;
        }

        public void PlaceAt(Vector3 position, Quaternion rotation) => transform.SetPositionAndRotation(position, rotation);

        public void SetActiveTurn(bool active)
        {
            _lift = active ? 0.005f : 0f;
            ApplyModel();
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);
    }
}
