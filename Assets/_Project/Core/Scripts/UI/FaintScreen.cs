using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 기절 화면(UI 시안 22 "기절 · 동료 구조 대기 · 42초")에 보여 줄 내용.
    /// 기절을 아는 쪽(생존자)이 <see cref="Source"/>를 붙이고, UI 기능이 매 프레임 읽어 가운데 상자로 그린다.
    /// </summary>
    public static class FaintScreen
    {
        public struct Info
        {
            /// <summary>기절해 있음. false면 그리지 않는다.</summary>
            public bool Active;
            /// <summary>제목 아래 한 줄("동료 구조 대기", "업혀 가는 중" 등).</summary>
            public string State;
            /// <summary>남은 초. 0 이하면 숫자를 숨긴다.</summary>
            public float SecondsLeft;
            /// <summary>true면 남은 시간이 지나면 사망(멀티 구조 대기), false면 거점에서 깨어남(솔로).</summary>
            public bool Rescue;
            /// <summary>상자 아래 작은 설명.</summary>
            public string Note;
        }

        public static Func<Info> Source;

        public static Info Current => Source != null ? Source() : default;

        static int drawnFrame = -10;

        /// <summary>UI가 최근 프레임에 기절 상자를 그렸음. 그렇다면 생존자 쪽은 같은 글을 아래 안내 줄에 또 쓰지 않는다.</summary>
        public static bool Drawn => Time.frameCount - drawnFrame <= 2;

        /// <summary>UI가 기절 상자를 그릴 때마다 부른다.</summary>
        public static void MarkDrawn() => drawnFrame = Time.frameCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            Source = null;
            drawnFrame = -10;
        }
    }
}
