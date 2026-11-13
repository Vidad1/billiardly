using System;
using System.Collections.Generic;

namespace PocketHex.Core.Commands
{
    /// <summary>Куда отправляются команды игрока. Локально — сразу в CommandBus, в сети — на хост.</summary>
    public interface ICommandSink
    {
        /// <summary>Отправить команду. Возвращает false, если команда отклонена (не твой ход и т.п.).</summary>
        bool Submit(IGameCommand command);
    }

    /// <summary>
    /// Исполнитель команд на стороне, которая «владеет» матчем (локальная игра или хост).
    /// Для каждого типа команды регистрируется обработчик; обработчик может отклонить команду.
    /// </summary>
    public sealed class CommandBus : ICommandSink
    {
        private readonly Dictionary<Type, Func<IGameCommand, bool>> _handlers = new Dictionary<Type, Func<IGameCommand, bool>>();

        /// <summary>Вызывается после успешного исполнения любой команды (для логов, сети, повторов).</summary>
        public event Action<IGameCommand> Executed;

        /// <summary>Вызывается, если команда отклонена или для неё нет обработчика.</summary>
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
