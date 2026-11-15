using System;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// То, с чем можно взаимодействовать в комнате: навести прицел (центр экрана) и нажать E (или ЛКМ).
    /// Коллайдер — триггер (через него можно пройти, но луч из глаз его находит).
    /// Подсветка — лёгкое свечение рендереров из Highlight.
    /// </summary>
    public sealed class Interactable : MonoBehaviour
    {
        public string Prompt = "Interact";
        public float MaxDistance = 2.4f;
        public Action OnUse;
        public Func<bool> Enabled;
        public Renderer[] Highlight = Array.Empty<Renderer>();

        private bool _hovered;
        private MaterialPropertyBlock _block;

        public bool IsEnabled => Enabled == null || Enabled();

        public static Interactable Create(string name, Vector3 center, Vector3 size, string prompt, Action onUse, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.position = center;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            box.isTrigger = true;
            var it = go.AddComponent<Interactable>();
            it.Prompt = prompt;
            it.OnUse = onUse;
            return it;
        }

        public void SetHovered(bool hovered)
        {
            if (_hovered == hovered) return;
            _hovered = hovered;
            _block ??= new MaterialPropertyBlock();
            foreach (var r in Highlight)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor("_EmissionColor", hovered ? new Color(0.35f, 0.32f, 0.2f) : Color.black);
                r.SetPropertyBlock(_block);
                foreach (var m in r.materials) m.EnableKeyword("_EMISSION");
            }
        }
    }
}
