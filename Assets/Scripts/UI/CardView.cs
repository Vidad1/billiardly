using PocketHex.Core;
using UnityEngine;

namespace PocketHex.UI
{
    /// <summary>
    /// Рисует карту в мультяшном стиле (временный IMGUI): лента редкости сверху, значок в круге,
    /// название, описание, внизу — «BUFF» / «DEBUFF». Бафф — зелёноватая карта, дебафф — розоватая.
    /// </summary>
    public static class CardView
    {
        public static readonly Color BuffFill = new Color(0.86f, 0.95f, 0.82f);
        public static readonly Color DebuffFill = new Color(0.99f, 0.86f, 0.84f);

        public static Color RarityColor(CardRarity rarity) => rarity switch
        {
            CardRarity.Rare => new Color(0.27f, 0.55f, 0.92f),
            CardRarity.Epic => new Color(0.66f, 0.36f, 0.9f),
            _ => new Color(0.55f, 0.55f, 0.58f),
        };

        public static Color KindColor(CardKind kind) =>
            kind == CardKind.Buff ? new Color(0.3f, 0.68f, 0.32f) : new Color(0.88f, 0.33f, 0.3f);

        /// <summary>Нарисовать карту. Возвращает true, если по ней кликнули (только когда interactive).</summary>
        public static bool Draw(Rect r, CardDefinition card, bool interactive, bool dim = false, bool selected = false)
        {
            bool hover = interactive && r.Contains(Event.current.mousePosition);
            var rect = hover ? new Rect(r.x, r.y - 6, r.width, r.height) : r;
            float s = r.width / 120f; // масштаб относительно «стандартной» карты 120×164

            if (selected)
                Gui.Round(new Rect(rect.x - 8 * s, rect.y - 8 * s, rect.width + 16 * s, rect.height + 16 * s), new Color(1f, 0.85f, 0.25f), 18 * s);
            Gui.Card(rect, card.Kind == CardKind.Buff ? BuffFill : DebuffFill, 12f * s, Mathf.Max(2f, 3f * s));

            // лента редкости
            var rarity = RarityColor(card.Rarity);
            var ribbon = new Rect(rect.x + 6 * s, rect.y + 6 * s, rect.width - 12 * s, 18 * s);
            Gui.Round(ribbon, rarity, 7 * s);
            Gui.Text(ribbon, card.Rarity.ToString().ToUpperInvariant(), Mathf.RoundToInt(11 * s), Color.white, TextAnchor.MiddleCenter);

            // значок
            float d = 44 * s;
            var icon = new Rect(rect.center.x - d / 2, rect.y + 30 * s, d, d);
            Gui.Round(new Rect(icon.x - 3 * s, icon.y - 3 * s, d + 6 * s, d + 6 * s), Gui.Ink, (d + 6 * s) / 2);
            Gui.Round(icon, KindColor(card.Kind), d / 2);
            Gui.OutlinedLabel(icon, card.Icon, Mathf.RoundToInt((card.Icon.Length > 3 ? 12 : 16) * s), Color.white);

            // название и описание
            Gui.Paragraph(new Rect(rect.x + 4 * s, rect.y + 80 * s, rect.width - 8 * s, 22 * s), card.Name, Mathf.RoundToInt(14 * s), Gui.Ink,
                TextAnchor.MiddleCenter, bold: true);
            Gui.Paragraph(new Rect(rect.x + 7 * s, rect.y + 102 * s, rect.width - 14 * s, 44 * s), card.Description, Mathf.RoundToInt(11 * s),
                new Color(0.25f, 0.22f, 0.27f));

            // тип
            Gui.Text(new Rect(rect.x, rect.yMax - 20 * s, rect.width, 16 * s), card.Kind == CardKind.Buff ? "BUFF" : "DEBUFF",
                Mathf.RoundToInt(10 * s), KindColor(card.Kind), TextAnchor.MiddleCenter);

            if (dim) Gui.Round(rect, new Color(0.1f, 0.08f, 0.12f, 0.45f), 12f * s);
            return interactive && GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        /// <summary>Маленькая плашка сыгранной карты: значок и название (над столом, пока идёт удар).</summary>
        public static void Badge(Rect r, CardDefinition card, Color playerColor)
        {
            Gui.Card(r, card.Kind == CardKind.Buff ? BuffFill : DebuffFill, 10f, 2f);
            Gui.Round(new Rect(r.x + 5, r.y + 5, 6, r.height - 10), playerColor, 3f);
            var icon = new Rect(r.x + 16, r.y + 4, r.height - 8, r.height - 8);
            Gui.Round(icon, KindColor(card.Kind), icon.height / 2);
            Gui.OutlinedLabel(icon, card.Icon, card.Icon.Length > 3 ? 8 : 11, Color.white);
            Gui.Text(new Rect(icon.xMax + 6, r.y, r.width - icon.width - 26, r.height), card.Name, 13, Gui.Ink);
        }
    }
}
