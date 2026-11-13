# Pocket Hex

Многопользовательский бильярд с картами-способностями. До 4 игроков, каждый сам за себя,
камера над столом, вместо персонажей — кии. Визуальный стиль вдохновлён How to Fish:
low-poly, мягкая палитра, тёплый свет. Университетский проект.

- Движок: Unity 6000.6.2f1, URP
- Платформы: Windows, macOS, Linux
- Физика: PhysX (столкновения) + свои поправки для сукна (скольжение → качение, торможение)
- Сеть (план): Netcode for GameObjects + Unity Relay/Lobby, вход по коду комнаты

## Как запустить

1. Открыть проект в Unity Hub (версия 6000.6.2f1).
2. Меню **Pocket Hex → Открыть сцену MainMenu** (или сцену Game для быстрой проверки) и нажать Play.
3. Отладочное управление в сцене Game: мышь — направление, зажать ЛКМ — сила, отпустить — удар,
   R — расставить шары, пробел — ускорить, Esc — итоги.

## Структура

```
Assets/
  Scenes/            MainMenu, Game
  Scripts/           PocketHex.asmdef — весь код игры
    Core/            правила, игроки, команды, автомат состояний (обычный C#)
    Table/           TableSettings, расстановка, точки у стола, коллайдеры бортов
    Physics/         Ball (поправки сукна), TablePhysics (шаг физики, лузы, события удара)
    Gameplay/        GameManager, PlayerCue, TableCamera, отладочный удар
    App/             GameConfig, GameSession, MainMenu
    Editor/          SceneBuilder (первичная сборка префабов и сцен), стиль, текстуры шаров, DevBridge
  Prefabs/           Table, Ball, Cue
  Models/            FBX из Blender (Table, Cue, Ball, Room)
  Materials/ Textures/ Audio/
  Settings/Game/     GameConfig, TableSettings, BallPhysicsSettings — правятся в инспекторе
  Tests/EditMode/    тесты правил и физики (Window → General → Test Runner)
Art/Blender/         исходник моделей (PocketHex.blend)
Tools/               скрипты разработки (управление редактором из терминала, проверка компиляции)
```

Меню **Pocket Hex → Собрать префабы и сцены** пересоздаёт префабы и сцены из настроек и моделей.
Это стартовый генератор: после сборки сцены — обычные ассеты; повторная сборка их перезапишет.

## Этапы (ветки `block-NN-*`, метки `vN.N-*`)

| Метка | Блок |
|---|---|
| v0.0-setup | Подготовка: git, инструменты |
| v0.1-core | Каркас (первая версия) |
| v0.2-physics | Своя физика (первая версия) |
| v0.3-classic | Классическая структура Unity, физика PhysX с поправками |
| v0.4-style | Модели из Blender, стиль How to Fish |
| v0.5 … | Удар и камера, правила и ходы, бот, карты, мультиплеер, интерфейс, звук, сборки |

История этапов: `git log --graph --oneline --decorate` и `git tag`.
