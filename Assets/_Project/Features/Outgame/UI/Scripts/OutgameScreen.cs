using System;
using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 아웃게임 화면 하나(로그인, 메인화면, 방 목록 …)의 공통 틀. <see cref="OutgameView"/>가 지금 단계에 맞는 화면 하나만 켠다.
    ///
    /// 규칙(개발용 화면과 같음):
    /// - 그릴 내용은 <see cref="OutgameFlow"/>와 각 Step의 값만 읽는다.
    /// - 버튼은 Step 메서드를 부르기만 한다. 단계 순서·서버 호출은 화면에 넣지 않는다.
    /// 와이어프레임이 나오면 배치·꾸밈(빌더, 프리팹)만 바꾸고 이 코드는 거의 그대로 쓴다.
    /// </summary>
    public abstract class OutgameScreen : MonoBehaviour
    {
        protected OutgameFlow Flow { get; private set; }

        /// <summary>이 화면이 보이는 단계. 여러 단계에 쓰이면 <see cref="Shows"/>를 고친다.</summary>
        public abstract OutgameStep Step { get; }

        public virtual bool Shows(OutgameStep step) => step == Step;

        /// <summary>이 실패 코드를 화면 안에서 직접 보여 주는지(예: 닉네임 "이미 사용 중", 방 비밀번호 팝업). true면 아래 알림 줄은 띄우지 않는다.</summary>
        public virtual bool HandlesError(string code) => false;

        internal void Bind(OutgameFlow flow)
        {
            Flow = flow;
            OnBind();
        }

        /// <summary>버튼 연결 등 한 번만 할 일.</summary>
        protected abstract void OnBind();

        /// <summary>이 화면으로 들어올 때마다(입력칸 비우기 등).</summary>
        public virtual void OnShow()
        {
        }

        /// <summary>Esc를 눌렀을 때: 열린 창을 닫거나 앞 화면으로. 돌아갈 곳이 없는 화면은 그대로 둔다.</summary>
        public virtual void OnEscape()
        {
        }

        /// <summary>흐름이 바뀔 때마다 다시 그린다. 입력칸 내용은 건드리지 않는다.</summary>
        public abstract void Refresh();

        protected static void Click(Button button, Action action)
        {
            if (button != null)
            {
                button.onClick.AddListener(() => action());
            }
        }

        protected static void SetText(Text label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }

        protected static void SetButtonText(Button button, string text)
        {
            var label = button != null ? button.GetComponentInChildren<Text>(true) : null;
            if (label != null)
            {
                label.text = text;
            }
        }

        protected static void SetActive(Component target, bool active)
        {
            if (target != null && target.gameObject.activeSelf != active)
            {
                target.gameObject.SetActive(active);
            }
        }

        protected static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
            {
                target.SetActive(active);
            }
        }

        /// <summary>닉네임 칸에 최대 길이(한글 8자, 영문 16자)를 넘겨 쓰지 못하게 한다. 글자 수 제한(characterLimit)은 한글과 영문을 똑같이 세어 따로 자른다.</summary>
        protected static void LimitNickname(InputField field)
        {
            var cut = NicknameRules.Cut(field.text);
            if (cut.Length != field.text.Length)
            {
                field.SetTextWithoutNotify(cut);
            }
        }

        protected static string Value(InputField field) => field != null ? field.text : "";

        /// <summary>목록을 템플릿 복제로 다시 채운다. 템플릿은 꺼 둔 채로 남긴다.</summary>
        protected static void Rebuild<T>(RectTransform list, T template, int count, Action<T, int> fill) where T : Component
        {
            if (list == null || template == null)
            {
                return;
            }

            for (var i = list.childCount - 1; i >= 0; i--)
            {
                var child = list.GetChild(i);
                if (child != template.transform)
                {
                    Destroy(child.gameObject);
                }
            }

            for (var i = 0; i < count; i++)
            {
                var row = Instantiate(template, list);
                row.gameObject.SetActive(true);
                fill(row, i);
            }
        }
    }
}
