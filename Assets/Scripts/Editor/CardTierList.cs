using System.Collections.Generic;
using System.Linq;
using PocketHex.Balance;
using PocketHex.Core;
using PocketHex.UI;
using UnityEditor;
using UnityEngine;

namespace PocketHex.EditorTools
{
    /// <summary>
    /// A tier list of the cards (Billiardly → Card Tier List): drag a card into a row to set its strength. The row sets the card's
    /// rating in the CardBalance asset and its draft weight from it (1.5 − 0.125·rating): the stronger the card, the rarer it comes up.
    /// Buffs and debuffs are drafted from separate pools, so a card's chance is its share of its own pool.
    /// Changes are saved at once and can be undone (Ctrl+Z); in Play mode they apply to the next draft.
    /// </summary>
    public sealed class CardTierList : EditorWindow
    {
        private const string AssetPath = "Assets/Resources/Balance/CardBalance.asset";
        private const float Tile = 92f, TileH = 104f, Gap = 6f, LabelW = 150f, Pad = 8f;

        private readonly struct Tier
        {
            public readonly string Name;
            public readonly int Rating;
            public readonly Color Color;

            public Tier(string name, int rating, Color color)
            {
                Name = name;
                Rating = rating;
                Color = color;
            }
        }

        // strongest (rarest) on top; the ratings are the ones the agreed balance uses (3–8) plus one more at each end
        private static readonly Tier[] Tiers =
        {
            new Tier("S", 9, new Color(1f, 0.5f, 0.5f)),
            new Tier("A", 8, new Color(1f, 0.72f, 0.5f)),
            new Tier("B", 7, new Color(1f, 0.87f, 0.5f)),
            new Tier("C", 6, new Color(1f, 1f, 0.5f)),
            new Tier("D", 5, new Color(0.75f, 1f, 0.5f)),
            new Tier("E", 4, new Color(0.5f, 1f, 0.6f)),
            new Tier("F", 3, new Color(0.5f, 0.9f, 1f)),
            new Tier("G", 2, new Color(0.6f, 0.7f, 1f)),
        };

        private CardBalance _balance;
        private Vector2 _scroll;
        private CardId? _drag;
        private Vector2 _dragOffset;
        private readonly Dictionary<int, Rect> _rowRects = new Dictionary<int, Rect>();
        private GUIStyle _name, _small, _tierName, _tierInfo;

        [MenuItem("Billiardly/Card Tier List", priority = 16)]
        public static void Open()
        {
            var w = GetWindow<CardTierList>("Card Tier List");
            w.minSize = new Vector2(640f, 480f);
        }

        private void OnEnable()
        {
            _balance = AssetDatabase.LoadAssetAtPath<CardBalance>(AssetPath);
            Undo.undoRedoPerformed += Repaint;
        }

        private void OnDisable() => Undo.undoRedoPerformed -= Repaint;

        private void Styles()
        {
            if (_name != null) return;
            _name = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 10, wordWrap = true };
            _small = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };
            _tierName = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 26 };
            _tierName.normal.textColor = new Color(0.12f, 0.12f, 0.12f);
            _tierInfo = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            _tierInfo.normal.textColor = new Color(0.15f, 0.15f, 0.15f);
        }

        private void OnGUI()
        {
            Styles();
            if (_balance == null)
            {
                EditorGUILayout.HelpBox($"No card balance at {AssetPath}. Create it: Billiardly → Create Balance Settings.", MessageType.Warning);
                if (GUILayout.Button("Reload")) OnEnable();
                return;
            }

            EditorGUILayout.LabelField("Drag a card into a row: higher rows are stronger cards and come up rarer. " +
                                       "The % is the card's chance among the buffs (or the debuffs). Saved at once; Ctrl+Z undoes.",
                EditorStyles.wordWrappedMiniLabel);
            Legend();

            var e = Event.current;
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            float width = position.width - 24f;
            var shares = Shares();
            _rowRects.Clear();
            foreach (var tier in Tiers)
            {
                var cards = _balance.cards.Where(c => TierOf(c.rating).Rating == tier.Rating).OrderBy(c => Kind(c.card)).ThenBy(c => Name(c.card)).ToList();
                int perRow = Mathf.Max(1, Mathf.FloorToInt((width - LabelW - Pad * 2f + Gap) / (Tile + Gap)));
                int lines = Mathf.Max(1, Mathf.CeilToInt(cards.Count / (float)perRow));
                var row = GUILayoutUtility.GetRect(width, lines * (TileH + Gap) - Gap + Pad * 2f);
                _rowRects[tier.Rating] = row;

                bool hover = _drag.HasValue && row.Contains(e.mousePosition);
                EditorGUI.DrawRect(row, hover ? new Color(0.36f, 0.36f, 0.4f) : new Color(0.2f, 0.2f, 0.22f));
                var label = new Rect(row.x, row.y, LabelW, row.height);
                EditorGUI.DrawRect(label, tier.Color);
                GUI.Label(new Rect(label.x, label.y + label.height * 0.5f - 30f, label.width, 32f), tier.Name, _tierName);
                GUI.Label(new Rect(label.x + 4f, label.y + label.height * 0.5f + 2f, label.width - 8f, 34f),
                    $"rating {tier.Rating}\nweight {CardCatalog.WeightForRating(tier.Rating):0.###}", _tierInfo);

                for (int i = 0; i < cards.Count; i++)
                {
                    var r = new Rect(row.x + LabelW + Pad + (i % perRow) * (Tile + Gap), row.y + Pad + (i / perRow) * (TileH + Gap), Tile, TileH);
                    var c = cards[i];
                    if (_drag == c.card) { EditorGUI.DrawRect(r, new Color(1f, 1f, 1f, 0.06f)); continue; }
                    DrawCard(r, c, shares.TryGetValue(c.card, out var s) ? s : 0f);
                    if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
                    {
                        _drag = c.card;
                        _dragOffset = e.mousePosition - r.position;
                        e.Use();
                    }
                    else if (e.type == EventType.ContextClick && r.Contains(e.mousePosition))
                    {
                        Menu(c);
                        e.Use();
                    }
                }

                GUILayout.Space(Gap);
            }

            if (_drag.HasValue)
            {
                var c = _balance.cards.FirstOrDefault(x => x.card == _drag.Value);
                if (c != null) DrawCard(new Rect(e.mousePosition - _dragOffset, new Vector2(Tile, TileH)), c, shares.TryGetValue(c.card, out var s) ? s : 0f, true);
                if (e.type == EventType.MouseUp)
                {
                    foreach (var kv in _rowRects)
                        if (kv.Value.Contains(e.mousePosition) && c != null) SetRating(c, kv.Key);
                    _drag = null;
                    e.Use();
                }

                if (e.type == EventType.MouseDrag) e.Use();
                Repaint();
            }

            EditorGUILayout.EndScrollView();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Select the asset", GUILayout.Width(140f))) Selection.activeObject = _balance;
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Reset to the agreed balance", GUILayout.Width(200f)) &&
                    EditorUtility.DisplayDialog("Card Tier List", "Put every card back to its default rating and draft weight? (Ctrl+Z undoes)", "Reset", "Cancel"))
                    ResetRatings();
            }
        }

        private void Legend()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var r = GUILayoutUtility.GetRect(12f, 12f, GUILayout.Width(12f));
                EditorGUI.DrawRect(r, BuffColor);
                GUILayout.Label("buff", GUILayout.Width(40f));
                r = GUILayoutUtility.GetRect(12f, 12f, GUILayout.Width(12f));
                EditorGUI.DrawRect(r, DebuffColor);
                GUILayout.Label("debuff", GUILayout.Width(50f));
                GUILayout.Label("· right-click a card for a menu", EditorStyles.miniLabel);
            }
        }

        private static readonly Color BuffColor = new Color(0.25f, 0.55f, 0.3f), DebuffColor = new Color(0.62f, 0.25f, 0.25f);

        private void DrawCard(Rect r, CardTuning c, float share, bool lifted = false)
        {
            bool buff = Kind(c.card) == CardKind.Buff;
            if (lifted) EditorGUI.DrawRect(new Rect(r.x + 3f, r.y + 3f, r.width, r.height), new Color(0f, 0f, 0f, 0.4f));
            EditorGUI.DrawRect(r, buff ? BuffColor : DebuffColor);
            var inner = new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f);
            EditorGUI.DrawRect(inner, new Color(0.13f, 0.13f, 0.14f, c.enabled ? 1f : 0.5f));
            var icon = CardIcons.Get(c.card);
            if (icon != null) GUI.DrawTexture(new Rect(r.center.x - 24f, r.y + 6f, 48f, 48f), icon, ScaleMode.ScaleToFit);
            GUI.Label(new Rect(r.x + 2f, r.y + 54f, r.width - 4f, 28f), Name(c.card), _name);
            string chance = c.enabled ? $"{share * 100f:0.#}% · ×{c.draftWeight:0.###}" : "disabled";
            GUI.Label(new Rect(r.x + 2f, r.y + 82f, r.width - 4f, 16f), chance, _small);
        }

        private void Menu(CardTuning c)
        {
            var m = new GenericMenu();
            foreach (var t in Tiers)
            {
                int rating = t.Rating;
                m.AddItem(new GUIContent($"Move to {t.Name} (rating {rating})"), TierOf(c.rating).Rating == rating, () => SetRating(c, rating));
            }

            m.ShowAsContext();
        }

        /// <summary>Each card's chance among the enabled cards of its own kind (buffs and debuffs are separate pools).</summary>
        private Dictionary<CardId, float> Shares()
        {
            var result = new Dictionary<CardId, float>();
            foreach (var group in _balance.cards.Where(c => c.enabled && c.draftWeight > 0f).GroupBy(c => Kind(c.card)))
            {
                float sum = group.Sum(c => c.draftWeight);
                foreach (var c in group) result[c.card] = sum > 0f ? c.draftWeight / sum : 0f;
            }

            return result;
        }

        private static Tier TierOf(int rating)
        {
            var best = Tiers[0];
            foreach (var t in Tiers)
                if (Mathf.Abs(t.Rating - rating) < Mathf.Abs(best.Rating - rating)) best = t;
            return best;
        }

        private void SetRating(CardTuning c, int rating)
        {
            if (c.rating == rating && Mathf.Approximately(c.draftWeight, CardCatalog.WeightForRating(rating))) return;
            Undo.RecordObject(_balance, $"Card tier: {Name(c.card)}");
            c.rating = rating;
            c.draftWeight = CardCatalog.WeightForRating(rating);
            Save();
        }

        private void ResetRatings()
        {
            Undo.RecordObject(_balance, "Card tiers: reset");
            foreach (var d in CardCatalog.Defaults)
            {
                var c = _balance.cards.FirstOrDefault(x => x.card == d.card);
                if (c == null) continue;
                c.rating = d.rating;
                c.draftWeight = d.draftWeight;
            }

            Save();
        }

        private void Save()
        {
            EditorUtility.SetDirty(_balance);
            AssetDatabase.SaveAssetIfDirty(_balance);
            if (Application.isPlaying) BalanceSettings.Reapply();
            Repaint();
        }

        private static string Name(CardId id) => CardCatalog.Get(id)?.Name ?? id.ToString();
        private static CardKind Kind(CardId id) => CardCatalog.Get(id)?.Kind ?? CardKind.Buff;
    }
}
