using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 인게임 설정 창(UI/UX 기획서 5.7, 설정 와이어프레임): 왼쪽 탭(화면·소리·조작, 계정 탭 없음),
    /// 아래 [기본값] [취소] [적용], 오른쪽 위 X. [적용]을 누르기 전에는 게임에 반영하지 않는다.
    /// 바꾼 값이 있을 때 탭을 옮기거나 닫으면 확인 팝업을 먼저 띄운다. Esc 메뉴(<see cref="PauseMenu"/>)가 연다.
    /// </summary>
    internal sealed class SettingsPanel
    {
        const float Width = 460, Height = 320, TabWidth = 96, Pad = 16, Row = 40;

        enum TabKind { Screen, Sound, Controls }

        struct Values
        {
            public bool Fullscreen;
            public int Width, Height, Master, Sfx, Ambient, Sensitivity;

            public static Values FromSettings() => new Values
            {
                Fullscreen = GameSettings.Fullscreen,
                Width = GameSettings.Width > 0 ? GameSettings.Width : Screen.width,
                Height = GameSettings.Height > 0 ? GameSettings.Height : Screen.height,
                Master = GameSettings.MasterVolume,
                Sfx = GameSettings.SfxVolume,
                Ambient = GameSettings.AmbientVolume,
                Sensitivity = GameSettings.MouseSensitivity,
            };

            public static Values Defaults() => new Values
            {
                Fullscreen = true,
                Width = Screen.currentResolution.width,
                Height = Screen.currentResolution.height,
                Master = GameSettings.DefaultMaster,
                Sfx = GameSettings.DefaultSfx,
                Ambient = GameSettings.DefaultAmbient,
                Sensitivity = GameSettings.DefaultSensitivity,
            };

            public bool Same(Values o) => Fullscreen == o.Fullscreen && Width == o.Width && Height == o.Height && Master == o.Master
                && Sfx == o.Sfx && Ambient == o.Ambient && Sensitivity == o.Sensitivity;
        }

        static readonly string[] TabNames = { "화면", "소리", "조작" };

        readonly System.Action close;
        TabKind tab;
        Values applied, editing;
        List<Vector2Int> resolutions;

        public bool IsOpen { get; private set; }

        public SettingsPanel(System.Action onClose) => close = onClose;

        bool Dirty => !editing.Same(applied);

        public void Open()
        {
            IsOpen = true;
            tab = TabKind.Screen;
            applied = editing = Values.FromSettings();
            resolutions = GameSettings.Resolutions();
        }

        /// <summary>Esc·X·취소: 바꾼 값이 있으면 "저장하지 않고 나갈까요?"를 먼저 묻는다.</summary>
        public void RequestClose()
        {
            if (!Dirty)
            {
                Shut();
                return;
            }
            GamePopup.Close("설정", "변경 사항을 저장하지 않고 나갈까요?", "예", Shut, "아니오");
        }

        void Shut()
        {
            IsOpen = false;
            close?.Invoke();
        }

        void Apply()
        {
            GameSettings.Fullscreen = editing.Fullscreen;
            GameSettings.Width = editing.Width;
            GameSettings.Height = editing.Height;
            GameSettings.MasterVolume = editing.Master;
            GameSettings.SfxVolume = editing.Sfx;
            GameSettings.AmbientVolume = editing.Ambient;
            GameSettings.MouseSensitivity = editing.Sensitivity;
            GameSettings.Apply();
            GameSettings.Save();
            applied = editing;
            GamePopup.Short("설정을 적용했어요");
        }

        void SwitchTab(TabKind next)
        {
            if (next == tab) return;
            if (!Dirty)
            {
                tab = next;
                return;
            }
            // 기획서: 미적용 값이 있을 때 다른 탭으로 가면 "바꾼 값을 적용할까요?" [적용] / [적용 안 함].
            GamePopup.Close("설정", "바꾼 값을 적용할까요?", "적용", () => { Apply(); tab = next; }, "적용 안 함", () => { editing = applied; tab = next; });
        }

        public void Draw()
        {
            float s = GameUi.Scale, w = Width * s, h = Height * s, pad = Pad * s;
            var box = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h);
            GameUi.Panel(box);
            // 머리줄: 제목, 안내 배지, X.
            var head = new Rect(box.x + pad, box.y + pad * .75f, w - pad * 2, 24 * s);
            GameUi.Text(head, "설정", 15, GameUi.Paper, TextAnchor.MiddleLeft, true);
            // 메뉴를 열어도 시간은 흐른다(12-21).
            const string badge = "게임은 계속 진행 중입니다";
            float bw = GameUi.TextWidth(badge, 10) + 20 * s;
            var badgeRect = new Rect(head.x + GameUi.TextWidth("설정", 15, true) + 12 * s, head.center.y - 9 * s, bw, 18 * s);
            if (Event.current.type == EventType.Repaint) GameUi.Rounded(badgeRect, new Color(GameUi.Gold.r, GameUi.Gold.g, GameUi.Gold.b, .16f), 9 * s);
            GameUi.Text(badgeRect, badge, 10, GameUi.Gold);
            if (GameUi.Close(new Rect(box.xMax - pad - 22 * s, head.center.y - 11 * s, 22 * s, 22 * s))) RequestClose();
            if (Event.current.type == EventType.Repaint) GameUi.Solid(new Rect(box.x + pad, head.yMax + 6 * s, w - pad * 2, Mathf.Max(1, s)), GameUi.GoldLine);

            // 왼쪽 탭.
            float top = head.yMax + 16 * s;
            for (int i = 0; i < TabNames.Length; i++)
            {
                var r = new Rect(box.x + pad, top + i * 36 * s, TabWidth * s, 30 * s);
                if (GameUi.Tab(r, TabNames[i], (int)tab == i)) SwitchTab((TabKind)i);
            }

            // 오른쪽 내용.
            var body = new Rect(box.x + pad + TabWidth * s + 14 * s, top, w - pad * 2 - TabWidth * s - 14 * s, h - (top - box.y) - 60 * s);
            if (Event.current.type == EventType.Repaint) GameUi.Rounded(body, new Color(0, 0, 0, .18f), 8 * s);
            var inner = new Rect(body.x + 12 * s, body.y + 8 * s, body.width - 24 * s, body.height - 16 * s);
            switch (tab)
            {
                case TabKind.Screen: DrawScreen(inner, s); break;
                case TabKind.Sound: DrawSound(inner, s); break;
                case TabKind.Controls: DrawControls(inner, s); break;
            }

            // 아래 버튼.
            float bh = 30 * s, by = box.yMax - pad - bh, bwide = 84 * s, gap = 8 * s;
            if (GameUi.Button(new Rect(box.x + pad, by, bwide, bh), "기본값")) editing = Values.Defaults();
            if (GameUi.Button(new Rect(box.xMax - pad - bwide, by, bwide, bh), "적용", GameUi.ButtonKind.Primary, Dirty)) Apply();
            if (GameUi.Button(new Rect(box.xMax - pad - bwide * 2 - gap, by, bwide, bh), "취소")) RequestClose();
        }

        // 왼쪽 이름 + 오른쪽 칸 한 줄.
        Rect Line(Rect inner, int index, string name, float s)
        {
            var r = new Rect(inner.x, inner.y + index * Row * s, inner.width, Row * s);
            GameUi.Text(new Rect(r.x, r.y, 90 * s, r.height), name, 12, GameUi.Paper, TextAnchor.MiddleLeft);
            return new Rect(r.x + 96 * s, r.center.y - 13 * s, r.width - 96 * s, 26 * s);
        }

        void DrawScreen(Rect inner, float s)
        {
            var mode = Line(inner, 0, "창 모드", s);
            string[] modes = { "창 모드", "전체 화면" };
            editing.Fullscreen = GameUi.Stepper(mode, modes[editing.Fullscreen ? 1 : 0], editing.Fullscreen ? 1 : 0, 2) == 1;

            var res = Line(inner, 1, "해상도", s);
            int index = resolutions.FindIndex(r => r.x == editing.Width && r.y == editing.Height);
            if (index < 0) index = resolutions.Count - 1;
            int next = GameUi.Stepper(res, editing.Width + " × " + editing.Height, index, resolutions.Count);
            if (next != index || resolutions.FindIndex(r => r.x == editing.Width && r.y == editing.Height) < 0)
            {
                editing.Width = resolutions[next].x;
                editing.Height = resolutions[next].y;
            }
#if UNITY_EDITOR
            GameUi.Text(new Rect(inner.x, inner.y + Row * 2 * s, inner.width, 20 * s), "에디터에서는 창 크기가 바뀌지 않아요(빌드에서 적용)", 10, GameUi.Faint, TextAnchor.MiddleLeft);
#endif
        }

        void DrawSound(Rect inner, float s)
        {
            editing.Master = SliderLine(inner, 0, "전체 음량", editing.Master, s);
            editing.Sfx = SliderLine(inner, 1, "효과음", editing.Sfx, s);
            editing.Ambient = SliderLine(inner, 2, "환경음", editing.Ambient, s);
        }

        void DrawControls(Rect inner, float s)
        {
            editing.Sensitivity = Mathf.Max(1, SliderLine(inner, 0, "마우스 감도", editing.Sensitivity, s));
            // 조작 키 안내(기획서 4장 HUD "조작 키").
            string[] keys = { "WASD", "Space", "E", "F", "Z", "G", "Tab", "N", "Esc" };
            string[] what = { "이동", "점프", "상호작용", "횃불", "쉬기", "내려놓기", "가방", "지도", "메뉴" };
            float y = inner.y + Row * s + 6 * s, x = inner.x, colW = inner.width / 3f;
            for (int i = 0; i < keys.Length; i++)
            {
                float cx = x + (i % 3) * colW, cy = y + (i / 3) * 24 * s + 10 * s;
                float kw = GameUi.KeyCap(new Vector2(cx, cy), keys[i]);
                GameUi.Text(new Rect(cx + kw + 6 * s, cy - 10 * s, colW - kw - 8 * s, 20 * s), what[i], 10, GameUi.Muted, TextAnchor.MiddleLeft);
            }
        }

        int SliderLine(Rect inner, int index, string name, int value, float s)
        {
            var r = Line(inner, index, name, s);
            float numW = 34 * s;
            float v = GameUi.Slider(new Rect(r.x, r.y, r.width - numW - 8 * s, r.height), value, 0, 100);
            int result = Mathf.RoundToInt(v);
            GameUi.Text(new Rect(r.xMax - numW, r.y, numW, r.height), result.ToString(), 12, GameUi.Paper, TextAnchor.MiddleRight, true);
            return result;
        }
    }
}
