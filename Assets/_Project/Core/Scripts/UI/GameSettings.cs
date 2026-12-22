using System;
using System.Collections.Generic;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 화면·소리·조작 설정값(UI/UX 기획서 5.6·5.7). PC에 저장(PlayerPrefs)하고 시작할 때 한 번 적용한다.
    /// 아웃게임 설정과 인게임 Esc 설정이 같은 값을 쓰도록 Core에 둔다. 값을 바꾸는 쪽은 <see cref="Apply"/> 뒤 <see cref="Save"/>를 부른다.
    /// </summary>
    public static class GameSettings
    {
        public const int DefaultMaster = 80, DefaultSfx = 100, DefaultAmbient = 100, DefaultSensitivity = 50;

        const string Prefix = "settings.";

        /// <summary>전체 화면(true) / 창 모드(false).</summary>
        public static bool Fullscreen { get; set; } = true;

        /// <summary>해상도 가로·세로. 0이면 지금 화면 그대로.</summary>
        public static int Width { get; set; }
        public static int Height { get; set; }

        /// <summary>전체 음량 0~100.</summary>
        public static int MasterVolume { get; set; } = DefaultMaster;

        /// <summary>효과음 0~100. 효과음을 내는 쪽이 <see cref="SfxScale"/>을 곱한다.</summary>
        public static int SfxVolume { get; set; } = DefaultSfx;

        /// <summary>환경음(파도·정글) 0~100. 환경음을 내는 쪽이 <see cref="AmbientScale"/>을 곱한다.</summary>
        public static int AmbientVolume { get; set; } = DefaultAmbient;

        /// <summary>마우스 감도 1~100. 50이 지금까지의 기본 감도.</summary>
        public static int MouseSensitivity { get; set; } = DefaultSensitivity;

        public static float SfxScale => SfxVolume / 100f;
        public static float AmbientScale => AmbientVolume / 100f;

        /// <summary>시점 회전에 곱할 배율(감도 50 = 1배).</summary>
        public static float SensitivityScale => Mathf.Max(1, MouseSensitivity) / (float)DefaultSensitivity;

        /// <summary>값이 적용될 때마다(소리 쪽이 다시 읽도록).</summary>
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LoadOnStart()
        {
            Changed = null;
            Load();
            Apply(changeScreen: false);
        }

        public static void Load()
        {
            Fullscreen = PlayerPrefs.GetInt(Prefix + "fullscreen", Screen.fullScreen ? 1 : 0) != 0;
            Width = PlayerPrefs.GetInt(Prefix + "width", 0);
            Height = PlayerPrefs.GetInt(Prefix + "height", 0);
            MasterVolume = PlayerPrefs.GetInt(Prefix + "master", DefaultMaster);
            SfxVolume = PlayerPrefs.GetInt(Prefix + "sfx", DefaultSfx);
            AmbientVolume = PlayerPrefs.GetInt(Prefix + "ambient", DefaultAmbient);
            MouseSensitivity = PlayerPrefs.GetInt(Prefix + "sensitivity", DefaultSensitivity);
        }

        public static void Save()
        {
            PlayerPrefs.SetInt(Prefix + "fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "width", Width);
            PlayerPrefs.SetInt(Prefix + "height", Height);
            PlayerPrefs.SetInt(Prefix + "master", MasterVolume);
            PlayerPrefs.SetInt(Prefix + "sfx", SfxVolume);
            PlayerPrefs.SetInt(Prefix + "ambient", AmbientVolume);
            PlayerPrefs.SetInt(Prefix + "sensitivity", MouseSensitivity);
            PlayerPrefs.Save();
        }

        /// <summary>기획서 [기본값] 버튼 값.</summary>
        public static void ResetToDefault()
        {
            Fullscreen = true;
            Width = Height = 0;
            MasterVolume = DefaultMaster;
            SfxVolume = DefaultSfx;
            AmbientVolume = DefaultAmbient;
            MouseSensitivity = DefaultSensitivity;
        }

        /// <summary>지금 값을 게임에 반영한다. 에디터에서는 창 크기를 바꾸지 않는다.</summary>
        public static void Apply(bool changeScreen = true)
        {
            AudioListener.volume = Mathf.Clamp01(MasterVolume / 100f);
            UiSound.Volume = SfxScale;
#if !UNITY_EDITOR
            if (changeScreen)
            {
                int w = Width > 0 ? Width : Screen.width, h = Height > 0 ? Height : Screen.height;
                Screen.SetResolution(w, h, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
            }
#endif
            Changed?.Invoke();
        }

        /// <summary>고를 수 있는 해상도(가로x세로, 같은 크기는 한 번만, 작은 것부터).</summary>
        public static List<Vector2Int> Resolutions()
        {
            var list = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var size = new Vector2Int(r.width, r.height);
                if (size.x >= 1024 && !list.Contains(size)) list.Add(size);
            }
            if (list.Count == 0) list.Add(new Vector2Int(Screen.width, Screen.height));
            list.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            return list;
        }
    }
}
