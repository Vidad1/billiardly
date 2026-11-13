# Pocket Hex

Многопользовательский бильярд с картами-способностями. До 4 игроков, каждый сам за себя,
вид сверху, вместо персонажей — только кии. Университетский проект.

- Движок: Unity 6000.6.2f1, URP
- Платформы: Windows, macOS, Linux
- Сеть (план): Netcode for GameObjects + Unity Relay/Lobby, вход по коду комнаты

## Структура

```
Assets/_Project/
  Scripts/Core/    чистый C# без Unity: физика шаров, правила, команды (PocketHex.Core)
  Scripts/Game/    MonoBehaviour-слой: сцены, отображение, ввод (PocketHex.Game)
  Scripts/Editor/  инструменты редактора (PocketHex.Editor)
  Tests/EditMode/  NUnit-тесты ядра (Test Runner → EditMode)
  Resources/Configs/  настройки игры (GameConfig, TableConfig)
  Scenes/          Boot → Menu → Game
Tools/CoreTests/   офлайн-прогон тестов ядра через dotnet (без открытия Unity)
```

## Этапы (ветки `block-NN-*`, метки `vN.N-*`)

| Метка | Блок |
|---|---|
| v0.0-setup | Подготовка: git, структура |
| v0.1-core | Каркас: сцены, состояния, игрок/аватар, команды, конфиги |
| v0.2-physics | Своя физика шаров + тесты + отладочный удар |
| v0.3-shot | Удар и камера |
| v0.4-rules | Правила и ходы |
| v0.5-bot | Бот |
| v0.6-cards | Карты |
| v0.7-network | Мультиплеер |
| v0.8-models | 3D-модели |
| v0.9-ui | Интерфейс и косметика |
| v0.10-polish | Звук и эффекты |
| v1.0 | Сборки под 3 ОС |

История этапов: `git log --graph --oneline --decorate` и `git tag`.

## Офлайн-тесты ядра

```bash
./Tools/run-core-tests.sh
```
