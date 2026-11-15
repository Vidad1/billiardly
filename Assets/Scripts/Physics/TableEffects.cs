using System;

namespace PocketHex.Simulation
{
    /// <summary>
    /// Временные изменения физики стола на один удар (их включают карты).
    /// Значения по умолчанию — обычный стол.
    /// </summary>
    [Serializable]
    public struct TableEffects
    {
        /// <summary>Множитель сопротивления качению: меньше 1 — «лёд», больше 1 — «липкое сукно».</summary>
        public float RollingScale;

        /// <summary>Сила притяжения луз, м/с² (0 — выключено).</summary>
        public float PocketPull;

        /// <summary>Множитель скорости удара («Weak Arm»).</summary>
        public float PowerScale;

        /// <summary>Лузы, закрытые стенкой («Brick Wall»): биты 0..5 в порядке TableColliders.PocketCenters.</summary>
        public int WallMask;

        public static TableEffects None => new TableEffects { RollingScale = 1f, PocketPull = 0f, PowerScale = 1f, WallMask = 0 };

        public override string ToString() => $"rolling×{RollingScale:0.##}, pull {PocketPull:0.##}, power×{PowerScale:0.##}, walls {WallMask}";
    }
}
