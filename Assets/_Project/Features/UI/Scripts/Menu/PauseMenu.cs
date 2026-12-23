using Mirror;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 인게임 Esc 메뉴(UI/UX 기획서 5장 메뉴·5.7, UI 시안 23).
    /// [계속하기] [설정] [섬 저장(방장)] [타이틀로] [게임 종료]. 혼자 하든 여럿이든 시간은 멈추지 않고, 메뉴가 떠 있는 동안 내 캐릭터만 멈춘다(12-21 사용자 요청, 지도와 같은 규칙).
    /// 열려 있는 동안은 커서를 풀어 이동·공격을 막는다(생존자 쪽이 PlayerFocus.CursorWanted를 본다).
    /// 다른 창이나 팝업이 떠 있으면 Esc는 그쪽을 먼저 닫고, 메뉴는 열지 않는다.
    /// SurvivalHud가 같은 오브젝트에 붙인다.
    /// </summary>
    public sealed class PauseMenu : MonoBehaviour
    {
        /// <summary>Esc 메뉴(설정 창 포함)가 떠 있는지.</summary>
        public static bool IsOpen { get; private set; }

        const float Width = 220, Pad = 16, TitleHeight = 30, ButtonHeight = 32, ButtonGap = 8, HintHeight = 26;
        const float ConfirmWidth = 320;

        enum Page { Main, ConfirmTitle, ConfirmQuit, Settings }
        enum Item { Continue, Settings, Save, Title, Quit }

        Page page;
        int selected;
        // 지난 프레임 끝에 다른 창(가방·지도·기장 선택지·연출·팝업)이 떠 있었는지. 그 창을 닫는 Esc로 메뉴가 같이 열리지 않게 한다.
        // 이번 프레임에는 기능마다 Update 순서가 달라 이미 닫혔을 수도 있어서 지난 프레임 값을 본다.
        bool blockedLastFrame = true, popupLastFrame;
        bool saving;
        SettingsPanel settings;
        readonly System.Collections.Generic.List<Item> items = new System.Collections.Generic.List<Item>();

        private void Awake()
        {
            settings = new SettingsPanel(() => ShowMain(Item.Settings));
        }

        private void Update()
        {
            var keys = Keyboard.current;
            if (keys == null) return;
            if (!IsOpen)
            {
                if (keys.escapeKey.wasPressedThisFrame && !blockedLastFrame && !Blocked()) SetOpen(true);
                return;
            }
            // 메뉴 위에 확인 팝업이 떠 있으면 키는 팝업 것이다(PopupHud가 처리).
            if (GamePopup.IsOpen || popupLastFrame) return;
            // 새 조작 키를 기다리는 중이면 Esc도 메뉴가 아니라 그쪽이 받는다(그만두기).
            if (page == Page.Settings && settings.Waiting)
            {
                settings.ReadKey(keys);
                return;
            }

            if (keys.escapeKey.wasPressedThisFrame)
            {
                switch (page)
                {
                    case Page.Settings: settings.RequestClose(); break;
                    case Page.Main: SetOpen(false); break;
                    // 확인 창에서는 한 단계만 뒤로.
                    default: ShowMain(page == Page.ConfirmQuit ? Item.Quit : Item.Title); break;
                }
                return;
            }
            if (page == Page.Settings) return;
            int count = page == Page.Main ? items.Count : 2;
            if (keys.upArrowKey.wasPressedThisFrame || keys.leftArrowKey.wasPressedThisFrame) selected = (selected + count - 1) % count;
            if (keys.downArrowKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame) selected = (selected + 1) % count;
            if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
            {
                UiSound.Click();
                Press(selected);
            }
        }

        private void LateUpdate()
        {
            popupLastFrame = GamePopup.IsOpen;
            if (IsOpen)
            {
                // 다른 기능이 창을 닫으며 커서 요청을 꺼도 메뉴가 떠 있는 동안은 커서를 유지한다.
                PlayerFocus.CursorNeeded = true;
                // 섬을 다시 만드는 중이거나 연출이 시작되면 메뉴를 닫는다.
                if (IslandLoadProgress.Building || GimmickCutscene.Playing) SetOpen(false);
                return;
            }
            blockedLastFrame = Blocked();
        }

        static bool Blocked() =>
            PlayerFocus.CursorWanted && !PlayerFocus.ReviveShown || PlayerFocus.Placing || MapHud.IsOpen || GamePopup.IsOpen
            || GimmickCutscene.Playing || IslandLoadProgress.Building || GameUi.Covered
            // 채팅을 닫는 Esc로 메뉴가 같이 열리지 않게.
            || PlayerFocus.Typing;

        /// <summary>혼자 하는 중(방장 혼자이거나 네트워크 없이 연 섬). 기획서: 싱글이면 메뉴를 열 때 timescale 0.</summary>
        private void OnDisable()
        {
            if (IsOpen) SetOpen(false);
        }

        void SetOpen(bool open)
        {
            IsOpen = open;
            GameKeys.Capturing = false;
            PlayerFocus.CursorNeeded = open;
            PlayerFocus.MenuOpen = open;
            page = Page.Main;
            selected = 0;
            if (open) BuildItems();
            // 닫은 프레임의 Esc로 바로 다시 열리지 않게.
            blockedLastFrame = true;
        }

        void ShowMain(Item focus)
        {
            page = Page.Main;
            BuildItems();
            selected = Mathf.Max(0, items.IndexOf(focus));
        }

        void BuildItems()
        {
            items.Clear();
            items.Add(Item.Continue);
            items.Add(Item.Settings);
            // 수동 저장은 방장만(기획서 "호스트 수동 저장"). 월드로 연 섬이어야 저장기가 있다.
            if (CanSave) items.Add(Item.Save);
            items.Add(Item.Title);
            items.Add(Item.Quit);
        }

        static bool CanSave => WorldSaveRunner.Current != null && (NetworkServer.active || !NetworkClient.active);

        void Press(int index)
        {
            switch (page)
            {
                case Page.Main:
                    if (index < 0 || index >= items.Count) return;
                    switch (items[index])
                    {
                        case Item.Continue: SetOpen(false); break;
                        case Item.Settings:
                            page = Page.Settings;
                            settings.Open();
                            break;
                        case Item.Save: SaveNow(); break;
                        case Item.Title:
                            if (!IslandExit.CanLeave) return;
                            page = Page.ConfirmTitle;
                            // 실수로 Enter를 두 번 눌러도 나가지 않게 [취소]부터 고른다.
                            selected = 0;
                            break;
                        case Item.Quit:
                            page = Page.ConfirmQuit;
                            selected = 0;
                            break;
                    }
                    return;
                case Page.ConfirmTitle:
                    if (index == 1) LeaveToTitle();
                    else ShowMain(Item.Title);
                    return;
                case Page.ConfirmQuit:
                    if (index == 1) Quit();
                    else ShowMain(Item.Quit);
                    return;
            }
        }

        async void SaveNow()
        {
            if (saving || WorldSaveRunner.Current == null) return;
            saving = true;
            GamePopup.Short("섬을 저장하는 중…");
            try
            {
                await WorldSaveRunner.Current.SaveManualAsync();
                GamePopup.Short("섬을 저장했어요");
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[PauseMenu] 수동 저장 실패: " + e.Message);
                GamePopup.Short("저장하지 못했어요. 잠시 뒤 다시 해 주세요");
            }
            finally
            {
                saving = false;
            }
        }

        void LeaveToTitle()
        {
            SetOpen(false);
            IslandExit.LeaveToTitle();
        }

        void Quit()
        {
            SetOpen(false);
            // 방장이 끄면 섬이 닫히므로 끄기 전에 저장한다(나가기와 같은 저장).
            if (IslandExit.IsHost || !NetworkClient.active) WorldSaveRunner.Current?.SaveOnLeave();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---- 그리기

        private void OnGUI()
        {
            if (!IsOpen) return;
            // 다른 HUD 위, 팝업(-20) 아래.
            GUI.depth = -10;
            GameUi.Backdrop(.45f);
            switch (page)
            {
                case Page.Main: DrawMain(); break;
                case Page.ConfirmTitle:
                    DrawConfirm("타이틀로", "타이틀로 돌아갈까요?",
                        IslandExit.IsHost ? "방장이 나가면 섬이 저장되고 모두 타이틀로 돌아가요." : "참가자는 나만 나가고 방은 그대로예요.",
                        "나가기");
                    break;
                case Page.ConfirmQuit:
                    DrawConfirm("게임 종료", "게임을 종료할까요?",
                        IslandExit.IsHost ? "방장이 종료하면 섬이 저장되고 모두의 게임이 끝나요." : "참가자가 종료하면 나만 나가고 방은 그대로예요.",
                        "종료");
                    break;
                case Page.Settings: settings.Draw(); break;
            }
        }

        void DrawMain()
        {
            if (items.Count == 0) BuildItems();
            float s = GameUi.Scale, w = Width * s, pad = Pad * s, bh = ButtonHeight * s, gap = ButtonGap * s;
            float h = pad + TitleHeight * s + items.Count * bh + (items.Count - 1) * gap + 12 * s + HintHeight * s + pad * .5f;
            var box = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h);
            GameUi.Panel(box);
            GameUi.Title(new Rect(box.x + pad, box.y + pad, w - pad * 2, TitleHeight * s - 8 * s), "메뉴");
            float y = box.y + pad + TitleHeight * s;
            for (int i = 0; i < items.Count; i++)
            {
                var r = new Rect(box.x + pad, y, w - pad * 2, bh);
                var item = items[i];
                bool enabled = item != Item.Title || IslandExit.CanLeave;
                if (item == Item.Save && saving) enabled = false;
                if (enabled && GameUi.Hover(r) && Event.current.type == EventType.Repaint) selected = i;
                if (GameUi.Button(r, Label(item), Kind(enabled && selected == i), enabled)) Press(i);
                y += bh + gap;
            }
            GameUi.KeyHint(new Rect(box.x, y - gap + 12 * s, w, HintHeight * s), "ESC", "닫기");
        }

        // 12-22 피드백: 선택지마다 색이 다르면 어수선해서 모두 같은 나무 판자로 두고, 지금 고른 것 하나만 주황으로 칠한다.
        static GameUi.ButtonKind Kind(bool chosen) => chosen ? GameUi.ButtonKind.Primary : GameUi.ButtonKind.Secondary;

        string Label(Item item) => item switch
        {
            Item.Continue => "계속하기",
            Item.Settings => "설정",
            Item.Save => saving ? "저장하는 중…" : "섬 저장",
            Item.Title => "타이틀로",
            _ => "게임 종료",
        };

        void DrawConfirm(string title, string question, string note, string confirm)
        {
            float s = GameUi.Scale, w = ConfirmWidth * s, pad = Pad * s, bh = ButtonHeight * s, gap = ButtonGap * s;
            float noteH = GameUi.TextHeight(note, 10, w - pad * 2);
            float h = pad + TitleHeight * s + 24 * s + noteH + 16 * s + bh + 10 * s + HintHeight * s + pad * .5f;
            var box = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h);
            GameUi.Panel(box);
            float y = box.y + pad;
            GameUi.Title(new Rect(box.x + pad, y, w - pad * 2, TitleHeight * s - 8 * s), title);
            y += TitleHeight * s;
            GameUi.Text(new Rect(box.x + pad, y, w - pad * 2, 22 * s), question, 13, GameUi.Paper, TextAnchor.MiddleCenter, true);
            y += 24 * s;
            GameUi.Text(new Rect(box.x + pad, y, w - pad * 2, noteH), note, 10, GameUi.Muted, TextAnchor.UpperCenter, false, true);
            y += noteH + 16 * s;
            float bw = (w - pad * 2 - gap) * .5f;
            var cancel = new Rect(box.x + pad, y, bw, bh);
            var ok = new Rect(box.x + pad + bw + gap, y, bw, bh);
            if (Event.current.type == EventType.Repaint)
            {
                if (GameUi.Hover(cancel)) selected = 0;
                else if (GameUi.Hover(ok)) selected = 1;
            }
            if (GameUi.Button(cancel, "취소", Kind(selected == 0))) Press(0);
            if (GameUi.Button(ok, confirm, Kind(selected == 1))) Press(1);
            GameUi.KeyHint(new Rect(box.x, y + bh + 10 * s, w, HintHeight * s), "ESC", "뒤로");
        }
    }
}
