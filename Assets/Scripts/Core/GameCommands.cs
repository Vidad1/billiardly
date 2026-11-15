using System;

namespace PocketHex.Core
{
    /// <summary>
    /// Любое действие игрока — это команда. Состояние матча меняется только через команды:
    /// локально они исполняются сразу, в сети клиент отправляет их хосту, а хост — исполняет и рассылает итог.
    /// </summary>
    public interface IGameCommand
    {
        PlayerId Issuer { get; }
    }

    /// <summary>Удар кием по битку.</summary>
    [Serializable]
    public sealed class ShotCommand : IGameCommand
    {
        public PlayerId Issuer { get; }

        /// <summary>Направление удара на плоскости стола, радианы.</summary>
        public double Angle { get; }

        /// <summary>Сила удара 0..1 (переводится в скорость по настройкам физики).</summary>
        public double Power { get; }

        /// <summary>Вращение по вертикали: +1 накат, −1 оттяжка, 0 — удар в центр. В версии 1 всегда 0.</summary>
        public double TopSpin { get; }

        public ShotCommand(PlayerId issuer, double angle, double power, double topSpin = 0)
        {
            Issuer = issuer;
            Angle = angle;
            Power = System.Math.Max(0, System.Math.Min(1, power));
            TopSpin = System.Math.Max(-1, System.Math.Min(1, topSpin));
        }

        public override string ToString() => $"Shot({Issuer}, angle={Angle:0.###}, power={Power:0.##})";
    }

    /// <summary>Перейти на другую точку вокруг стола.</summary>
    [Serializable]
    public sealed class ChangeSeatCommand : IGameCommand
    {
        public PlayerId Issuer { get; }
        public int SeatIndex { get; }

        public ChangeSeatCommand(PlayerId issuer, int seatIndex)
        {
            Issuer = issuer;
            SeatIndex = seatIndex;
        }

        public override string ToString() => $"ChangeSeat({Issuer}, seat={SeatIndex})";
    }

    /// <summary>Сыграть карту из руки на текущий удар.</summary>
    [Serializable]
    public sealed class PlayCardCommand : IGameCommand
    {
        public PlayerId Issuer { get; }
        public CardId Card { get; }

        public PlayCardCommand(PlayerId issuer, CardId card)
        {
            Issuer = issuer;
            Card = card;
        }

        public override string ToString() => $"PlayCard({Issuer}, {Card})";
    }

    /// <summary>Выбор карты перед кругом: OfferIndex −1 — пропустить; ReplaceIndex — какую карту отдать, если рука полна.</summary>
    [Serializable]
    public sealed class PickCardCommand : IGameCommand
    {
        public PlayerId Issuer { get; }
        public int OfferIndex { get; }
        public int ReplaceIndex { get; }

        public PickCardCommand(PlayerId issuer, int offerIndex, int replaceIndex = -1)
        {
            Issuer = issuer;
            OfferIndex = offerIndex;
            ReplaceIndex = replaceIndex;
        }

        public override string ToString() => $"PickCard({Issuer}, offer={OfferIndex}, replace={ReplaceIndex})";
    }
}
