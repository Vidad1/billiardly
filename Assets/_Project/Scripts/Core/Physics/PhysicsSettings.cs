using System;

namespace PocketHex.Core.Physics
{
    /// <summary>
    /// Параметры физики шаров. Значения подобраны близко к реальному бильярду;
    /// карты-способности будут временно менять их (например, «лёд» уменьшает трение).
    /// </summary>
    [Serializable]
    public sealed class PhysicsSettings
    {
        public double Gravity = 9.81;

        /// <summary>Трение скольжения шара по сукну (шар проскальзывает сразу после удара и столкновений).</summary>
        public double SlidingFriction = 0.2;

        /// <summary>Сопротивление качению (определяет, как далеко катится шар).</summary>
        public double RollingFriction = 0.012;

        /// <summary>Упругость столкновения шар–шар (1 — идеально упругое).</summary>
        public double BallRestitution = 0.95;

        /// <summary>Упругость отскока от борта по нормали.</summary>
        public double CushionRestitution = 0.78;

        /// <summary>Какая доля вращения «в борт» превращается во вращение «от борта» при отскоке.</summary>
        public double CushionSpinRestitution = 0.5;

        /// <summary>Потеря скорости вдоль борта при касании (0 — без потерь).</summary>
        public double CushionTangentLoss = 0.08;

        /// <summary>Скорость битка при силе удара 1 (м/с). Сильный разбой ≈ 8–9 м/с.</summary>
        public double MaxShotSpeed = 8.0;

        /// <summary>Скорость битка при минимальной силе удара.</summary>
        public double MinShotSpeed = 0.12;

        /// <summary>Сколько «вращения» даёт удар выше/ниже центра при TopSpin = ±1 (доля от скорости).</summary>
        public double SpinPerTopSpin = 1.25;

        /// <summary>Шаг симуляции, секунды. Столкновения внутри шага считаются точно, без «пролётов».</summary>
        public double TimeStep = 1.0 / 240.0;

        /// <summary>Ниже этой скорости шар останавливается.</summary>
        public double StopSpeed = 0.005;

        /// <summary>На сколько радиусов шар должен уйти за линию борта в «рту» лузы, чтобы считаться забитым.</summary>
        public double PocketCaptureDepth = 0.5;

        /// <summary>Предел времени одного удара — защита от бесконечной симуляции.</summary>
        public double MaxShotSeconds = 60;

        /// <summary>Предел обработанных столкновений за один шаг.</summary>
        public int MaxEventsPerStep = 64;

        public PhysicsSettings Clone() => (PhysicsSettings)MemberwiseClone();

        public double SpeedForPower(double power)
        {
            power = System.Math.Max(0, System.Math.Min(1, power));
            return MinShotSpeed + (MaxShotSpeed - MinShotSpeed) * power;
        }
    }
}
