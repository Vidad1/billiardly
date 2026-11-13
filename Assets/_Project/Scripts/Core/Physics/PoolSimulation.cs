using System;
using System.Collections.Generic;
using PocketHex.Core.Geometry;
using PocketHex.Core.Table;

namespace PocketHex.Core.Physics
{
    /// <summary>
    /// Своя физика бильярда (без PhysX).
    ///
    /// Каждый шаг (TimeStep) обрабатывается «по событиям»: находим ближайшее по времени столкновение
    /// (шар–шар, шар–борт, шар–угол губки), двигаем все шары точно до него, разрешаем удар и повторяем
    /// до конца шага. Поэтому быстрый шар не может «проскочить» сквозь шар или борт.
    /// После шага применяется трение: скольжение (быстро гасит проскальзывание и раскручивает шар)
    /// и качение (медленно тормозит катящийся шар).
    ///
    /// Класс не зависит от Unity: тот же код будет считать удары на хосте в сетевой игре и для бота.
    /// </summary>
    public sealed class PoolSimulation
    {
        private const double Never = double.PositiveInfinity;

        public readonly TableSpec Spec;
        public readonly TableGeometry Geometry;
        public PhysicsSettings Settings;

        private readonly List<BallState> _balls = new List<BallState>();
        private readonly List<SimEvent> _events = new List<SimEvent>();
        private readonly List<SimEvent> _shotEvents = new List<SimEvent>();
        private double _shotStartTime;
        private bool _shotInProgress;

        public IReadOnlyList<BallState> Balls => _balls;

        /// <summary>События последнего вызова Step (для звуков и эффектов).</summary>
        public IReadOnlyList<SimEvent> StepEvents => _events;

        /// <summary>Все события текущего удара.</summary>
        public IReadOnlyList<SimEvent> ShotEvents => _shotEvents;

        public double Time { get; private set; }
        public bool ShotInProgress => _shotInProgress;

        /// <summary>Вызывается, когда после удара все шары остановились.</summary>
        public event Action<ShotOutcome> ShotFinished;

        public PoolSimulation(TableSpec spec, PhysicsSettings settings = null)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            Settings = settings ?? new PhysicsSettings();
            Geometry = new TableGeometry(spec);
        }

        /// <summary>Новая игра: биток и пирамида.</summary>
        public static PoolSimulation CreateRacked(TableSpec spec, PhysicsSettings settings = null)
        {
            var sim = new PoolSimulation(spec, settings);
            sim.Rack();
            return sim;
        }

        public void Rack()
        {
            _balls.Clear();
            foreach (var p in RackLayout.Standard(Spec))
                _balls.Add(new BallState(p.Number, p.Position));
            _shotInProgress = false;
        }

        public BallState AddBall(int number, Vec2 position)
        {
            if (Find(number) != null) throw new InvalidOperationException($"Шар {number} уже есть");
            var ball = new BallState(number, position);
            _balls.Add(ball);
            return ball;
        }

        public void ClearBalls() => _balls.Clear();

        public BallState Find(int number)
        {
            foreach (var b in _balls)
                if (b.Number == number) return b;
            return null;
        }

        public BallState CueBall => Find(0);

        public bool IsMoving
        {
            get
            {
                foreach (var b in _balls)
                    if (b.IsMoving(Settings.StopSpeed)) return true;
                return false;
            }
        }

        /// <summary>
        /// Удар по битку: направление (радианы), сила 0..1, вертикальное вращение −1..1.
        /// Биток стартует скользя: накат/оттяжка задаются через Spin.
        /// </summary>
        public void Strike(double angle, double power, double topSpin = 0)
        {
            var cue = CueBall;
            if (cue == null || cue.Pocketed) throw new InvalidOperationException("Битка нет на столе");
            if (IsMoving) throw new InvalidOperationException("Шары ещё катятся");

            var dir = Vec2.FromAngle(angle);
            double speed = Settings.SpeedForPower(power);
            cue.Velocity = dir * speed;
            cue.Spin = dir * (speed * Settings.SpinPerTopSpin * System.Math.Max(-1, System.Math.Min(1, topSpin)));

            _shotEvents.Clear();
            _shotStartTime = Time;
            _shotInProgress = true;
        }

        /// <summary>Один шаг симуляции длиной Settings.TimeStep.</summary>
        public void Step()
        {
            _events.Clear();
            double dt = Settings.TimeStep;
            double remaining = dt;

            for (int i = 0; i < Settings.MaxEventsPerStep && remaining > 0; i++)
            {
                var hit = FindEarliestCollision(remaining);
                if (hit.Time >= remaining)
                {
                    Advance(remaining);
                    remaining = 0;
                    break;
                }

                Advance(hit.Time);
                remaining -= hit.Time;
                Resolve(hit);
            }

            if (remaining > 0) Advance(remaining); // предел событий — досчитать без столкновений

            ApplyFriction(dt);
            Time += dt;
            CheckPockets();

            if (_events.Count > 0) _shotEvents.AddRange(_events);

            if (_shotInProgress && (!IsMoving || Time - _shotStartTime >= Settings.MaxShotSeconds))
            {
                bool timedOut = IsMoving;
                foreach (var b in _balls) b.Stop();
                _shotInProgress = false;
                ShotFinished?.Invoke(ShotOutcome.FromEvents(_shotEvents, Time - _shotStartTime, timedOut));
            }
        }

        /// <summary>Досчитать удар до остановки всех шаров (для бота, сервера и тестов).</summary>
        public ShotOutcome RunToRest()
        {
            ShotOutcome result = null;
            void Capture(ShotOutcome o) => result = o;
            ShotFinished += Capture;
            try
            {
                if (!_shotInProgress && !IsMoving) return ShotOutcome.FromEvents(Array.Empty<SimEvent>(), 0, false);
                if (!_shotInProgress)
                {
                    _shotEvents.Clear();
                    _shotStartTime = Time;
                    _shotInProgress = true;
                }

                int maxSteps = (int)(Settings.MaxShotSeconds / Settings.TimeStep) + 2;
                for (int i = 0; i < maxSteps && result == null; i++) Step();
                return result;
            }
            finally
            {
                ShotFinished -= Capture;
            }
        }

        /// <summary>Глубокая копия (бот «примеряет» удары, не трогая настоящий стол).</summary>
        public PoolSimulation Clone()
        {
            var copy = new PoolSimulation(Spec, Settings.Clone()) { Time = Time };
            foreach (var b in _balls) copy._balls.Add(b.Clone());
            return copy;
        }

        // ------------------------------------------------------------------ столкновения

        private enum HitKind { None, BallBall, BallCushion, BallCorner }

        private struct Hit
        {
            public double Time;
            public HitKind Kind;
            public BallState A, B;
            public Vec2 Normal; // для борта: нормаль от борта к центру шара
            public Vec2 Point;  // для угла губки
        }

        private Hit FindEarliestCollision(double maxTime)
        {
            var best = new Hit { Time = Never, Kind = HitKind.None };
            double r = Spec.BallRadius;
            double eps = Settings.StopSpeed * 0.1;
            int n = _balls.Count;

            for (int i = 0; i < n; i++)
            {
                var a = _balls[i];
                if (a.Pocketed) continue;
                bool aMoving = a.Velocity.LengthSquared > eps * eps;

                for (int j = i + 1; j < n; j++)
                {
                    var b = _balls[j];
                    if (b.Pocketed) continue;
                    if (!aMoving && b.Velocity.LengthSquared <= eps * eps) continue;
                    double t = TimeToCircle(b.Position - a.Position, b.Velocity - a.Velocity, 2 * r);
                    if (t < best.Time && t <= maxTime) best = new Hit { Time = t, Kind = HitKind.BallBall, A = a, B = b };
                }

                if (!aMoving) continue;

                foreach (var c in Geometry.Cushions)
                {
                    double t = TimeToSegment(a.Position, a.Velocity, c, r, out var normal);
                    if (t < best.Time && t <= maxTime) best = new Hit { Time = t, Kind = HitKind.BallCushion, A = a, Normal = normal };
                }

                foreach (var p in Geometry.CornerPoints)
                {
                    double t = TimeToCircle(a.Position - p, a.Velocity, r);
                    if (t < best.Time && t <= maxTime) best = new Hit { Time = t, Kind = HitKind.BallCorner, A = a, Point = p };
                }
            }

            return best;
        }

        /// <summary>
        /// Когда точка, движущаяся из d со скоростью u (относительно неподвижного центра), окажется на расстоянии dist.
        /// Учитываются только сближения. Уже перекрываясь и сближаясь — 0.
        /// </summary>
        private static double TimeToCircle(Vec2 d, Vec2 u, double dist)
        {
            double b = Vec2.Dot(d, u);
            if (b >= 0) return Never; // расходятся
            double a = u.LengthSquared;
            if (a < 1e-18) return Never;
            double c = d.LengthSquared - dist * dist;
            if (c <= 0) return 0;
            double disc = b * b - a * c;
            if (disc < 0) return Never;
            return (-b - System.Math.Sqrt(disc)) / a;
        }

        /// <summary>Время касания шаром внутренней части отрезка (концы — отдельно, как точки).</summary>
        private static double TimeToSegment(Vec2 p, Vec2 v, Cushion c, double r, out Vec2 normal)
        {
            var dir = c.Direction;
            normal = dir.Perp;
            double h = Vec2.Dot(p - c.A, normal);
            if (h < 0)
            {
                normal = -normal;
                h = -h;
            }

            double vn = Vec2.Dot(v, normal);
            if (vn >= 0) return Never; // удаляется от линии борта

            double t = h <= r ? 0 : (h - r) / -vn;
            var contact = p + v * t;
            double s = Vec2.Dot(contact - c.A, dir);
            if (s < 0 || s > c.Length) return Never;
            return t;
        }

        private void Resolve(Hit hit)
        {
            switch (hit.Kind)
            {
                case HitKind.BallBall:
                    ResolveBallBall(hit.A, hit.B);
                    break;
                case HitKind.BallCushion:
                    ResolveCushion(hit.A, hit.Normal);
                    break;
                case HitKind.BallCorner:
                    ResolveCushion(hit.A, (hit.A.Position - hit.Point).Normalized);
                    break;
            }
        }

        private void ResolveBallBall(BallState a, BallState b)
        {
            var n = (b.Position - a.Position).Normalized;
            double approach = Vec2.Dot(a.Velocity - b.Velocity, n);
            if (approach <= 0) return;

            // Равные массы, гладкие шары: обмен импульсом по линии центров, вращение не передаётся.
            double j = (1 + Settings.BallRestitution) / 2 * approach;
            a.Velocity -= n * j;
            b.Velocity += n * j;
            _events.Add(new SimEvent(SimEventType.BallBall, Time, a.Number, b.Number, impactSpeed: approach));
        }

        private void ResolveCushion(BallState ball, Vec2 n)
        {
            double vn = Vec2.Dot(ball.Velocity, n);
            if (vn >= 0) return;

            var vNormal = n * vn;
            var vTangent = ball.Velocity - vNormal;
            ball.Velocity = vTangent * (1 - Settings.CushionTangentLoss) - vNormal * Settings.CushionRestitution;

            // Вращение «в борт» частично разворачивается — иначе катящийся шар после отскока
            // слишком сильно тормозил бы (вращение тянуло бы его обратно в борт).
            double sn = Vec2.Dot(ball.Spin, n);
            var sNormal = n * sn;
            var sTangent = ball.Spin - sNormal;
            ball.Spin = sTangent * (1 - Settings.CushionTangentLoss) + (sn < 0 ? -sNormal * Settings.CushionSpinRestitution : sNormal);

            _events.Add(new SimEvent(SimEventType.BallCushion, Time, ball.Number, impactSpeed: -vn));
        }

        // ------------------------------------------------------------------ движение и трение

        private void Advance(double t)
        {
            if (t <= 0) return;
            foreach (var b in _balls)
                if (!b.Pocketed) b.Position += b.Velocity * t;
        }

        private void ApplyFriction(double dt)
        {
            double g = Settings.Gravity;
            double slideDecel = Settings.SlidingFriction * g;
            double rollDecel = Settings.RollingFriction * g;
            double stop = Settings.StopSpeed;

            foreach (var b in _balls)
            {
                if (b.Pocketed) continue;
                double left = dt;

                var slip = b.Velocity - b.Spin;
                double slipLen = slip.Length;
                if (slipLen > 1e-9)
                {
                    // Скольжение: скорость тормозится, вращение разгоняется, пока проскальзывание не исчезнет.
                    // Проскальзывание убывает со скоростью 3.5·μs·g (1 + 5/2 для сплошного шара).
                    var dir = slip / slipLen;
                    double tSlip = slipLen / (3.5 * slideDecel);
                    double t = System.Math.Min(left, tSlip);
                    b.Velocity -= dir * (slideDecel * t);
                    b.Spin += dir * (2.5 * slideDecel * t);
                    left -= t;
                    if (left > 0) b.Spin = b.Velocity; // перешёл в чистое качение
                }

                if (left > 0)
                {
                    double speed = b.Velocity.Length;
                    double dec = rollDecel * left;
                    if (speed <= dec)
                    {
                        b.Stop();
                    }
                    else
                    {
                        b.Velocity *= (speed - dec) / speed;
                        b.Spin = b.Velocity;
                    }
                }

                if (b.Velocity.Length < stop && (b.Velocity - b.Spin).Length < stop) b.Stop();
            }
        }

        private void CheckPockets()
        {
            double depth = Spec.BallRadius * Settings.PocketCaptureDepth;
            foreach (var b in _balls)
            {
                if (b.Pocketed || !Geometry.IsBeyondRails(b.Position, depth)) continue;
                b.Pocketed = true;
                b.PocketIndex = Geometry.NearestPocket(b.Position);
                b.Position = Geometry.Pockets[b.PocketIndex].Center;
                b.Stop();
                _events.Add(new SimEvent(SimEventType.Pocketed, Time, b.Number, pocket: b.PocketIndex));
            }
        }

        /// <summary>Вернуть шар на стол (например, биток после фола) в свободную точку рядом с желаемой.</summary>
        public void Respot(int number, Vec2 preferred)
        {
            var ball = Find(number) ?? AddBall(number, preferred);
            ball.Pocketed = false;
            ball.PocketIndex = -1;
            ball.Stop();
            ball.Position = FindFreeSpot(preferred, ball);
        }

        private Vec2 FindFreeSpot(Vec2 preferred, BallState self)
        {
            double r = Spec.BallRadius;
            double step = r * 2.05;
            for (int ring = 0; ring < 40; ring++)
            {
                // Сдвигаемся назад вдоль оси X (к своему борту), потом в стороны.
                for (int side = 0; side <= ring; side++)
                foreach (int sign in new[] { 1, -1 })
                {
                    var p = preferred + new Vec2(-ring * step, sign * side * step);
                    if (IsFree(p, self)) return p;
                }
            }

            return preferred;
        }

        private bool IsFree(Vec2 p, BallState self)
        {
            double r = Spec.BallRadius;
            if (System.Math.Abs(p.X) > Spec.HalfLength - r || System.Math.Abs(p.Y) > Spec.HalfWidth - r) return false;
            foreach (var b in _balls)
                if (b != self && !b.Pocketed && Vec2.Distance(b.Position, p) < 2 * r + 1e-4) return false;
            return true;
        }
    }
}
