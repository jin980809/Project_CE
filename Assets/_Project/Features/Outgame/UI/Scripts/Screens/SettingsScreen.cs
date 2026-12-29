using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 설정: 화면과 소리(인게임 Esc 설정과 같은 <see cref="GameSettings"/> 값), 로그아웃, 계정 삭제(두 번 눌러야 함).
    /// 바꾼 값은 [적용]을 눌러야 저장되고, 그냥 나가면 버린다. 닉네임 바꾸기는 타이틀의 닉네임을 누르면 뜬다.
    /// </summary>
    public sealed class SettingsScreen : OutgameScreen
    {
        [Header("화면")]
        [SerializeField] private Text _mode;
        [SerializeField] private Button _modePrev;
        [SerializeField] private Button _modeNext;
        [SerializeField] private Text _resolution;
        [SerializeField] private Button _resolutionPrev;
        [SerializeField] private Button _resolutionNext;

        [Header("소리·조작")]
        [SerializeField] private Slider _master;
        [SerializeField] private Text _masterValue;
        [SerializeField] private Slider _sfx;
        [SerializeField] private Text _sfxValue;
        [SerializeField] private Slider _ambient;
        [SerializeField] private Text _ambientValue;
        [SerializeField] private Slider _sensitivity;
        [SerializeField] private Text _sensitivityValue;
        [SerializeField] private Button _defaults;
        [SerializeField] private Button _apply;

        [Header("계정 관리")]
        [SerializeField] private Button _logout;
        [SerializeField] private InputField _password;
        [SerializeField] private Button _delete;
        [SerializeField] private Text _deleteHint;

        [SerializeField] private Button _back;

        private List<Vector2Int> _resolutions;
        private bool _fullscreen;
        private Vector2Int _size;

        // 계정 삭제는 되돌릴 수 없어서 한 번 더 눌러야 한다.
        private bool _deleteArmed;

        public override OutgameStep Step => OutgameStep.Settings;

        protected override void OnBind()
        {
            Click(_logout, () => Flow.Run(Flow.Login.LogoutAsync));
            Click(_delete, OnDelete);
            Click(_back, Flow.BackToMainMenu);
            Click(_modePrev, ToggleMode);
            Click(_modeNext, ToggleMode);
            Click(_resolutionPrev, () => StepResolution(-1));
            Click(_resolutionNext, () => StepResolution(1));
            Click(_defaults, ShowDefaults);
            Click(_apply, Apply);
            Watch(_master);
            Watch(_sfx);
            Watch(_ambient);
            Watch(_sensitivity);
        }

        public override void OnShow()
        {
            _deleteArmed = false;
            if (_password != null)
            {
                _password.text = "";
            }

            _resolutions = GameSettings.Resolutions();
            _fullscreen = GameSettings.Fullscreen;
            _size = CurrentSize();
            Set(_master, GameSettings.MasterVolume);
            Set(_sfx, GameSettings.SfxVolume);
            Set(_ambient, GameSettings.AmbientVolume);
            Set(_sensitivity, GameSettings.MouseSensitivity);
        }

        public override void OnEscape() => Flow.BackToMainMenu();

        public override void Refresh()
        {
            SetButtonText(_delete, _deleteArmed ? "정말 삭제" : "계정 삭제");
            SetText(_deleteHint, _deleteArmed
                ? "한 번 더 누르면 계정과 내 섬이 지워지고 되돌릴 수 없어요."
                : "비밀번호를 입력하고 누르세요.");
            RefreshValues();
        }

        private void RefreshValues()
        {
            SetText(_mode, _fullscreen ? "전체 화면" : "창 모드");
            SetText(_resolution, $"{_size.x} × {_size.y}");
            SetText(_masterValue, Read(_master, GameSettings.MasterVolume).ToString());
            SetText(_sfxValue, Read(_sfx, GameSettings.SfxVolume).ToString());
            SetText(_ambientValue, Read(_ambient, GameSettings.AmbientVolume).ToString());
            SetText(_sensitivityValue, Read(_sensitivity, GameSettings.MouseSensitivity).ToString());

            if (_resolutions != null)
            {
                var index = _resolutions.IndexOf(_size);
                Enable(_resolutionPrev, index != 0);
                Enable(_resolutionNext, index != _resolutions.Count - 1);
            }

            Enable(_apply, Dirty);
        }

        private bool Dirty =>
            _fullscreen != GameSettings.Fullscreen || _size != CurrentSize()
            || Read(_master, GameSettings.MasterVolume) != GameSettings.MasterVolume
            || Read(_sfx, GameSettings.SfxVolume) != GameSettings.SfxVolume
            || Read(_ambient, GameSettings.AmbientVolume) != GameSettings.AmbientVolume
            || Read(_sensitivity, GameSettings.MouseSensitivity) != GameSettings.MouseSensitivity;

        private static Vector2Int CurrentSize() => new Vector2Int(
            GameSettings.Width > 0 ? GameSettings.Width : Screen.width,
            GameSettings.Height > 0 ? GameSettings.Height : Screen.height);

        private void ToggleMode()
        {
            _fullscreen = !_fullscreen;
            RefreshValues();
        }

        private void StepResolution(int step)
        {
            if (_resolutions == null || _resolutions.Count == 0)
            {
                return;
            }

            // 창 크기를 손으로 바꿔 목록에 없는 크기면 가장 큰 것부터 고르게 한다.
            var index = _resolutions.IndexOf(_size);
            index = index < 0 ? _resolutions.Count - 1 : Mathf.Clamp(index + step, 0, _resolutions.Count - 1);
            _size = _resolutions[index];
            RefreshValues();
        }

        private void ShowDefaults()
        {
            _fullscreen = true;
            _size = new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);
            Set(_master, GameSettings.DefaultMaster);
            Set(_sfx, GameSettings.DefaultSfx);
            Set(_ambient, GameSettings.DefaultAmbient);
            Set(_sensitivity, GameSettings.DefaultSensitivity);
            RefreshValues();
        }

        private void Apply()
        {
            // 소리만 바꿨을 때 창 크기까지 다시 맞추면 화면이 깜빡인다.
            var screenChanged = _fullscreen != GameSettings.Fullscreen || _size != CurrentSize();
            if (screenChanged)
            {
                GameSettings.Fullscreen = _fullscreen;
                GameSettings.Width = _size.x;
                GameSettings.Height = _size.y;
            }

            GameSettings.MasterVolume = Read(_master, GameSettings.MasterVolume);
            GameSettings.SfxVolume = Read(_sfx, GameSettings.SfxVolume);
            GameSettings.AmbientVolume = Read(_ambient, GameSettings.AmbientVolume);
            GameSettings.MouseSensitivity = Read(_sensitivity, GameSettings.MouseSensitivity);
            GameSettings.Apply(screenChanged);
            GameSettings.Save();
            RefreshValues();
        }

        private void Watch(Slider slider)
        {
            if (slider != null)
            {
                slider.onValueChanged.AddListener(_ => RefreshValues());
            }
        }

        private static void Set(Slider slider, int value)
        {
            if (slider != null)
            {
                slider.SetValueWithoutNotify(value);
            }
        }

        private static int Read(Slider slider, int fallback) => slider != null ? Mathf.RoundToInt(slider.value) : fallback;

        private static void Enable(Button button, bool on)
        {
            if (button != null)
            {
                button.interactable = on;
            }
        }

        private void OnDelete()
        {
            if (!_deleteArmed)
            {
                _deleteArmed = true;
                Refresh();
                return;
            }

            _deleteArmed = false;
            Flow.Run(() => Flow.Settings.DeleteAccountAsync(Value(_password)));
        }
    }
}
