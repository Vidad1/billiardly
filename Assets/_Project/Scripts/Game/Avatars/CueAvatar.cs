using PocketHex.Core.Players;
using PocketHex.Game.Visuals;
using UnityEngine;

namespace PocketHex.Game.Avatars
{
    /// <summary>
    /// Аватар-кий. Корень стоит в точке удара (кончик кия), кий уходит назад вдоль -forward.
    /// Сейчас кий собран из цилиндров; в блоке «3D-модели» заменится моделью из Blender со скинами.
    /// </summary>
    public sealed class CueAvatar : MonoBehaviour, IPlayerAvatar
    {
        public const float CueLength = 1.45f;
        private const float ButtRadius = 0.0145f;
        private const float TipRadius = 0.0065f;

        public PlayerId Owner { get; private set; }
        public Transform Root => transform;

        private Transform _model;
        private Renderer[] _renderers;
        private Color _color;

        public static CueAvatar Create(Transform parent, PlayerInfo player)
        {
            var go = new GameObject($"Cue_{player.DisplayName}");
            go.transform.SetParent(parent, false);
            var avatar = go.AddComponent<CueAvatar>();
            avatar.Owner = player.Id;
            avatar._color = Palette.Player(player.ColorIndex);
            avatar.BuildModel();
            return avatar;
        }

        private void BuildModel()
        {
            _model = new GameObject("Model").transform;
            _model.SetParent(transform, false);

            // Кий лежит вдоль локальной оси Z: кончик в 0, турняк в -CueLength. Небольшой подъём задней части.
            _model.localRotation = Quaternion.Euler(-4f, 0f, 0f);

            var shaft = Segment("Shaft", 0f, CueLength * 0.62f, TipRadius * 1.15f, new Color(0.93f, 0.85f, 0.66f));
            var butt = Segment("Butt", CueLength * 0.62f, CueLength, ButtRadius, _color);
            var tip = Segment("Tip", 0f, 0.012f, TipRadius * 1.1f, new Color(0.25f, 0.45f, 0.85f));
            _renderers = new[] { shaft, butt, tip };
        }

        /// <summary>Цилиндр от distFrom до distTo назад от кончика.</summary>
        private Renderer Segment(string name, float distFrom, float distTo, float radius, Color color)
        {
            var go = Shapes.Create(PrimitiveType.Cylinder, name, _model, color, 0.6f);
            float len = distTo - distFrom;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localPosition = new Vector3(0, 0, -(distFrom + len / 2));
            go.transform.localScale = new Vector3(radius * 2, len / 2, radius * 2);
            return go.GetComponent<Renderer>();
        }

        public void PlaceAt(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
        }

        public void SetActiveTurn(bool active)
        {
            // Активный кий чуть приподнят и «ярче» — простая подсказка, чей ход.
            _model.localPosition = active ? new Vector3(0, 0.01f, 0) : Vector3.zero;
            foreach (var r in _renderers) r.enabled = true;
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);
    }
}
