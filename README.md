# Billiardly

A cozy low-poly pool game with ability cards, for 2–4 players: against bots or online with friends.
You walk around a seaside club room in first person, dress up your character at the mirror, try your luck at the roulette,
drink a beer at the bar — and play pool at the table, where every turn starts with a short card battle:
buffs help you, debuffs get in your opponents' way.

University project · Unity 6 (6000.6.2f1) · Universal Render Pipeline · C#

## Playing the build

Download the build for your system (see the project's release page), unzip it and start **Billiardly**.

- **Windows:** run `Billiardly.exe`. If SmartScreen warns about an unknown app: *More info → Run anyway*.
- **macOS:** the app is not notarized. The first time, right-click `Billiardly.app` → *Open* → *Open*
  (or run `xattr -dr com.apple.quarantine Billiardly.app` in Terminal).

The quickest way in is **TUTORIAL** in the main menu: about five minutes, step by step.
**SINGLEPLAYER** plays against 1–3 bots (easy / medium / hard). **MULTIPLAYER** creates a room with a code
(up to 4 players over the internet, Unity Relay) — the others join with that code.

## Opening the project

1. Install **Unity 6000.6.2f1** with Unity Hub (the Windows / Mac build support modules are needed only for builds).
2. *Unity Hub → Add → Add project from disk* → this folder. The first import takes a few minutes.
3. Open `Assets/Scenes/MainMenu.unity` and press **Play**.

Everything the game needs is in the repository (models, textures, sounds, music, fonts). Packages are restored by Unity
from `Packages/manifest.json`. Online play uses Unity Gaming Services (Authentication, Relay, Multiplayer Services);
the project is linked to a Unity Cloud project, so the builds work for everyone without any setup.

Tests: *Window → General → Test Runner → EditMode → Run All* (149 tests: rules, cards, physics, economy, network guards).

## Rules in short

- Pot a ball — **+1 point** and shoot again. The cue ball in a pocket is a **foul: −1** (never below 0).
- The game goes to **10 points** (or until the table is empty). A *turn* is all your shots until you miss;
  a *round* is one turn of every player.
- **Cards:** three slots in your hand. Before the first round and then every **2 rounds** you pick 1 of 2 cards per empty slot.
  At the start of each turn there is a card window — first the opponents play **debuffs** on the shooter,
  then the shooter (and the teammate in team mode) answers with a **buff**. One card per player per turn —
  except buffs: after every pot the shooter (and the teammate) may play one more buff before the next shot.
  One-shot buffs end with their shot, so they never stack.
- 20 cards: Long Sight, Extra Time, Magnet Pockets, Safety Net, Double Points, Trajectory, Big Pockets, Steady Hands,
  Ball in Hand, Steal (buffs); Blind Aim, Weak Arm, Shaky Hands, Hurry Up, Skip Turn, Brick Wall, Fog, Mouse Inverse,
  Tiny Pockets, Bad Angle (debuffs). The full list with durations is in the game: *Game Rules* in the menu or the pause.
- **Game mode** (*Settings → Game*, from the main menu): the pocket size — Normal, Easy (20 % wider) or Hard (20 % narrower).
  Online the host's mode is used for everyone.
- **Team mode** (4 players, 2 vs 2): the host presses Z at the table; you join a team by standing at a short end of the table.
- Money: a win pays $100 / $300 / $1000 against an easy / medium / hard bot and $1000 online. Spend it on looks
  at the mirror or at the roulette.

## Controls (default — every key can be rebound in *Settings → Controls*)

| In the room | | At the table | | Cards | |
|---|---|---|---|---|---|
| W A S D | walk | A / D | walk around the table | A / D or ← → | choose |
| Shift | run | mouse | aim | Space | take / play |
| E | use (table, mirror, roulette, chair, bottle) | hold LMB | charge, release to shoot | Enter | done for this turn |
| Space | stand up | ↑ / ↓ | camera height | Backspace | back (Brick Wall pocket) |
| Q | throw an empty bottle | Ctrl | top view | | |
| T / C | chat / copy the room code (online) | Tab | cards in play on everyone (open / close) | | |
| Esc | pause | Shift (hold) | precise aim · speed up rolling balls | | |

## Project structure

```
Assets/
  Scenes/              MainMenu, Game (the room and the table are in one scene)
  Scripts/             all game code — assemblies PocketHex.Core and PocketHex (namespace PocketHex.*)
    Core/              plain C# game logic in its own assembly (PocketHex.Core): rules, match state, cards,
                       commands, roster, economy, roulette, cosmetics catalog. It references nothing of the game
                       (the compiler enforces it); from Unity it uses only Inspector attributes
    Table/             table geometry: TableSettings, seat layout around the table, cushion and pocket shapes
    Physics/           Ball (cloth friction on top of PhysX), TablePhysics (stepping, exact ball-to-ball collisions, pockets, shot events),
                       ShotSimulator (a sandbox copy of the table for the hard bot)
    Gameplay/          GameManager (the match), ShotInput (aiming), CardController, BotBrain, PocketFx (card effects),
                       PocketTrim (the wood, brass irons, leather and the open holes of the pockets, rebuilt for every pocket size),
                       TableCamera, NetMatch (online match sync), Tutorial
      Hub/             the room: first-person controller, characters, customization, mirror, roulette, dining table,
                       bar bottles, lighting, bots walking around
    Net/               NetSession (Unity Relay room, lobby, messages), NetGuard (checks on everything clients send)
    App/               menu, settings, graphics quality, controls, profile storage, game rules screen, chat
    Balance/           tuning assets (cards, bots, economy) and the developer-mode lock
    Audio/             sound and music libraries
    UI/                UI kit (uGUI) and the immediate-mode HUD helpers, card visuals and icons
    Editor/            editor-only tools: scene/prefab builder, build menu, style kit, DevBridge (terminal control)
  Tests/EditMode/      unit tests
  Models/ Materials/ Textures/ Audio/ Fonts/ Prefabs/ Resources/ Settings/
Art/
  Blender/             model sources: Room.blend (+ scripts/build_room.py that builds and exports it),
                       PocketHex.blend (table, cue, balls, character), build_character.py, build_painting.py
  Audio/               raw sound sources
Tools/                 development scripts (editor bridge, audio levelling, compile check, texture generator)
```

## Architecture notes

- **Commands.** Every player action (shot, card, pick, seat, cue-ball placement) is a command on a `CommandBus`.
  Offline it runs at once; online a client sends it to the host, the host validates and runs it and broadcasts the result —
  so all copies of the game stay in step, and the host is the only authority.
- **Determinism where it matters.** Card drafts, Steal and the turn order use a seed shared by the host, so every client
  computes the same result.
- **Security.** The host never trusts a client: `NetGuard` rate-limits messages, rejects oversized or malformed packets
  and non-finite numbers (NaN shots), clamps positions; chat strips rich-text tags; money and cosmetics in the lobby are
  display-only; the developer mode is protected by a hashed code with a lockout. The player profile is saved atomically.
- **Balance without code.** Card ratings, durations and values, bot accuracy and the economy live in
  `Assets/Resources/Balance/*.asset` and can be tuned in the Inspector, also during Play. *Billiardly → Card Tier List*
  ranks the cards by dragging them into tiers: the tier sets a card's rating and how often it is drafted.
- **Graphics presets** (Low / Medium / High + custom) change render scale, MSAA, shadows, SSAO and the mirror on runtime
  copies of the URP assets — the project's own assets are never modified.

## Credits

- Music: Kevin MacLeod (incompetech.com), licensed under Creative Commons: By Attribution 4.0.
- Sound effects: generated with ElevenLabs (non-commercial use with attribution), the glass break is procedural.
- Font: ZeroCool; Liberation Sans (TextMesh Pro).
- Models, textures, card icons and the painting: made for this project (Blender scripts and procedural generation).

## Development history

Work was done in blocks, one git branch each (`block-NN-*`), merged into `main` with a tag (`vX.Y-*`):
`git log --graph --oneline --decorate`. Early commit messages are in Russian; the code, comments and the game are in English.
