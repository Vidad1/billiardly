using PocketHex.Core.Players;
using UnityEngine;

namespace PocketHex.Game.Avatars
{
    /// <summary>
    /// Как игрок представлен в мире. Сейчас это только кий (CueAvatar).
    /// Позже можно добавить персонажа, который ходит по комнате и «превращается» в кий у стола —
    /// логика матча работает с этим интерфейсом и не узнает о замене.
    /// </summary>
    public interface IPlayerAvatar
    {
        PlayerId Owner { get; }
        Transform Root { get; }

        /// <summary>Поставить аватар на точку у стола, лицом к цели.</summary>
        void PlaceAt(Vector3 position, Quaternion rotation);

        /// <summary>Подсветить аватар, когда ход этого игрока.</summary>
        void SetActiveTurn(bool active);

        void SetVisible(bool visible);
    }
}
