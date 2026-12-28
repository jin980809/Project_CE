using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 선착장(대기실) Esc 메뉴. 인게임 Esc 메뉴(<see cref="PauseMenu"/>)와 모양·키가 같고 설정 창도 같은 것을 쓴다.
    /// [계속하기] [설정] [방 나가기] [게임 종료]. 준비·출발은 안내판, 옷은 옷걸이에서 하므로 여기에 두지 않는다.
    ///
    /// PauseMenu를 같이 쓰지 않는 이유: 그쪽은 섬의 저장·섬 나가기·다른 HUD 창과 묶여 있고, 방은 아웃게임이 관리한다.
    /// 방이 없을 때(<see cref="DockLobby.Room"/>이 null)는 아무것도 하지 않는다.
    /// </summary>
    public sealed class DockMenu : MonoBehaviour
    {
        const float Width = 220, Pad = 16, TitleHeight = 30, InfoHeight = 34, ButtonHeight = 32, ButtonGap = 8, HintHeight = 26;
        const float ConfirmWidth = 320;

        enum Page { Main, ConfirmLeave, ConfirmQuit, Settings }

        static readonly string[] Items = { "계속하기", "설정", "방 나가기", "게임 종료" };
        const int SettingsItem = 1, LeaveItem = 2, QuitItem = 3;

        Page page;
        int selected;
        bool shown, popupLastFrame;
        SettingsPanel settings;
        PopupHud popup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            // 선착장 씬은 숨겨 둔 채 여러 번 다시 불러오므로, 씬에 넣지 않고 하나를 계속 쓴다.
            var go = new GameObject("Dock Menu");
            DontDestroyOnLoad(go);
            go.AddComponent<DockMenu>();
        }

        private void Awake() => settings = new SettingsPanel(() => ShowMain(SettingsItem));

        private void Update()
        {
            var room = DockLobby.Room;
            TickPopup(room != null);
            bool open = room != null && room.PauseOpen;
            if (open != shown)
            {
                shown = open;
                // 열 때도, 출발·끊김으로 저절로 닫힐 때도 처음 화면으로 되돌린다.
                GameKeys.Capturing = false;
                ShowMain(0);
            }

            var keys = Keyboard.current;
            // 메뉴 위에 확인 팝업이 떠 있으면 키는 팝업 것이다(PopupHud가 처리).
            if (room == null || keys == null || GamePopup.IsOpen || popupLastFrame) return;
            if (!open)
            {
                if (!keys.escapeKey.wasPressedThisFrame) return;
                // 옷을 고르는 중이면 그 창만 닫는다.
                if (room.WardrobeOpen) room.CloseMenu();
                else if (DockLobby.WindowOpen) DockLobby.WindowOpen = false;
                else room.OpenMenu();
                return;
            }

            // 새 조작 키를 기다리는 중이면 Esc도 그쪽이 받는다(그만두기).
            if (page == Page.Settings && settings.Waiting)
            {
                settings.ReadKey(keys);
                return;
            }

            if (keys.escapeKey.wasPressedThisFrame)
            {
                switch (page)
                {
                    case Page.Main: room.CloseMenu(); break;
                    case Page.Settings: settings.RequestClose(); break;
                    // 확인 창에서는 한 단계만 뒤로.
                    default: ShowMain(page == Page.ConfirmQuit ? QuitItem : LeaveItem); break;
                }
                return;
            }

            if (page == Page.Settings) return;
            int count = page == Page.Main ? Items.Length : 2;
            if (keys.upArrowKey.wasPressedThisFrame || keys.leftArrowKey.wasPressedThisFrame) selected = (selected + count - 1) % count;
            if (keys.downArrowKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame) selected = (selected + 1) % count;
            if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
            {
                UiSound.Click();
                Press(selected);
            }
        }

        private void LateUpdate() => popupLastFrame = GamePopup.IsOpen;

        // 설정 창의 확인 팝업을 그릴 것. 섬에서는 SurvivalHud가 붙인 것이 있어, 방에 있는 동안만 둔다(둘이면 한 번 누른 키를 두 번 받는다).
        void TickPopup(bool inRoom)
        {
            if (inRoom == (popup != null)) return;
            if (inRoom)
            {
                popup = gameObject.AddComponent<PopupHud>();
                return;
            }

            // 팝업이 뜬 채 방이 닫히면 답할 화면이 없어지므로 취소로 닫는다.
            while (GamePopup.IsOpen) GamePopup.Answer(false);
            Destroy(popup);
            popup = null;
            PlayerFocus.CursorNeeded = false;
        }

        void ShowMain(int focus)
        {
            page = Page.Main;
            selected = focus;
        }

        void Press(int index)
        {
            var room = DockLobby.Room;
            if (room == null) return;
            switch (page)
            {
                case Page.Main:
                    switch (index)
                    {
                        case 0: room.CloseMenu(); break;
                        case SettingsItem:
                            page = Page.Settings;
                            settings.Open();
                            break;
                        // 실수로 Enter를 두 번 눌러도 나가지 않게 [취소]부터 고른다.
                        case LeaveItem:
                            page = Page.ConfirmLeave;
                            selected = 0;
                            break;
                        case QuitItem:
                            page = Page.ConfirmQuit;
                            selected = 0;
                            break;
                    }
                    return;
                case Page.ConfirmLeave:
                    if (index == 1) room.Leave();
                    else ShowMain(LeaveItem);
                    return;
                case Page.ConfirmQuit:
                    if (index == 1) room.Quit();
                    else ShowMain(QuitItem);
                    return;
            }
        }

        // ---- 그리기

        private void OnGUI()
        {
            var room = DockLobby.Room;
            if (!shown || room == null || !room.PauseOpen || GameUi.Covered) return;
            // 다른 HUD 위, 팝업(-20) 아래.
            GUI.depth = -10;
            GameUi.Backdrop(.45f);
            bool host = false;
            foreach (var person in room.People) host |= person.IsMe && person.IsHost;
            switch (page)
            {
                case Page.Main: DrawMain(room.Info); break;
                case Page.ConfirmLeave:
                    DrawConfirm("방 나가기", "방에서 나갈까요?",
                        host ? "방장이 나가면 방이 닫히고 모두 방 목록으로 돌아가요." : "참가자는 나만 나가고 방은 그대로예요.",
                        "나가기");
                    break;
                case Page.ConfirmQuit:
                    DrawConfirm("게임 종료", "게임을 종료할까요?",
                        host ? "방장이 종료하면 방이 닫혀요." : "참가자가 종료하면 나만 나가고 방은 그대로예요.",
                        "종료");
                    break;
                case Page.Settings: settings.Draw(); break;
            }
        }

        void DrawMain(string info)
        {
            float s = GameUi.Scale, w = Width * s, pad = Pad * s, bh = ButtonHeight * s, gap = ButtonGap * s;
            float h = pad + (TitleHeight + InfoHeight) * s + Items.Length * bh + (Items.Length - 1) * gap + 12 * s + HintHeight * s + pad * .5f;
            var box = new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h);
            GameUi.Panel(box);
            GameUi.Title(new Rect(box.x + pad, box.y + pad, w - pad * 2, TitleHeight * s - 8 * s), "메뉴");
            float y = box.y + pad + TitleHeight * s;
            GameUi.Text(new Rect(box.x + pad, y, w - pad * 2, (InfoHeight - 8) * s), info, 10, GameUi.Muted, TextAnchor.UpperCenter, false, true);
            y += InfoHeight * s;
            for (int i = 0; i < Items.Length; i++)
            {
                var r = new Rect(box.x + pad, y, w - pad * 2, bh);
                if (GameUi.Hover(r) && Event.current.type == EventType.Repaint) selected = i;
                if (GameUi.Button(r, Items[i], Kind(selected == i))) Press(i);
                y += bh + gap;
            }
            GameUi.KeyHint(new Rect(box.x, y - gap + 12 * s, w, HintHeight * s), "ESC", "닫기");
        }

        static GameUi.ButtonKind Kind(bool chosen) => chosen ? GameUi.ButtonKind.Primary : GameUi.ButtonKind.Secondary;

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
            else if (GameUi.Button(ok, confirm, Kind(selected == 1))) Press(1);
            GameUi.KeyHint(new Rect(box.x, y + bh + 10 * s, w, HintHeight * s), "ESC", "뒤로");
        }
    }
}
