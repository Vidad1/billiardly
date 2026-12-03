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
        [Tooltip("Части модели, которые красятся в цвет игрока")]
        [SerializeField] private Renderer[] accentRenderers;

        [Tooltip("Наклон кия по умолчанию: задняя часть приподнята (градусы)")]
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

        private Transform _headAnchor;

        /// <summary>A point above the butt (back end) of the cue — the player's head floats there. Moves with the cue elevation.</summary>
        public Transform HeadAnchor
        {
            get
            {
                if (_headAnchor != null) return _headAnchor;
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

                _headAnchor = new GameObject("HeadAnchor").transform;
                _headAnchor.SetParent(parent, false);
                _headAnchor.localPosition = new Vector3(0f, 0.13f, back + 0.06f);
                return _headAnchor;
            }
        }

        /// <summary>
        /// Cue elevation in degrees: the back end rises (the cue extends back along −Z,
        /// a +angle rotation around X lifts it above the table).
        /// </summary>
        public void SetElevation(float degrees)
        {
            if (model != null) model.localRotation = Quaternion.Euler(degrees, 0f, 0f);
        }

        public void PlaceAt(Vector3 position, Quaternion rotation) => transform.SetPositionAndRotation(position, rotation);

        public void SetActiveTurn(bool active)
        {
            if (model != null) model.localPosition = active ? new Vector3(0f, 0.005f, 0f) : Vector3.zero;
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);
    }
}
