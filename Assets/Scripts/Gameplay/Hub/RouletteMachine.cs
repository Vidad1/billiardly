using PocketHex.Audio;
using System;
using System.Collections;
using PocketHex.App;
using PocketHex.Core;
using UnityEngine;

namespace PocketHex.Gameplay
{
    /// <summary>
    /// Рулетка в комнате. На ближнем крае стола — пульт: экран со ставкой, слева «−», справа «+» (шаг $10).
    /// На полях ставок — кнопки красного, чёрного и зелёного: нажал — ставка списана, колесо крутится,
    /// шарик бежит по кругу и падает в сектор. Выплата: красное/чёрное ×2, зелёное ×36.
    /// Колесо и шарик — объекты RouletteWheel / RouletteBall из модели комнаты.
    /// </summary>
    public sealed class RouletteMachine : MonoBehaviour
    {
        // шарик всё время над цветными секторами (кольцо секторов — радиус 0.17…0.26 от оси колеса)
        private const float TrackRadius = 0.245f, PocketRadius = 0.215f;
        private const float TrackHeight = 0.042f, PocketHeight = 0.037f;

        private Transform _wheel, _ball;
        private TextMesh _screen;
        private int _bet = RouletteRules.MinBet;
        private bool _spinning;
        private float _messageUntil;
        private string _message;
        private readonly System.Random _rng = new System.Random();
        private int _forced = -1;

        /// <summary>Сообщение для игрока (результат вращения).</summary>
        public event Action<string, Color> Announce;

        /// <summary>Игрок за этим компьютером крутанул колесо: цвет, ставка, выпавший номер (в сети — разослать остальным).</summary>
        public event Action<RouletteColor, int, int> Spun;

        /// <summary>Колесо сейчас крутится (своё или чужое вращение).</summary>
        public bool Busy => _spinning;

        /// <summary>Упаковать вращение в одно число для сети: 2 бита цвета, 6 бит номера, ставка (до 16 777 215).</summary>
        public static int PackSpin(RouletteColor color, int number, int amount) =>
            ((int)color & 3) | ((number & 63) << 2) | (Mathf.Clamp(amount, 0, 0xFFFFFF) << 8);

        public static (RouletteColor color, int number, int amount) UnpackSpin(int packed) =>
            ((RouletteColor)(packed & 3), (packed >> 2) & 63, (packed >> 8) & 0xFFFFFF);

        /// <summary>
        /// Чужое вращение (сетевая комната): колесо и шарик крутятся так же и падают в тот же номер,
        /// деньги не меняются — только надпись «кто сколько выиграл». Колесо занято своим вращением — только надпись.
        /// </summary>
        public void PlayRemote(string who, RouletteColor color, int amount, int number)
        {
            int win = RouletteRules.Payout(color, amount, number);
            string text = win > 0 ? $"{who} won ${win:N0} on {color.ToString().ToUpperInvariant()}!" : $"{who} lost ${amount:N0} on {color.ToString().ToUpperInvariant()}";
            if (_spinning || _wheel == null)
            {
                Announce?.Invoke(text, Color.white);
                return;
            }
            StartCoroutine(SpinRoutine(color, amount, number, remoteText: text));
        }

        public bool Spinning => _spinning;
        public int Bet => _bet;

        public void Build(Transform wheel, Transform ball)
        {
            _wheel = wheel;
            _ball = ball;
            foreach (var c in new Component[] { wheel != null ? wheel.GetComponent<Collider>() : null, ball != null ? ball.GetComponent<Collider>() : null })
                if (c != null) Destroy(c);

            // пульт: корпус, сверху экран, «−», «+»; под экраном — быстрые +$100 / +$300 / +$500
            var baseConsole = HubLayout.RouletteConsole;
            // корпус чуть шире слева (для игрока — +X): там красная кнопка сброса ставки
            Box("RouletteConsole", baseConsole + new Vector3(0.045f, 0.045f, 0f), new Vector3(0.71f, 0.22f, 0.06f), new Color(0.23f, 0.15f, 0.11f), null);
            var console = baseConsole + new Vector3(0f, 0.09f, 0f); // верхний ряд
            var quickRow = baseConsole + new Vector3(0f, -0.015f, 0f);
            for (int i = 0; i < RouletteRules.QuickAdds.Count; i++)
            {
                int add = RouletteRules.QuickAdds[i];
                float x = 0.19f - i * 0.19f; // слева направо для игрока (он смотрит в −Z): +X — слева
                // те же светлые клавиши, что «−» и «+»
                var quick = Box($"RouletteAdd{add}", quickRow + new Vector3(x, 0f, 0.035f), new Vector3(0.15f, 0.07f, 0.03f), new Color(0.8f, 0.78f, 0.72f), $"Bet +${add}");
                Label(quickRow + new Vector3(x, 0.003f, 0.052f), add.ToString(), 0.0105f, new Color(0.15f, 0.12f, 0.12f));
                quick.OnUse = () => AddToBet(add);
            }
            Box("RouletteScreen", console + new Vector3(0f, 0.005f, 0.031f), new Vector3(0.26f, 0.085f, 0.004f), new Color(0.06f, 0.08f, 0.07f), null);
            _screen = Label(console + new Vector3(0f, 0.005f, 0.035f), "$10", 0.011f, new Color(0.45f, 1f, 0.55f));

            // игрок смотрит в −Z, поэтому «слева» для него — это +X
            var minus = Box("RouletteMinus", console + new Vector3(0.225f, 0.005f, 0.035f), new Vector3(0.09f, 0.08f, 0.03f), new Color(0.8f, 0.78f, 0.72f), "Bet −$10");
            Label(console + new Vector3(0.225f, 0.008f, 0.052f), "−", 0.016f, new Color(0.15f, 0.12f, 0.12f));
            minus.OnUse = () => ChangeBet(-1);
            // красная «C» левее «−»: сбросить ставку до минимальной ($10)
            var reset = Box("RouletteReset", console + new Vector3(0.335f, 0.005f, 0.035f), new Vector3(0.08f, 0.08f, 0.03f), new Color(0.85f, 0.2f, 0.18f), $"Reset bet to ${RouletteRules.MinBet}");
            Label(console + new Vector3(0.335f, 0.006f, 0.052f), "C", 0.0125f, Color.white);
            reset.OnUse = ResetBet;
            var plus = Box("RoulettePlus", console + new Vector3(-0.225f, 0.005f, 0.035f), new Vector3(0.09f, 0.08f, 0.03f), new Color(0.8f, 0.78f, 0.72f), "Bet +$10");
            Label(console + new Vector3(-0.225f, 0.008f, 0.052f), "+", 0.016f, new Color(0.15f, 0.12f, 0.12f));
            plus.OnUse = () => ChangeBet(+1);

            // кнопки цветов на полях ставок
            ColorButton(HubLayout.BetRed, new Color(0.85f, 0.2f, 0.18f), RouletteColor.Red);
            ColorButton(HubLayout.BetBlack, new Color(0.16f, 0.15f, 0.18f), RouletteColor.Black);
            ColorButton(HubLayout.BetGreen, new Color(0.2f, 0.62f, 0.36f), RouletteColor.Green);
            UpdateScreen();
        }

        private void ColorButton(Vector3 field, Color color, RouletteColor bet)
        {
            var b = Box($"RouletteBet{bet}", field + new Vector3(0f, 0.02f, 0f), new Vector3(0.13f, 0.035f, 0.13f), color, $"Bet on {bet.ToString().ToUpperInvariant()}");
            Box($"RouletteBet{bet}Rim", field + new Vector3(0f, 0.004f, 0f), new Vector3(0.16f, 0.008f, 0.16f), new Color(0.85f, 0.7f, 0.35f), null);
            b.OnUse = () => Spin(bet);
            b.Enabled = () => !_spinning;
        }

        private Interactable Box(string name, Vector3 center, Vector3 size, Color color, string prompt)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.position = center;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
            r.material.SetColor("_BaseColor", color);
            r.material.SetFloat("_Smoothness", 0.5f);
            if (prompt == null)
            {
                Destroy(go.GetComponent<Collider>());
                return null;
            }

            // кнопка: триггер чуть больше самой кнопки — легче навести прицел
            var col = go.GetComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = Vector3.one * 1.3f;
            var it = go.AddComponent<Interactable>();
            it.Prompt = prompt;
            it.MaxDistance = 2.2f;
            it.Highlight = new Renderer[] { r };
            return it;
        }

        /// <summary>Надпись на пульте (TextMesh), повёрнута к игроку (+Z).</summary>
        private TextMesh Label(Vector3 pos, string text, float size, Color color)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;
            go.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
            return tm;
        }

        private void ChangeBet(int dir)
        {
            Sfx.Play(SoundId.UiTick);
            if (_spinning) return;
            _bet = RouletteRules.StepBet(_bet, dir, ProfileStore.Current.money);
            UpdateScreen();
        }

        private void ResetBet()
        {
            Sfx.Play(SoundId.UiTick);
            if (_spinning) return;
            _bet = RouletteRules.MinBet;
            UpdateScreen();
        }

        private void AddToBet(int amount)
        {
            Sfx.Play(SoundId.UiTick);
            if (_spinning) return;
            _bet = RouletteRules.AddBet(_bet, amount, ProfileStore.Current.money);
            UpdateScreen();
        }

        private void UpdateScreen()
        {
            if (_screen == null) return;
            bool result = Time.time < _messageUntil;
            SetScreen(result ? _message : $"${_bet:N0}");
            _screen.color = result && _message.StartsWith("-") ? new Color(1f, 0.45f, 0.4f) : new Color(0.45f, 1f, 0.55f);
        }

        /// <summary>Текст на экране пульта: длинный — мельче, чтобы влез.</summary>
        private void SetScreen(string text)
        {
            if (_screen.text == text) return;
            _screen.text = text;
            _screen.characterSize = 0.011f * Mathf.Min(1f, 4.5f / Mathf.Max(1, text.Length));
        }

        private void Update()
        {
            if (!_spinning) UpdateScreen();
        }

        private void Spin(RouletteColor bet)
        {
            if (_spinning) return;
            var profile = ProfileStore.Current;
            if (!profile.TrySpend(_bet))
            {
                Announce?.Invoke("Not enough money", new Color(1f, 0.5f, 0.4f));
                Sfx.Play(SoundId.Denied);
                return;
            }

            ProfileStore.Save();
            int number = _forced >= 0 ? _forced : RouletteRules.Spin(_rng);
            _forced = -1;
            Spun?.Invoke(bet, _bet, number); // в сети — остальные увидят то же вращение
            StartCoroutine(SpinRoutine(bet, _bet, number));
        }

        /// <param name="remoteText">Чужое вращение: деньги не трогаем, в конце — эта надпись.</param>
        private IEnumerator SpinRoutine(RouletteColor bet, int amount, int number, string remoteText = null)
        {
            _spinning = true;
            SetScreen("...");
            int sector = RouletteRules.SectorOf(number);
            var center = _wheel.position;
            const float total = 6.5f, freeTime = 3.2f, dropTime = 1.8f;
            Sfx.Play(SoundId.RouletteRoll, _wheel != null ? _wheel.position : (Vector3?)null);
            bool settleSound = false;
            float wheelSpeed = 260f + (float)_rng.NextDouble() * 100f;  // град/с, колесо — по часовой (вид сверху)
            float ballSpeed = 520f + (float)_rng.NextDouble() * 100f;   // град/с, шарик — против
            float wheel = 0f;                                          // сколько колесо повернулось
            float ball = (float)_rng.NextDouble() * 360f;               // угол шарика (как у Quaternion.Euler(0, угол, 0))
            float rel0 = 0f, relTarget = 0f;
            bool dropping = false;

            // угол сектора в осях колеса (в Blender сектор i — угол 2π(i+½)/37 от оси X; при импорте x → −x, y → −z)
            float a = 2f * Mathf.PI * (sector + 0.5f) / RouletteRules.WheelOrder.Count;
            var sectorLocal = new Vector3(-Mathf.Cos(a), 0f, -Mathf.Sin(a));

            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                float k = 1f - t / total;
                float dw = wheelSpeed * k * k * Time.deltaTime;
                _wheel.Rotate(Vector3.up, dw, Space.World);
                wheel += dw;
                if (_ball == null) { yield return null; continue; }

                float radius, height;
                if (t < freeTime)
                {
                    // шарик бежит по кругу над секторами, постепенно замедляясь
                    ball -= ballSpeed * (1f - 0.55f * t / freeTime) * Time.deltaTime;
                    radius = TrackRadius;
                    height = TrackHeight;
                }
                else
                {
                    var targetWorld = _wheel.TransformDirection(sectorLocal);
                    float targetAngle = Mathf.Atan2(targetWorld.x, targetWorld.z) * Mathf.Rad2Deg; // где сейчас нужный сектор
                    if (!dropping)
                    {
                        // дальше считаем угол шарика относительно колеса: цель неподвижна, шарик догоняет её «назад»
                        dropping = true;
                        rel0 = ball - wheel;
                        float relSector = targetAngle - wheel;
                        relTarget = rel0 - Mathf.Repeat(rel0 - relSector, 360f);
                        if (rel0 - relTarget < 120f) relTarget -= 360f; // ещё круг, если сектор совсем рядом
                    }

                    if (!settleSound)
                    {
                        settleSound = true; // шарик сходит с дорожки и скачет по ячейкам
                        Sfx.Play(SoundId.RouletteSettle, _wheel != null ? _wheel.position : (Vector3?)null);
                    }

                    float s = Mathf.Clamp01((t - freeTime) / dropTime);
                    float ease = 1f - Mathf.Pow(1f - s, 3f);
                    ball = wheel + Mathf.Lerp(rel0, relTarget, ease);
                    float bounce = Mathf.Abs(Mathf.Sin(s * Mathf.PI * 3f)) * (1f - s) * 0.012f;
                    radius = Mathf.Lerp(TrackRadius, PocketRadius, ease);
                    height = Mathf.Lerp(TrackHeight, PocketHeight, ease) + bounce;
                }

                _ball.position = center + Quaternion.Euler(0f, ball, 0f) * Vector3.forward * radius + Vector3.up * height;
                yield return null;
            }

            int win = RouletteRules.Payout(bet, amount, number);
            // без номера ячейки: только сколько выиграл или проиграл (на экране пульта — «+$сумма»)
            string screen;
            if (remoteText != null)
            {
                Announce?.Invoke(remoteText, Color.white);
                Sfx.Play(win > 0 ? SoundId.Coins : SoundId.Lose, _wheel != null ? _wheel.position : (Vector3?)null);
                screen = win > 0 ? $"+${win:N0}" : $"-${amount:N0}";
            }
            else if (win > 0)
            {
                ProfileStore.Current.Add(win);
                ProfileStore.Save();
                Announce?.Invoke($"You won ${win:N0}!", PocketHex.UI.Gui.GoodText);
                Sfx.Play(SoundId.Coins);
                screen = $"+${win:N0}";
            }
            else
            {
                Announce?.Invoke($"You lost ${amount:N0}", PocketHex.UI.Gui.BadText);
                Sfx.Play(SoundId.Lose);
                screen = $"-${amount:N0}";
            }

            _message = screen;
            _messageUntil = Time.time + 3f;
            _bet = Mathf.Min(_bet, Mathf.Max(RouletteRules.MinBet, ProfileStore.Current.money - ProfileStore.Current.money % RouletteRules.BetStep));
            _spinning = false;
            UpdateScreen();
        }

        // ------------------------------------------------------------------ отладка

        public static string DebugSpin(string color)
        {
            var m = FindAnyObjectByType<RouletteMachine>();
            if (m == null) return "нет рулетки";
            if (!Enum.TryParse<RouletteColor>(color, true, out var c)) return "цвет: Red / Black / Green";
            int before = ProfileStore.Current.money;
            m.Spin(c);
            return $"ставка ${m._bet} на {c}, было ${before}, стало ${ProfileStore.Current.money}";
        }

        /// <summary>Отладка: следующий бросок выпадет на этот номер.</summary>
        public static string DebugForce(string number)
        {
            var m = FindAnyObjectByType<RouletteMachine>();
            if (m == null) return "нет рулетки";
            m._forced = int.Parse(number);
            return $"следующий номер {m._forced}";
        }

        public static string DebugBet(string dir)
        {
            var m = FindAnyObjectByType<RouletteMachine>();
            if (m == null) return "нет рулетки";
            if (dir == "c") m.ResetBet(); // красная кнопка «C»
            else m.ChangeBet(dir == "-" ? -1 : 1);
            return $"ставка ${m._bet}";
        }
    }
}
