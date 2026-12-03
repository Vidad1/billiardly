using System;
using System.Collections.Generic;

namespace PocketHex.Core
{
    /// <summary>A state of the finite state machine.</summary>
    public interface IState
    {
        void Enter();
        void Tick(double deltaTime);
        void Exit();
    }

    /// <summary>Empty implementation, so only what is needed is overridden.</summary>
    public abstract class StateBase : IState
    {
        public virtual void Enter() { }
        public virtual void Tick(double deltaTime) { }
        public virtual void Exit() { }
    }

    /// <summary>
    /// A simple finite state machine. Used for match phases
    /// (card draft → card window → aiming → balls rolling → turn result) and app screens.
    /// </summary>
    public sealed class StateMachine<TId> where TId : struct, Enum
    {
        private readonly Dictionary<TId, IState> _states = new Dictionary<TId, IState>();
        private IState _current;

        public TId CurrentId { get; private set; }
        public bool HasState => _current != null;

        /// <summary>Time in the current state, seconds.</summary>
        public double TimeInState { get; private set; }

        /// <summary>(from, to)</summary>
        public event Action<TId, TId> Changed;

        public StateMachine<TId> Add(TId id, IState state)
        {
            _states[id] = state ?? throw new ArgumentNullException(nameof(state));
            return this;
        }

        public void Change(TId id)
        {
            if (!_states.TryGetValue(id, out var next))
                throw new InvalidOperationException($"Состояние {id} не зарегистрировано");

            var previousId = CurrentId;
            _current?.Exit();
            _current = next;
            CurrentId = id;
            TimeInState = 0;
            _current.Enter();
            Changed?.Invoke(previousId, id);
        }

        public void Tick(double deltaTime)
        {
            if (_current == null) return;
            TimeInState += deltaTime;
            _current.Tick(deltaTime);
        }
    }
}
