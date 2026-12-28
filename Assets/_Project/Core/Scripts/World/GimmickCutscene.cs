using System;
using Mirror;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 기믹 카메라 연출(12-16). 기믹에 처음 다가갈 때(도입: 기믹 오브젝트 → 연료통)와 기믹을 풀었을 때(해결: 나무가 쓰러짐,
    /// 둥지가 떨어짐, 늑대 굴 안) 카메라를 잠깐 가져가 보여 준다. 기믹 쪽(섬 생성)이 <see cref="Play"/>로 장면을 넘기고,
    /// 재생은 <see cref="GimmickCutscenePlayer"/>가 맡는다.
    /// 보는 동안 내 생존자를 보호한다: 혼자면 시간을 멈추고(timeScale 0), 멀티면 세상은 그대로 두고(방장이 멈추면 모두의 동물이 멈추므로)
    /// 나만 피해·출혈·허기를 받지 않는다(<see cref="Protecting"/>, 생존 기능이 본다). 조작은 사냥 입력이 막는다.
    /// 연출 중에도 보여 줄 움직임(쓰러지는 나무 등)은 <see cref="DeltaTime"/>으로 흐르게 한다.
    /// </summary>
    public static class GimmickCutscene
    {
        /// <summary>카메라 한 컷. Focus를 Distance(m) 떨어진 곳에서 Height(m) 위로 Seconds초 본다. 매 프레임 Focus를 다시 읽으므로 움직이는 것도 따라간다.</summary>
        public sealed class Shot
        {
            public Func<Vector3> Focus;
            public float Distance = 12f;
            public float Height = 5f;
            public float Seconds = 2.5f;
            /// <summary>한 컷 동안 Focus 둘레를 도는 각(°). 0이면 고정.</summary>
            public float Orbit = 12f;
            /// <summary>Focus를 보는 쪽(수평). null이면 내 생존자 쪽에서 본다.</summary>
            public Vector3? From;
            /// <summary>화면 아래 글(없으면 null).</summary>
            public string Caption;

            /// <summary>
            /// 컷이 끝날 때 볼 곳(null이면 Focus 그대로). 주면 컷 동안 Focus에서 여기로 시선을 천천히 옮긴다(구조물 → 연료통으로 좁혀 들어가기).
            /// </summary>
            public Func<Vector3> FocusEnd;

            /// <summary>컷이 끝날 때 거리·높이(m). 0 이하면 처음 값 그대로. 주면 컷 동안 다가간다.</summary>
            public float DistanceEnd, HeightEnd;

            /// <summary>
            /// 카메라 자리를 직접 줄 때(굴 입구를 따라 들어가기처럼 정해진 길). 주면 Distance·Height·From·Orbit 대신 이 자리에서 Focus를 본다.
            /// EyeEnd도 주면 컷 동안 Eye에서 EyeEnd로 곧게 옮긴다.
            /// </summary>
            public Func<Vector3> Eye, EyeEnd;
        }

        /// <summary>
        /// 연출이 비출 대상의 지금 자리(다른 기능이 채움). 예: "wolfden.boss" = 늑대 굴 우두머리(사냥 기능). 없으면 null.
        /// </summary>
        public static Func<string, Vector3?> Subject;

        public static Vector3? SubjectAt(string key) => Subject?.Invoke(key);

        /// <summary>연출이 화면을 가져가 있는 동안 true.</summary>
        public static bool Playing { get; internal set; }

        /// <summary>엔딩 화면이 떠 있는 동안 true(탈출 기능이 적음).</summary>
        public static bool EndingShown { get; set; }

        /// <summary>내 생존자가 보호받는 중(피해·출혈·허기를 받지 않음).</summary>
        public static bool Protecting => Playing || EndingShown;

        /// <summary>지금 연출이 시간을 멈췄는지(혼자 할 때).</summary>
        public static bool Frozen { get; internal set; }

        /// <summary>연출에서 보여 줄 움직임의 한 프레임 시간. 시간을 멈춘 동안에도 흐른다.</summary>
        public static float DeltaTime => Frozen ? Time.unscaledDeltaTime : Time.deltaTime;

        /// <summary>다른 사람과 함께 하는 중인지(방장이고 참가자가 있음, 또는 참가자). 혼자(방장 혼자 포함)면 false.</summary>
        public static bool Online =>
            NetworkServer.active ? NetworkServer.connections.Count > 1 : NetworkClient.active;

        /// <summary>내 생존자 자리(없으면 null).</summary>
        public static Vector3? PlayerPosition => InteractFacing.Body != null ? InteractFacing.Body.position : (Vector3?)null;

        /// <summary>장면들을 차례로 보여 준다. 다른 연출이 돌고 있으면 그 뒤에 이어서. skippable이면 Space로 건너뛸 수 있다.</summary>
        public static void Play(bool skippable, params Shot[] shots)
        {
            if (shots == null || shots.Length == 0 || !Application.isPlaying) return;
            GimmickCutscenePlayer.Ensure().Enqueue(shots, skippable);
        }

        /// <summary>이 월드(시드)에서 이 PC가 도입 연출 key를 이미 봤는지.</summary>
        /// <remarks>월드 없이 섬 씬을 바로 켠 테스트(시드 0)는 모든 섬이 같은 키를 써서 한 번 본 연출이 어느 섬에서도 다시 나오지 않았다(12-17).
        /// 그때는 이번 플레이 동안만 기억한다.</remarks>
        /// <summary>기믹 도입 연출이 막 시작된다(구조물 key: bigtree·ramrock·wolfden). 다른 기능이 연출에 맞춰 움직일 때 쓴다(늑대 굴 우두머리가 걸어 나옴, 12-17).</summary>
        public static event Action<string> IntroStarted;

        public static void RaiseIntro(string key) => IntroStarted?.Invoke(key);

        public static bool SeenIntro(string key) =>
            WorldLaunch.HasWorld ? PlayerPrefs.GetInt(IntroKey(key), 0) != 0 : SeenThisPlay.Contains(key);

        public static void MarkIntro(string key)
        {
            if (!WorldLaunch.HasWorld)
            {
                SeenThisPlay.Add(key);
                return;
            }
            PlayerPrefs.SetInt(IntroKey(key), 1);
            PlayerPrefs.Save();
        }

        static readonly System.Collections.Generic.HashSet<string> SeenThisPlay = new System.Collections.Generic.HashSet<string>();

        // 도메인 리로드를 끈 에디터에서도 이전 플레이에서 본 것이 남지 않게.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSeen() => SeenThisPlay.Clear();

        static string IntroKey(string key) => "gimmick.intro." + WorldLaunch.Seed + "." + key;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Playing = false;
            Frozen = false;
        }
    }
}
