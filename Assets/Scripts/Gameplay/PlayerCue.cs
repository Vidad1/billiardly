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
