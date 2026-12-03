using System;
using System.Collections.Generic;

namespace PocketHex.Core
{
    /// <summary>Where player commands go. Locally — straight to the CommandBus, online — to the host.</summary>
    public interface ICommandSink
    {
        /// <summary>Send a command. Returns false if the command was rejected (not your turn, etc.).</summary>
        bool Submit(IGameCommand command);
    }

    /// <summary>
    /// Command executor on the side that "owns" the match (local game or host).
    /// A handler is registered for each command type; the handler can reject the command.
    /// </summary>
    public sealed class CommandBus : ICommandSink
    {
        private readonly Dictionary<Type, Func<IGameCommand, bool>> _handlers = new Dictionary<Type, Func<IGameCommand, bool>>();

        /// <summary>Raised after any command is executed successfully (for logs, network, replays).</summary>
        public event Action<IGameCommand> Executed;

        /// <summary>Raised if a command was rejected or has no handler.</summary>
        public event Action<IGameCommand, string> Rejected;

        public void Register<T>(Func<T, bool> handler) where T : class, IGameCommand
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            _handlers[typeof(T)] = c => handler((T)c);
        }

        public void Unregister<T>() where T : class, IGameCommand => _handlers.Remove(typeof(T));

        public bool Submit(IGameCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!_handlers.TryGetValue(command.GetType(), out var handler))
            {
                Rejected?.Invoke(command, "нет обработчика");
                return false;
            }

            if (!handler(command))
            {
                Rejected?.Invoke(command, "отклонено правилами");
                return false;
            }

            Executed?.Invoke(command);
            return true;
        }
    }
}
