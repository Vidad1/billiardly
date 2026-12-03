using System;

namespace PocketHex.Core
{
    /// <summary>
    /// Every player action is a command. The match state changes only through commands:
    /// locally they run at once; online the client sends them to the host, and the host runs them and broadcasts the result.
    /// </summary>
    public interface IGameCommand
    {
        PlayerId Issuer { get; }
    }

    /// <summary>A cue strike on the cue ball.</summary>
    [Serializable]
    public sealed class ShotCommand : IGameCommand
    {
        public PlayerId Issuer { get; }

        /// <summary>Shot direction on the table plane, radians.</summary>
        public double Angle { get; }

        /// <summary>Shot power 0..1 (converted to speed by the physics settings).</summary>
        public double Power { get; }

        /// <summary>Vertical spin: +1 follow, −1 draw, 0 — center hit. Always 0 in version 1.</summary>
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

    /// <summary>Move to another spot around the table.</summary>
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

    /// <summary>Play a card from the hand at the start of a turn. Pocket — the pocket for Brick Wall.</summary>
    [Serializable]
    public sealed class PlayCardCommand : IGameCommand
    {
        public PlayerId Issuer { get; }
        public CardId Card { get; }
        public int Pocket { get; }

        public PlayCardCommand(PlayerId issuer, CardId card, int pocket = -1)
        {
            Issuer = issuer;
            Card = card;
            Pocket = pocket;
        }

        public override string ToString() => $"PlayCard({Issuer}, {Card}{(Pocket >= 0 ? $", pocket {Pocket}" : "")})";
    }

    /// <summary>The player is done with cards in this window (Enter) — the window waits only for the others.</summary>
    [Serializable]
    public sealed class EndCardsCommand : IGameCommand
    {
        public PlayerId Issuer { get; }

        public EndCardsCommand(PlayerId issuer) => Issuer = issuer;

        public override string ToString() => $"EndCards({Issuer})";
    }

    /// <summary>Picking a card in the draft (1 of those offered).</summary>
    [Serializable]
    public sealed class PickCardCommand : IGameCommand
    {
        public PlayerId Issuer { get; }
        public int OfferIndex { get; }

        public PickCardCommand(PlayerId issuer, int offerIndex)
        {
            Issuer = issuer;
            OfferIndex = offerIndex;
        }

        public override string ToString() => $"PickCard({Issuer}, offer={OfferIndex})";
    }

    /// <summary>Ball in Hand: put the cue ball at a table point (table coordinates, meters) before the shot.</summary>
    [Serializable]
    public sealed class PlaceCueBallCommand : IGameCommand
    {
        public PlayerId Issuer { get; }
        public float X { get; }
        public float Y { get; }

        public PlaceCueBallCommand(PlayerId issuer, float x, float y)
        {
            Issuer = issuer;
            X = x;
            Y = y;
        }

        public override string ToString() => $"PlaceCueBall({Issuer}, {X:0.###}, {Y:0.###})";
    }
}
