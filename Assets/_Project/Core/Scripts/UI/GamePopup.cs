using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 인게임 팝업 두 가지(UI/UX 기획서 3장 "복귀 화면"):
    /// - 숏 팝업: 위쪽에 잠깐 떴다가 사라진다(<see cref="Short"/>).
    /// - 클로즈 팝업: 가운데에 뜨고 버튼을 눌러야 닫힌다(<see cref="Close"/>).
    /// 어느 기능이든 여기에 넣기만 하고, 그리는 것은 UI 기능이 한다(기능끼리 직접 참조하지 않으려고 Core에 둔다).
    /// </summary>
    public static class GamePopup
    {
        public sealed class Closing
        {
            public string Title;
            public string Body;
            public string Confirm;
            public string Cancel;
            public Action OnConfirm;
            public Action OnCancel;
            /// <summary>확인 버튼을 붉은 테두리로(되돌릴 수 없는 일).</summary>
            public bool Danger;
        }

        public sealed class Toast
        {
            public string Text;
            public float Until;
            public float Shown;
        }

        static readonly Queue<Closing> closings = new Queue<Closing>();
        static readonly List<Toast> toasts = new List<Toast>();

        /// <summary>지금 떠 있는 클로즈 팝업. 없으면 null.</summary>
        public static Closing Current => closings.Count > 0 ? closings.Peek() : null;

        /// <summary>클로즈 팝업이 떠 있음. Esc 메뉴는 이때 열리지 않고, Esc는 팝업을 먼저 닫는다.</summary>
        public static bool IsOpen => closings.Count > 0;

        public static IReadOnlyList<Toast> Toasts => toasts;

        /// <summary>위쪽에 잠깐 뜨는 안내. 같은 문구가 이미 떠 있으면 시간만 늘린다.</summary>
        public static void Short(string text, float seconds = 3f)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (var t in toasts)
                if (t.Text == text)
                {
                    t.Until = Time.unscaledTime + seconds;
                    return;
                }
            toasts.Add(new Toast { Text = text, Until = Time.unscaledTime + seconds, Shown = Time.unscaledTime });
            if (toasts.Count > 4) toasts.RemoveAt(0);
        }

        /// <summary>가운데 팝업. cancel이 null이면 버튼 하나(confirm)만 있다.</summary>
        public static void Close(string title, string body, string confirm = "확인", Action onConfirm = null, string cancel = null, Action onCancel = null, bool danger = false)
        {
            closings.Enqueue(new Closing { Title = title, Body = body, Confirm = confirm, Cancel = cancel, OnConfirm = onConfirm, OnCancel = onCancel, Danger = danger });
        }

        /// <summary>떠 있는 클로즈 팝업의 버튼을 누른다(confirm=false면 취소, 취소 버튼이 없으면 확인과 같음).</summary>
        public static void Answer(bool confirm)
        {
            if (closings.Count == 0) return;
            var popup = closings.Dequeue();
            if (confirm || popup.Cancel == null) popup.OnConfirm?.Invoke();
            else popup.OnCancel?.Invoke();
        }

        /// <summary>시간이 지난 숏 팝업을 지운다(그리는 쪽이 매 프레임 부름).</summary>
        public static void Expire()
        {
            for (int i = toasts.Count - 1; i >= 0; i--)
                if (Time.unscaledTime >= toasts[i].Until) toasts.RemoveAt(i);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            closings.Clear();
            toasts.Clear();
        }
    }
}
