<div align="center">

# 🎱 Billiardly

**A chaotic multiplayer pool party game where cards bend the rules.**

Sports · Party · Arcade · Card game

![Unity](https://img.shields.io/badge/Unity-6000.6.2f1-black?logo=unity)
![Render pipeline](https://img.shields.io/badge/URP-Universal%20Render%20Pipeline-blue)
![Platforms](https://img.shields.io/badge/platforms-Windows%20%7C%20macOS%20%7C%20Linux-lightgrey)
![Players](https://img.shields.io/badge/players-1%E2%80%934-green)
![Languages](https://img.shields.io/badge/languages-14-orange)
![Tests](https://img.shields.io/badge/tests-161%20passing-brightgreen)

![Main menu](Docs/screenshots/menu.jpg)

*University project · Unity 6 · C#*

</div>

---

## Contents

- [About the game](#about-the-game)
- [Features](#features)
- [Screenshots](#screenshots)
- [Download and play](#download-and-play)
- [Playing online](#playing-online)
- [How to play](#how-to-play)
- [The 20 cards](#the-20-cards)
- [Controls](#controls)
- [For developers](#for-developers)
- [Credits](#credits)

---

## About the game

Billiardly is cozy low-poly pool for 2–4 players, against bots or online with friends.

You walk around a seaside club room in first person. You can dress up your character at the mirror, try your luck at the roulette and drink a beer at the bar. Then you play pool at the table, where every turn starts with a short **card battle**: buffs help you, and debuffs get in your opponents' way. A shot that would be easy becomes a challenge when the pockets shrink, the aim line disappears or the cue starts to shake.

| | |
|---|---|
| **Genre** | Sports / Party / Arcade, with cards |
| **Players** | 1–4: singleplayer with 1–3 bots, or online up to 4 players (also 2 vs 2) |
| **Platforms** | Windows, macOS, Linux |
| **Languages** | English, Русский, Español, Português (BR), Deutsch, Français, Polski, Türkçe, Italiano, Українська, 简体中文, 日本語, 한국어, Кыргызча |
| **Engine** | Unity 6 (6000.6.2f1), Universal Render Pipeline |

## Features

- 🎱 **Real pool physics.** Cloth friction, exact ball-to-ball collisions, cushions and pockets with lips. The table is modeled down to the brass irons.
- 🃏 **20 cards: 10 buffs and 10 debuffs.** You draft them during the match, and every turn opens with a card window.
- 🤖 **Bots on three levels.** The hard bot plans its shots on a sandbox copy of the table.
- 🌐 **Online play for up to 4 players.** You create a room with a code over Unity Relay, with no port forwarding. There is also a 2 vs 2 team mode.
- 🏠 **A room to hang out in.** First-person hub with a mirror for customization, a roulette with a shared online round, wall dice, bottles to drink and throw, chairs and a bar.
- 💰 **Economy.** You win money in matches and spend it on looks or bet it at the roulette.
- 🎓 **Tutorial.** About five minutes, step by step.
- ⚙️ **Settings.** Graphics presets (Low / Medium / High / Ultra plus custom), volume, sensitivity, and every key can be rebound.
- 🌍 **14 languages**, with fonts for Chinese, Japanese and Korean.

## Screenshots

| | |
|:---:|:---:|
| ![The room](Docs/screenshots/hub.jpg) | ![Roulette](Docs/screenshots/roulette.jpg) |
| *The club room in first person* | *Roulette: bet on red, black or green* |
| ![Card draft](Docs/screenshots/card-draft.jpg) | ![Card time](Docs/screenshots/card-time.jpg) |
| *Card draft: pick 1 of 2* | *Card time: opponents throw a debuff on the shooter* |
| ![Aiming](Docs/screenshots/aim.jpg) | ![All cards](Docs/screenshots/all-cards.jpg) |
| *Aiming: hold the mouse button to charge* | *All 20 cards* |

## Download and play

Download the archive for your system from the project's **Releases** page, unpack it and start **Billiardly**.

| System | How to start |
|---|---|
| **Windows** | Run `Billiardly.exe`. If SmartScreen warns about an unknown app, choose *More info → Run anyway*. |
| **macOS** | The app is not notarized. The first time, right-click `Billiardly.app` and choose *Open → Open*, or run `xattr -dr com.apple.quarantine Billiardly.app` in Terminal. |
| **Linux** (x86_64) | Unpack with `tar -xzf Billiardly-linux.tar.gz` and run `./Billiardly.x86_64`. If it does not start, run `chmod +x Billiardly.x86_64` first. |

The quickest way in is **TUTORIAL** in the main menu. **SINGLEPLAYER** plays against 1–3 bots (easy / medium / hard). **MULTIPLAYER** is described below.

## Playing online

1. One player opens **MULTIPLAYER → CREATE** and gets a room code, for example `K7QX2P`.
2. The others enter the code and press **JOIN**. Up to 4 players fit in a room.
3. Everyone walks to the table and presses **E** to get ready. The match starts when all players are ready.

Players can be on different systems: Windows, macOS and Linux play together as long as they run the same build. A player who comes in while a match is running watches as a spectator.

> [!NOTE]
> **Free server limit.** Online rooms run on Unity Relay's free tier, which has a limit on how many people can play at the same time. When the limit is reached, the game says **"Free server limit reached. Wait until other players finish their games and try again."** In that case, wait until other players finish their matches. If the servers are only briefly overloaded, the game says **"Online servers are busy"**, and a minute's wait is enough. Singleplayer always works, even without internet.

## How to play

- **Scoring.** Pot a ball for **+1 point**, and you shoot again. Potting the cue ball is a **foul: −1 point** (never below 0).
- **Winning.** The game goes to **10 points**, or until the table is empty. A *turn* is all your shots until you miss. A *round* is one turn of every player.
- **Cards.** You have three slots in your hand. Before the first round, and then every **2 rounds**, you pick 1 of 2 cards for each empty slot.
- **Card window.** At the start of each turn the opponents play **debuffs** on the shooter. Then the shooter (and the teammate in team mode) answers with a **buff**. Each player plays one card per turn. The exception is buffs: after every pot the shooter may play one more buff. One-shot buffs end with their shot, so they never stack.
- **Game mode** (*Settings → Game*). Sets the pocket size: Normal, Easy (20 % wider) or Hard (20 % narrower). Online, everyone uses the host's mode.
- **Team mode** (4 players, 2 vs 2). The host presses **Z** at the table. You join a team by standing at a short end of the table. Teammates share points.
- **Money.** A win pays $100 / $300 / $1000 against an easy / medium / hard bot, and $1000 online.

## The 20 cards

<table>
<tr><th>🟩 Buffs</th><th>Effect</th><th>Lasts</th></tr>
<tr><td>Long Sight</td><td>Your aim line is twice as long</td><td>whole game</td></tr>
<tr><td>Extra Time</td><td>+5 seconds for every shot</td><td>whole game</td></tr>
<tr><td>Magnet Pockets</td><td>Pockets pull in nearby balls (not on the break)</td><td>1 shot</td></tr>
<tr><td>Safety Net</td><td>No penalty when the cue ball drops</td><td>whole game</td></tr>
<tr><td>Double Points</td><td>Balls you pot are worth double</td><td>1 shot</td></tr>
<tr><td>Trajectory</td><td>The aim line also shows where the object ball goes</td><td>1 shot</td></tr>
<tr><td>Big Pockets</td><td>All pockets grow 30 % wider</td><td>1 shot</td></tr>
<tr><td>Steady Hands</td><td>Cancels Weak Arm, Blind Aim, Shaky Hands and Mouse Inverse</td><td>1 turn</td></tr>
<tr><td>Ball in Hand</td><td>Place the cue ball anywhere on the table</td><td>1 shot</td></tr>
<tr><td>Steal</td><td>Take a random card from an opponent; you may still play a card</td><td>instant</td></tr>
<tr><th>🟥 Debuffs</th><th>Effect</th><th>Lasts</th></tr>
<tr><td>Blind Aim</td><td>The shooter has no aim line</td><td>1 turn</td></tr>
<tr><td>Weak Arm</td><td>The shooter's shots are 50 % weaker</td><td>1 turn</td></tr>
<tr><td>Shaky Hands</td><td>The shooter's aim wobbles</td><td>1 turn</td></tr>
<tr><td>Hurry Up</td><td>The shooter gets 3 seconds less per shot</td><td>whole game</td></tr>
<tr><td>Skip Turn</td><td>The shooter skips this turn</td><td>instant</td></tr>
<tr><td>Brick Wall</td><td>Block one pocket with a wall</td><td>1 turn</td></tr>
<tr><td>Fog</td><td>Thick fog over the table, thicker from above</td><td>1 turn</td></tr>
<tr><td>Mouse Inverse</td><td>The mouse turns the cue the other way</td><td>1 turn</td></tr>
<tr><td>Tiny Pockets</td><td>All pockets get 20 % narrower</td><td>1 turn</td></tr>
<tr><td>Bad Angle</td><td>The shooter can't walk off their side of the table</td><td>1 turn</td></tr>
</table>

The full list with durations is also in the game, under *Game Rules* in the menu or the pause screen.

## Controls

These are the defaults. Every key can be rebound in *Settings → Controls*.

| In the room | | At the table | | Cards | |
|---|---|---|---|---|---|
| W A S D | walk | A / D | walk around the table | A / D or ← → | choose |
| Shift | run | mouse | aim | Space | take / play |
| E | use (table, mirror, roulette, chair, bottle, dice) | hold LMB | charge, release to shoot | Enter | done for this turn |
| Space | stand up | ↑ / ↓ | camera height | Backspace | back (Brick Wall pocket) |
| Q | throw an empty bottle | Ctrl | top view | | |
| T / C | chat / copy the room code (online) | Tab | cards in play on everyone | | |
| Esc | pause | Shift (hold) | precise aim · speed up rolling balls | | |

---

## For developers

### Opening the project

1. Install **Unity 6000.6.2f1** with Unity Hub. For builds, add the *Windows / Mac / Linux Build Support* modules.
2. In Unity Hub, choose *Add → Add project from disk* and select this folder. The first import takes a few minutes.
3. Open `Assets/Scenes/MainMenu.unity` and press **Play**.

Everything the game needs is in the repository: models, textures, sounds, music and fonts. Unity restores the packages from `Packages/manifest.json`. Online play uses Unity Gaming Services (Authentication, Relay, Multiplayer Services). The project is linked to a Unity Cloud project, so builds work for everyone without any setup.

### Building

Use the **Billiardly** menu in the editor:

| Menu item | Output |
|---|---|
| *Build for Windows* | `Builds/Windows/Billiardly.exe` |
| *Build for macOS* | `Builds/Mac/Billiardly.app` |
| *Build for Linux* | `Builds/Linux/Billiardly.x86_64` |

Pack each build into an archive and leave out the `*_DoNotShipItWithYourGame` / `*_ButDontShipItWithYourGame` folders:

```bash
# from the project folder
# Windows
(cd Builds/Windows && rm -f Billiardly-windows.zip && zip -r Billiardly-windows.zip . -x '*DontShip*' '*.DS_Store' '*.zip')
# macOS (ditto keeps the .app bundle intact)
(cd Builds/Mac && ditto -c -k --keepParent Billiardly.app Billiardly-macos.zip)
# Linux (.tar.gz keeps the executable flag)
(cd Builds/Linux && tar -czf Billiardly-linux.tar.gz Billiardly.x86_64 Billiardly_Data UnityPlayer.so libdecor-0.so.0 libdecor-cairo.so)
```

Upload the three archives to a GitHub release and to the itch.io page.

### Tests

The project has **161 EditMode tests**. They cover rules, cards, physics, bots, economy, the online lobby, network guards, error messages and translations. Run them in *Window → General → Test Runner → EditMode → Run All*.

### Project structure

```
Assets/
  Scenes/              MainMenu, Game (the room and the table are in one scene)
  Scripts/             all game code: assemblies PocketHex.Core and PocketHex (namespace PocketHex.*)
    Core/              plain C# game logic in its own assembly: rules, match state, cards, commands,
                       roster, economy, roulette, cosmetics, localization. It references nothing of the game
    Table/             table geometry: settings, seats around the table, cushion and pocket shapes
    Physics/           Ball (cloth friction on top of PhysX), TablePhysics (stepping, exact ball-to-ball
                       collisions, pockets, shot events), ShotSimulator (sandbox copy of the table for the hard bot)
    Gameplay/          GameManager (the match), ShotInput (aiming), CardController, BotBrain, PocketFx (card effects),
                       PocketTrim (pocket wood, brass and leather for every pocket size), TableCamera, NetMatch, Tutorial
      Hub/             the room: first-person controller, characters, mirror, roulette, dice, bottles, lighting, bots
    Net/               NetSession (Relay room, lobby, messages), NetGuard (checks on everything clients send),
                       NetErrors (service errors turned into messages a player can act on)
    App/               menu, settings, graphics quality, controls, profile storage, rules screen, chat
    Balance/           tuning assets (cards, bots, economy) and the developer-mode lock
    Audio/             sound and music libraries
    UI/                UI kit (uGUI), HUD helpers, card visuals and icons
    Editor/            editor-only tools: scene builder, build menu, Card Tier List, DevBridge (terminal control)
  Tests/EditMode/      unit tests
  Resources/           Localization/strings.txt (14 languages), Balance/*.asset
  Models/ Materials/ Textures/ Audio/ Fonts/ Prefabs/ Shaders/ Settings/
Art/
  Blender/             model sources: Room.blend, PocketHex.blend (table, cue, balls, character)
    scripts/           build_room.py, build_character.py, build_painting.py: build and export the models
  Audio/               raw sound sources
  Icon/                source frame of the game icon
Docs/screenshots/      images for this README
Tools/                 development scripts (editor bridge, audio levelling, compile check, texture generator)
```

### Code size

| Part | Files | Lines | Code lines* |
|---|---:|---:|---:|
| Game code (`Assets/Scripts`, without Editor) | 90 | 23,250 | 18,100 |
| Editor tools (`Assets/Scripts/Editor`) | 14 | 2,520 | 2,060 |
| Tests (`Assets/Tests`) | 18 | 2,670 | 2,350 |
| Blender scripts, shaders, tools | 9 | 2,260 | 1,860 |
| **Total** | **131** | **≈ 30,700** | **≈ 24,400** |

\* without blank lines and comments.

### Architecture notes

- **Commands.** Every player action (shot, card, pick, seat, cue-ball placement) is a command on a `CommandBus`. Offline it runs at once. Online, a client sends it to the host, the host validates it, runs it and broadcasts the result. All copies of the game stay in step, and the host is the only authority.
- **Determinism where it matters.** Card drafts, Steal and the turn order use a seed shared by the host, so every client computes the same result.
- **Security.** The host never trusts a client. `NetGuard` rate-limits messages, rejects oversized or malformed packets and non-finite numbers (NaN shots), and clamps positions. Chat strips rich-text tags. Money and cosmetics in the lobby are display-only. The developer mode is protected by a hashed code with a lockout. The player profile is saved atomically.
- **Clear online errors.** `NetErrors` reads Unity service error codes. The player sees a concrete message such as *room not found*, *room full*, *no internet*, *servers busy* or *free server limit reached*, not a generic failure.
- **Balance without code.** Card ratings, durations and values, bot accuracy and the economy live in `Assets/Resources/Balance/*.asset` and can be tuned in the Inspector, also during Play. *Billiardly → Card Tier List* ranks the cards by dragging them into tiers.
- **Localization.** English text is the key. `Assets/Resources/Localization/strings.txt` holds one column per language, and an empty cell falls back to English.
- **Graphics presets** (Low / Medium / High / Ultra plus custom) change render scale, MSAA, shadows, SSAO and the mirror on runtime copies of the URP assets. The project's own assets are never modified.

### Development history

Work was done in blocks, with one git branch each (`block-NN`), merged into `main` with a tag (`vX.Y-*`). Run `git log --graph --oneline --decorate` to see it. Commit messages, code, comments and the game are in English.

---

## Credits

- **Music:** Kevin MacLeod ([incompetech.com](https://incompetech.com)), licensed under Creative Commons: By Attribution 4.0.
- **Sound effects:** generated with ElevenLabs (non-commercial use with attribution). The glass break is procedural.
- **Fonts:** ZeroCool (dafont.com, Public domain / GPL / OFL); ZCOOL KuaiLe, Mochiy Pop One and Jua (SIL Open Font License) for Chinese, Japanese and Korean; Liberation Sans (TextMesh Pro).
- **Models, textures, card icons and the painting:** made for this project with Blender scripts and procedural generation.
