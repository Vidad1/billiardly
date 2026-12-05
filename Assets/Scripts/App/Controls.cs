using PocketHex.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace PocketHex.App
{
    /// <summary>Actions the player can rebind to another key (Settings → CONTROLS).</summary>
    public enum Control
    {
        // in the room
        MoveForward, MoveBack, MoveLeft, MoveRight, Run, Interact, StandUp, CopyCode, Chat, CameraUp, CameraDown, TeamMode, ThrowBottle, BuyItem, Continue,
        // at the table
        WalkLeft, WalkRight, AimLeft, AimRight, PreciseAim, CancelShot, SpeedUp, CameraView, CardsInfo,
        // cards
        CardLeft, CardRight, CardPlay, CardsDone, PocketBack,
    }

    /// <summary>
    /// Control keys: defaults are as before, the player can rebind them (saved in PlayerPrefs).
    /// Scripts ask not "is E pressed" but "is the Interact action pressed". Left Shift/Ctrl/Alt
    /// also accept the right one, Enter also accepts numpad Enter. The mouse and Esc are not rebindable.
    /// </summary>
    public static class Controls
    {
        public sealed class Def
        {
            public Control Id;
            public string Section;
            public string Label;
            public Key Default;
        }

        public static readonly IReadOnlyList<Def> All = new[]
        {
            D(Control.MoveForward, "IN THE ROOM", "move forward", Key.W),
            D(Control.MoveBack, "IN THE ROOM", "move back", Key.S),
            D(Control.MoveLeft, "IN THE ROOM", "move left", Key.A),
            D(Control.MoveRight, "IN THE ROOM", "move right", Key.D),
            D(Control.Run, "IN THE ROOM", "run", Key.LeftShift),
            D(Control.Interact, "IN THE ROOM", "use: table, mirror, roulette, chair", Key.E),
            D(Control.StandUp, "IN THE ROOM", "stand up from a chair", Key.Space),
            D(Control.CopyCode, "IN THE ROOM", "copy the room code (online)", Key.C),
            D(Control.Chat, "IN THE ROOM", "write in chat (online)", Key.T),
            D(Control.TeamMode, "IN THE ROOM", "host at the table: team mode on / off", Key.Z),
            D(Control.ThrowBottle, "IN THE ROOM", "throw the bottle in your hand", Key.Q),
            D(Control.BuyItem, "IN THE ROOM", "mirror: buy the chosen item", Key.Space),
            D(Control.Continue, "IN THE ROOM", "tutorial: continue", Key.Space),

            D(Control.WalkLeft, "AT THE TABLE", "walk around the table — left", Key.A),
            D(Control.WalkRight, "AT THE TABLE", "walk around the table — right", Key.D),
            D(Control.AimLeft, "AT THE TABLE", "turn the cue left", Key.LeftArrow),
            D(Control.AimRight, "AT THE TABLE", "turn the cue right", Key.RightArrow),
            D(Control.PreciseAim, "AT THE TABLE", "hold: slow, precise aim and walk", Key.LeftShift),
            D(Control.CancelShot, "AT THE TABLE", "cancel the shot", Key.E),
            D(Control.SpeedUp, "AT THE TABLE", "hold: speed up rolling balls", Key.LeftShift),
            D(Control.CameraUp, "AT THE TABLE", "camera higher", Key.UpArrow),
            D(Control.CameraDown, "AT THE TABLE", "camera lower", Key.DownArrow),
            D(Control.CameraView, "AT THE TABLE", "top view / player view", Key.LeftCtrl),
            D(Control.CardsInfo, "AT THE TABLE", "active cards on every player (press to open / close)", Key.Tab),

            D(Control.CardLeft, "CARDS", "previous card or pocket", Key.LeftArrow),
            D(Control.CardRight, "CARDS", "next card or pocket", Key.RightArrow),
            D(Control.CardPlay, "CARDS", "take or play the card", Key.Space),
            D(Control.CardsDone, "CARDS", "done with cards this turn", Key.Enter),
            D(Control.PocketBack, "CARDS", "cancel choosing a pocket (Brick Wall)", Key.Backspace),
        };

        private static Def D(Control id, string section, string label, Key key) =>
            new Def { Id = id, Section = section, Label = label, Default = key };

        private static readonly Dictionary<Control, Key> Cache = new Dictionary<Control, Key>();
        private static string PrefKey(Control c) => "BL_Key_" + c;

        /// <summary>The action's key (rebound or default).</summary>
        public static Key KeyOf(Control c)
        {
            if (Cache.TryGetValue(c, out var k)) return k;
            var def = All.First(d => d.Id == c).Default;
            k = (Key)PlayerPrefs.GetInt(PrefKey(c), (int)def);
            Cache[c] = k;
            return k;
        }

        public static void Set(Control c, Key key)
        {
            Cache[c] = key;
            PlayerPrefs.SetInt(PrefKey(c), (int)key);
            PlayerPrefs.Save();
        }

        public static void ResetAll()
        {
            foreach (var d in All) PlayerPrefs.DeleteKey(PrefKey(d.Id));
            PlayerPrefs.Save();
            Cache.Clear();
        }

        /// <summary>The key is held.</summary>
        public static bool Held(Control c) => Any(c, k => k.isPressed);

        /// <summary>The key was pressed this frame.</summary>
        public static bool Pressed(Control c) => Any(c, k => k.wasPressedThisFrame);

        /// <summary>The key was released this frame.</summary>
        public static bool Released(Control c) => Any(c, k => k.wasReleasedThisFrame);

        private static bool Any(Control c, Func<KeyControl, bool> test)
        {
            var kb = Keyboard.current;
            if (kb == null) return false;
            var key = KeyOf(c);
            if (key == Key.None) return false;
            if (test(kb[key])) return true;
            var twin = Twin(key);
            return twin != Key.None && test(kb[twin]);
        }

        /// <summary>The twin key: left Shift — right Shift, Enter — numpad Enter.</summary>
        private static Key Twin(Key key) => key switch
        {
            Key.LeftShift => Key.RightShift,
            Key.RightShift => Key.LeftShift,
            Key.LeftCtrl => Key.RightCtrl,
            Key.RightCtrl => Key.LeftCtrl,
            Key.LeftAlt => Key.RightAlt,
            Key.RightAlt => Key.LeftAlt,
            Key.Enter => Key.NumpadEnter,
            _ => Key.None,
        };

        /// <summary>Key name for hints: «E», «SHIFT», «TAB».</summary>
        public static string Name(Control c) => KeyName(KeyOf(c));

        public static string KeyName(Key key) => key switch
        {
            Key.None => "—",
            Key.LeftShift or Key.RightShift => "SHIFT",
            Key.LeftCtrl or Key.RightCtrl => "CTRL",
            Key.LeftAlt or Key.RightAlt => "ALT",
            Key.LeftMeta or Key.RightMeta => "CMD",
            Key.Enter or Key.NumpadEnter => "ENTER",
            Key.LeftArrow => Loc.Ctx("key", "LEFT"),
            Key.RightArrow => Loc.Ctx("key", "RIGHT"),
            Key.UpArrow => Loc.Ctx("key", "UP"),
            Key.DownArrow => Loc.Ctx("key", "DOWN"),
            Key.Backspace => "BACKSPACE",
            Key.Space => Loc.Ctx("key", "SPACE"),
            Key.Tab => "TAB",
            _ => key.ToString().ToUpperInvariant().Replace("DIGIT", ""),
        };

        /// <summary>Which key was pressed this frame (for rebinding in the settings); None — none.</summary>
        public static Key PressedKeyThisFrame()
        {
            var kb = Keyboard.current;
            if (kb == null) return Key.None;
            foreach (var k in kb.allKeys)
                if (k != null && k.wasPressedThisFrame && k.keyCode != Key.None) return k.keyCode;
            return Key.None;
        }
    }
}
