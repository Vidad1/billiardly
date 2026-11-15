using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Как игрок представлен в мире. Сейчас это кий; позже можно добавить персонажа,
    /// который ходит по комнате и «превращается» в кий у стола — матч работает с этим интерфейсом.
    /// </summary>
    public interface IPlayerAvatar
    {
        PlayerId Owner { get; }
        void PlaceAt(Vector3 position, Quaternion rotation);
        void SetActiveTurn(bool active);
        void SetVisible(bool visible);
    }

    /// <summary>
    /// Кий игрока (компонент на префабе Cue). Корень — кончик кия, кий уходит назад вдоль −Z.
    /// Цвет игрока красит рендереры из списка accentRenderers (в модели — вставки на турняке).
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
            // Красим только материалы-вставки (имя содержит «Accent»), остальные части кия не трогаем.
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
        /// Скин кия (косметика): цвет вставок, золото / неон. Classic — цвет игрока.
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

        /// <summary>Точка над турняком (задним концом) кия — там парит голова игрока. Двигается вместе с наклоном кия.</summary>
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
        /// Наклон кия в градусах: задняя часть поднимается (кий уходит назад вдоль −Z,
        /// поворот на +угол вокруг X поднимает его над столом).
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
