using PocketHex.Core;
using UnityEngine;

namespace PocketHex.UI
{
    /// <summary>
    /// Рисует карту в мультяшном стиле (временный IMGUI): зелёная — бафф, красная — дебафф.
    /// Сверху «BUFF» / «DEBUFF», в центре иконка в круге, ниже название, описание и длительность.
    /// Стандартный размер — 120×164, масштаб задаётся шириной прямоугольника.
    /// </summary>
    public static class CardView
    {
        public static readonly Color BuffFill = new Color(0.5f, 0.78f, 0.4f);
        public static readonly Color DebuffFill = new Color(0.9f, 0.4f, 0.36f);
        private static readonly Color BuffDark = new Color(0.25f, 0.5f, 0.22f);
        private static readonly Color DebuffDark = new Color(0.6f, 0.18f, 0.17f);
        private static readonly Color Paper = new Color(0.99f, 0.96f, 0.9f);

        public static Color KindColor(CardKind kind) => kind == CardKind.Buff ? BuffFill : DebuffFill;
        private static Color DarkColor(CardKind kind) => kind == CardKind.Buff ? BuffDark : DebuffDark;

        /// <summary>
        /// Нарисовать карту. selected — выбранная стрелками (чуть больше и с жёлтой рамкой),
        /// dim — недоступная сейчас (серая). Возвращает true при клике мышью (если clickable).
        /// </summary>
        public static bool Draw(Rect r, CardDefinition card, bool selected = false, bool dim = false, bool clickable = false)
        {
            var rect = r;
            if (selected)
            {
                float grow = 0.12f;
                rect = new Rect(r.x - r.width * grow / 2, r.y - r.height * grow, r.width * (1 + grow), r.height * (1 + grow));
            }

            float s = rect.width / 120f;
            if (selected)
                Gui.Round(new Rect(rect.x - 6 * s, rect.y - 6 * s, rect.width + 12 * s, rect.height + 12 * s), new Color(1f, 0.85f, 0.25f), 18 * s);

            var fill = KindColor(card.Kind);
            if (dim) fill = Color.Lerp(fill, new Color(0.55f, 0.55f, 0.58f), 0.8f);
            Gui.Card(rect, fill, 12f * s, Mathf.Max(2f, 3f * s));

            // тип карты
            Gui.OutlinedLabel(new Rect(rect.x, rect.y + 3 * s, rect.width, 20 * s), card.Kind == CardKind.Buff ? "BUFF" : "DEBUFF",
                Mathf.RoundToInt(12 * s), Color.white);

            // иконка
            float d = 54 * s;
            var circle = new Rect(rect.center.x - d / 2, rect.y + 24 * s, d, d);
            Gui.Round(new Rect(circle.x - 3 * s, circle.y - 3 * s, d + 6 * s, d + 6 * s), Gui.Ink, (d + 6 * s) / 2);
            Gui.Round(circle, dim ? new Color(0.4f, 0.4f, 0.43f) : DarkColor(card.Kind), d / 2);
            var icon = CardIcons.Get(card.Id);
            float id = d * 0.82f;
            var iconColor = dim ? new Color(1f, 1f, 1f, 0.55f) : Color.white;
            GUI.DrawTexture(new Rect(circle.center.x - id / 2, circle.center.y - id / 2, id, id), icon, ScaleMode.ScaleToFit, true, 0f, iconColor, 0f, 0f);

            // название
            Gui.OutlinedLabel(new Rect(rect.x + 2 * s, rect.y + 82 * s, rect.width - 4 * s, 20 * s), card.Name, Mathf.RoundToInt(14 * s), Color.white);

            // описание на светлой плашке + длительность
            var paper = new Rect(rect.x + 7 * s, rect.y + 104 * s, rect.width - 14 * s, rect.height - 111 * s);
            Gui.Round(paper, dim ? new Color(0.85f, 0.85f, 0.85f) : Paper, 8 * s);
            Gui.Paragraph(new Rect(paper.x + 3 * s, paper.y + 2 * s, paper.width - 6 * s, paper.height - 16 * s), card.Description,
                Mathf.RoundToInt(10 * s), new Color(0.22f, 0.2f, 0.25f), TextAnchor.MiddleCenter);
            Gui.Text(new Rect(paper.x, paper.yMax - 15 * s, paper.width, 13 * s), card.DurationText, Mathf.RoundToInt(9 * s),
                DarkColor(card.Kind), TextAnchor.MiddleCenter);

            return clickable && GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        /// <summary>Маленькая плашка действующего эффекта: иконка, название, сколько осталось.</summary>
        /// <summary>Плашка действующего эффекта; count &gt; 1 — одинаковые карты сложились («×2» вместо двух плашек).</summary>
        public static void Badge(Rect r, CardEffect effect, Color playerColor, int count = 1)
        {
            var card = effect.Definition;
            Gui.Card(r, KindColor(card.Kind), 10f, 2f);
            Gui.Round(new Rect(r.x + 5, r.y + 5, 6, r.height - 10), playerColor, 3f);
            var circle = new Rect(r.x + 15, r.y + 3, r.height - 6, r.height - 6);
            Gui.Round(circle, DarkColor(card.Kind), circle.height / 2);
            GUI.DrawTexture(new Rect(circle.x + 2, circle.y + 2, circle.width - 4, circle.height - 4), CardIcons.Get(card.Id));
            string left = effect.Permanent ? "∞" : effect.TurnsLeft.ToString();
            string name = count > 1 ? $"{card.Name} ×{count}" : card.Name;
            Gui.OutlinedLabel(new Rect(circle.xMax + 5, r.y, r.width - circle.width - 48, r.height), name, 13, Color.white, TextAnchor.MiddleLeft);
            Gui.OutlinedLabel(new Rect(r.xMax - 30, r.y, 24, r.height), left, 14, Color.white);
        }

        /// <summary>Компактная плашка — только значок (когда эффектов много); внизу справа — «×2», вверху — сколько ходов.</summary>
        public static void BadgeIcon(Rect r, CardEffect effect, Color playerColor, int count = 1)
        {
            var card = effect.Definition;
            Gui.Round(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), Gui.Ink, (r.width + 4) / 2);
            Gui.Round(r, DarkColor(card.Kind), r.width / 2);
            Gui.Round(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), KindColor(card.Kind), (r.width - 6) / 2);
            GUI.DrawTexture(new Rect(r.x + 5, r.y + 5, r.width - 10, r.height - 10), CardIcons.Get(card.Id));
            Gui.Round(new Rect(r.center.x - 8, r.yMax + 2, 16, 4), playerColor, 2f);
            if (count > 1) Gui.OutlinedLabel(new Rect(r.xMax - 18, r.yMax - 18, 26, 20), $"×{count}", 15, Color.white);
            if (!effect.Permanent) Gui.OutlinedLabel(new Rect(r.xMax - 12, r.y - 7, 20, 18), effect.TurnsLeft.ToString(), 13, Color.white);
        }
    }
}
