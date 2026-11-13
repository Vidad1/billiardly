using PocketHex.Core.Geometry;

namespace PocketHex.Core.Physics
{
    /// <summary>
    /// Состояние одного шара.
    /// Spin — «скорость поверхности» от вращения: при чистом качении Spin == Velocity.
    /// Разница Velocity − Spin — это проскальзывание в точке касания с сукном; трение его гасит.
    /// Так моделируются накат, оттяжка и «остановка» битка после лобового удара.
    /// </summary>
    public sealed class BallState
    {
        public readonly int Number;
        public Vec2 Position;
        public Vec2 Velocity;
        public Vec2 Spin;

        public bool Pocketed;
        public int PocketIndex = -1;

        public BallState(int number, Vec2 position)
        {
            Number = number;
            Position = position;
        }

        public bool IsCueBall => Number == 0;
        public bool OnTable => !Pocketed;

        public bool IsMoving(double eps) =>
            !Pocketed && (Velocity.LengthSquared > eps * eps || Spin.LengthSquared > eps * eps);

        public void Stop()
        {
            Velocity = Vec2.Zero;
            Spin = Vec2.Zero;
        }

        public BallState Clone() => new BallState(Number, Position)
        {
            Velocity = Velocity,
            Spin = Spin,
            Pocketed = Pocketed,
            PocketIndex = PocketIndex,
        };

        public override string ToString() => $"#{Number} {Position}{(Pocketed ? " [в лузе]" : "")}";
    }
}
