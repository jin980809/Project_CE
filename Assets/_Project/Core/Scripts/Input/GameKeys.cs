using System;
using System.Collections.Generic;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace ProjectCE.Core
{
    /// <summary>
    /// 동작마다 어떤 키를 쓰는지 한곳에서 정한다(12-22: 설정에서 조작 키 바꾸기). PC에 저장(PlayerPrefs)한다.
    /// 키를 읽는 쪽은 eKey 같은 장치 키 대신 <see cref="Pressed"/>·<see cref="Held"/>·<see cref="Released"/>를 쓴다.
    /// 화면 안내는 지금처럼 기본 키로 "[E] 줍기"라고 쓰면 된다. 그릴 때 GameUi가 <see cref="Shown"/>을 거쳐 바뀐 키로 보인다.
    /// </summary>
    public static class GameKeys
    {
        private const string Prefix = "settings.key.";
        // 지도 기본 키가 N이던 때(12-28 전) 저장한 키를 한 번만 새 기본 키 M으로 옮기는 표시.
        private const string MapMovedKey = Prefix + "mapMoved";

        // GameAction 순서와 같다.
        private static readonly Key[] Defaults =
        {
            Key.W, Key.S, Key.A, Key.D, Key.LeftShift, Key.Space, Key.LeftCtrl, Key.E,
            Key.Z, Key.G, Key.R, Key.T, Key.Tab, Key.M,
        };

        private static readonly string[] Titles =
        {
            "앞으로", "뒤로", "왼쪽", "오른쪽", "달리기", "점프", "잠수", "상호작용",
            "쉬기", "내려놓기", "설치 방향", "설치 모양", "가방", "지도",
        };

        private static Key[] _keys = (Key[])Defaults.Clone();
        private static string[] _names = Array.Empty<string>();
        private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>();
        private static bool _capturing;
        private static int _quietFrame = -1;

        public static int Count => Defaults.Length;

        /// <summary>새 키를 고르는 중. 그동안 누른 키로 가방이 열리거나 하지 않게 모든 동작 키를 막는다.</summary>
        public static bool Capturing
        {
            get => _capturing;
            set
            {
                // 고른 키를 누른 바로 그 프레임도 동작으로 치지 않는다(어느 Update가 먼저 돌지 모른다).
                if (_capturing && !value) _quietFrame = Time.frameCount;
                _capturing = value;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void LoadOnStart()
        {
            _capturing = false;
            _quietFrame = -1;
            GameUi.KeyName = Shown;
            Load();
        }

        public static bool Pressed(GameAction action) => Control(action)?.wasPressedThisFrame ?? false;
        public static bool Held(GameAction action) => Control(action)?.isPressed ?? false;
        public static bool Released(GameAction action) => Control(action)?.wasReleasedThisFrame ?? false;

        private static KeyControl Control(GameAction action)
        {
            var keyboard = Keyboard.current;
            // 로딩 화면 뒤에서 가방이 열리거나 캐릭터가 움직이지 않게 한다.
            // 채팅을 쓰는 동안 누르는 키는 모두 글자다. 키마다 따로 막으면 빠뜨리기 쉬워 여기서 한 번에 막는다.
            if (keyboard == null || GameUi.Covered || _capturing || PlayerFocus.Typing || _quietFrame == Time.frameCount) return null;
            return keyboard[_keys[(int)action]];
        }

        /// <summary>설정 화면에 보일 동작 이름.</summary>
        public static string Title(GameAction action) => Titles[(int)action];

        /// <summary>지금 이 동작에 쓰는 키 이름.</summary>
        public static string Name(GameAction action) => _names[(int)action];

        /// <summary>지금 키(사본). 설정 화면이 고친 뒤 <see cref="Apply"/>로 돌려준다.</summary>
        public static Key[] Copy() => (Key[])_keys.Clone();

        public static Key[] DefaultCopy() => (Key[])Defaults.Clone();

        /// <summary>고친 키를 쓰고 저장한다.</summary>
        public static void Apply(Key[] keys)
        {
            _keys = (Key[])keys.Clone();
            for (int i = 0; i < _keys.Length; i++) PlayerPrefs.SetString(Prefix + (GameAction)i, _keys[i].ToString());
            PlayerPrefs.SetInt(MapMovedKey, 1);
            PlayerPrefs.Save();
            BuildLabels();
        }

        private static void Load()
        {
            _keys = (Key[])Defaults.Clone();
            for (int i = 0; i < _keys.Length; i++)
            {
                if (Enum.TryParse(PlayerPrefs.GetString(Prefix + (GameAction)i, ""), out Key saved) && Allowed(saved)) _keys[i] = saved;
            }
            // 예전 기본값 N이 저장된 PC도 M을 쓴다. M을 다른 동작에 주었으면 그대로 둔다. 바꾼 뒤 다시 N을 고르면 그 뜻을 따른다.
            int map = (int)GameAction.Map;
            if (PlayerPrefs.GetInt(MapMovedKey, 0) == 0 && _keys[map] == Key.N && Array.IndexOf(_keys, Key.M) < 0) _keys[map] = Key.M;
            // 버전이 바뀌어 새 동작의 기본 키가 저장된 키와 겹치면 한 키로 두 가지가 되므로 기본값으로 돌린다.
            if (new HashSet<Key>(_keys).Count != _keys.Length) _keys = (Key[])Defaults.Clone();
            BuildLabels();
        }

        /// <summary>동작에 줄 수 있는 키인지. 다른 곳이 정해 놓고 쓰는 키(Esc, 숫자, 방향키, Alt, Enter, F1~F12 등)는 안 된다.</summary>
        public static bool Allowed(Key key)
        {
            if (key >= Key.A && key <= Key.Z) return true;
            switch (key)
            {
                case Key.Space:
                case Key.Tab:
                case Key.Backquote:
                case Key.Quote:
                case Key.Semicolon:
                case Key.Comma:
                case Key.Period:
                case Key.Slash:
                case Key.Backslash:
                case Key.LeftBracket:
                case Key.RightBracket:
                case Key.Minus:
                case Key.Equals:
                case Key.LeftShift:
                case Key.RightShift:
                case Key.LeftCtrl:
                case Key.RightCtrl:
                case Key.CapsLock:
                case Key.Backspace:
                case Key.Insert:
                case Key.Delete:
                case Key.Home:
                case Key.End:
                case Key.PageUp:
                case Key.PageDown:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// keys[action]을 key로 바꾼다. 다른 동작이 쓰던 키면 그 동작에 원래 키를 주어 서로 바꾼다(키 없는 동작이 생기지 않게).
        /// 서로 바꾼 동작을 돌려주고, 겹치지 않으면 null.
        /// </summary>
        public static GameAction? Assign(Key[] keys, GameAction action, Key key)
        {
            int index = (int)action, other = Array.IndexOf(keys, key);
            if (other == index) return null;
            if (other >= 0) keys[other] = keys[index];
            keys[index] = key;
            return other >= 0 ? (GameAction)other : (GameAction?)null;
        }

        /// <summary>화면에 쓸 짧은 키 이름.</summary>
        public static string NameOf(Key key)
        {
            switch (key)
            {
                case Key.LeftShift: return "Shift";
                case Key.RightShift: return "오른쪽 Shift";
                case Key.LeftCtrl: return "Ctrl";
                case Key.RightCtrl: return "오른쪽 Ctrl";
                case Key.Backquote: return "`";
                case Key.Quote: return "'";
                case Key.Semicolon: return ";";
                case Key.Comma: return ",";
                case Key.Period: return ".";
                case Key.Slash: return "/";
                case Key.Backslash: return "\\";
                case Key.LeftBracket: return "[";
                case Key.RightBracket: return "]";
                case Key.Minus: return "-";
                case Key.Equals: return "=";
                case Key.CapsLock: return "Caps";
                case Key.Insert: return "Ins";
                case Key.Delete: return "Del";
                case Key.PageUp: return "PgUp";
                case Key.PageDown: return "PgDn";
                default: return key.ToString();
            }
        }

        /// <summary>기본 키로 적은 안내("E", "E 길게", "WASD")를 지금 키로 바꾼다. 바꿀 수 없는 키는 그대로.</summary>
        public static string Shown(string label) => label != null && Labels.TryGetValue(label, out string shown) ? shown : label;

        // 안내는 매 프레임 그려지므로 키가 바뀔 때 한 번만 만들어 둔다.
        private static void BuildLabels()
        {
            _names = new string[_keys.Length];
            Labels.Clear();
            for (int i = 0; i < _keys.Length; i++)
            {
                _names[i] = NameOf(_keys[i]);
                string original = NameOf(Defaults[i]);
                Labels[original] = _names[i];
                Labels[original + " 길게"] = _names[i] + " 길게";
            }
            Labels["왼쪽 Ctrl"] = Name(GameAction.Dive);
            string w = Name(GameAction.Forward), a = Name(GameAction.Left), s = Name(GameAction.Back), d = Name(GameAction.Right);
            bool single = w.Length + a.Length + s.Length + d.Length == 4;
            Labels["WASD"] = single ? w + a + s + d : string.Join(" ", w, a, s, d);
            Labels["W/S"] = w + "/" + s;
            Labels["A/D"] = a + "/" + d;
        }
    }
}
