using System;
using System.Collections.Generic;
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
            /// <summary>제목 아래 한 줄("동료 구조 대기", "업혀 가는 중" 등). <see cref="Dead"/>면 부활 버튼에 적을 말.</summary>
            public string State;
            /// <summary>남은 초. 0 이하면 숫자를 숨긴다.</summary>
            public float SecondsLeft;
            /// <summary>true면 남은 시간이 지나면 사망(멀티 구조 대기), false면 거점에서 깨어남(솔로).</summary>
            public bool Rescue;
            /// <summary>아래 작은 설명.</summary>
            public string Note;
            /// <summary>더 기다릴 구조가 없어 끝났음. 화면이 사망으로 바뀌고 부활 버튼(<see cref="Revive"/>)을 눌러야 되살아난다(12-22).</summary>
            public bool Dead;
            /// <summary>동료까지 모두 쓰러졌음.</summary>
            public bool Everyone;
            /// <summary>부활을 눌렀고 다른 사람을 기다리는 중. 버튼 대신 누른 사람 수(Ready/Total)를 보인다.</summary>
            public bool Asked;
            public int Ready, Total;
            /// <summary>쓰러진 때("2일차 밤"). 아래 넷은 사망 화면에만 쓴다(12-22).</summary>
            public string When;
            /// <summary>쓰러지던 순간 걸려 있던 상태이상.</summary>
            public SurvivalCondition Conditions;
            /// <summary>물에 빠져 쓰러졌음.</summary>
            public bool Drowned;
            /// <summary>부활하면 가방에서 사라질 물건과 개수. 모두 쓰러졌으면 아침 가방으로 돌아가므로 비어 있다.</summary>
            public IReadOnlyList<KeyValuePair<ResourceType, int>> Lost;
        }

        public static Func<Info> Source;

        /// <summary>부활 버튼을 눌렀을 때. 생존자 쪽이 붙인다.</summary>
        public static Action Revive;

        public static Info Current => Source != null ? Source() : default;

        /// <summary>내가 기절해 있음. 기절 화면만 남기려고 체력·퀵슬롯·지도 같은 HUD가 숨는다(12-22).</summary>
        public static bool Active => Current.Active;

        static int drawnFrame = -10;

        /// <summary>UI가 최근 프레임에 기절 상자를 그렸음. 그렇다면 생존자 쪽은 같은 글을 아래 안내 줄에 또 쓰지 않는다.</summary>
        public static bool Drawn => Time.frameCount - drawnFrame <= 2;

        /// <summary>UI가 기절 상자를 그릴 때마다 부른다.</summary>
        public static void MarkDrawn() => drawnFrame = Time.frameCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            Source = null;
            Revive = null;
            drawnFrame = -10;
        }
    }
}
