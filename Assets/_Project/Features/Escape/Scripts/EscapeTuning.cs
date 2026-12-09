using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 연료·기장 수치와 기장 대사. 탈출 목표(60L)·최대(100L)는 기획 시트(GlobalConfig)에서 읽고,
    /// 시트에 없는 값(통 하나의 양, 거리, 대사)만 여기에 둔다(12-08 수치표 규칙).
    /// 기획이 바꾸려면 메뉴 Create > ProjectCE > Escape > Escape Tuning으로 에셋을 만들어
    /// Assets/_Project/Features/Escape/Resources/Escape/EscapeTuning.asset에 두면 된다. 없으면 아래 기본값을 쓴다.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectCE/Escape/Escape Tuning", fileName = "EscapeTuning")]
    public sealed class EscapeTuning : ScriptableObject
    {
        private const string ResourcePath = "Escape/EscapeTuning";

        [Header("연료통 (시트에 없는 값)")]
        [Tooltip("금 간 통(시작 위치, 작은 섬) 하나에 든 연료(L).")]
        [Min(0)] public float SmallCanLiters = .5f;
        [Tooltip("보통 통(동굴, 돌산 위, 큰 나무) 하나에 든 연료(L).")]
        [Min(0)] public float CanLiters = 1.5f;
        [Tooltip("연료통을 들 수 있는 거리(m, 수평).")]
        [Min(.3f)] public float PickupRange = 1.4f;
        [Tooltip("기장과 이야기할 수 있는 거리(m, 수평).")]
        [Min(.5f)] public float CaptainRange = 2.6f;

        [Header("기장")]
        [Tooltip("기장 키를 내 생존자 키의 몇 배로 맞출지(1 = 같은 키). 생존자를 못 찾으면 CaptainHeight(m)를 쓴다.")]
        [Min(.1f)] public float CaptainHeightScale = 1f;
        [Tooltip("생존자 키를 못 잴 때 기장 키(m).")]
        [Min(.3f)] public float CaptainHeight = 1.8f;

        [Header("시트 값이 비어 있을 때")]
        [Min(0)] public float FallbackGoal = 60f;
        [Min(0)] public float FallbackMax = 100f;

        [Header("말풍선")]
        [Min(.5f)] public float BubbleSeconds = 4f;
        [Tooltip("말풍선이 보이는 최대 거리(m).")]
        [Min(1f)] public float BubbleDistance = 40f;

        [Header("기장 대사  {0} 넣은 양, {1} 지금 합계, {2} 탈출 목표, {3} 남은 양, {4} 목표 대비 %")]
        [TextArea] public string PourLine = "좋아, {0}L 넣었어. 지금 {1}L야. 뜨려면 {2}L는 있어야 해.";
        [TextArea] public string PourReadyLine = "{1}L! 이제 뜰 수 있겠어!";
        [TextArea] public string StatusLine = "지금 연료는 {1}L야. {3}L만 더 모아 줘.";
        [TextArea] public string StatusEmptyLine = "아직 연료가 한 방울도 없어. 연료통을 찾아 줘.";
        [TextArea] public string StatusReadyLine = "{1}L 있어. 이제 언제든 뜰 수 있어.";
        [TextArea] public string FullLine = "탱크가 꽉 찼어. 더는 못 넣어.";

        /// <summary>탈출에 필요한 연료(L). 시트 EscapeSuccessFuel(6000 = 60L).</summary>
        public float Goal => Tables.Config.EscapeSuccessFuel is int v ? v / 100f : FallbackGoal;

        /// <summary>최대 급유량(L). 시트 FuelMax(10000 = 100L).</summary>
        public float Max => Tables.Config.FuelMax is int v ? v / 100f : FallbackMax;

        private static EscapeTuning _current;

        public static EscapeTuning Current
        {
            get
            {
                if (_current == null)
                {
                    _current = Resources.Load<EscapeTuning>(ResourcePath);
                    if (_current == null) _current = CreateInstance<EscapeTuning>();
                }
                return _current;
            }
        }

        /// <summary>대사 틀에 숫자를 넣는다. 0.5L 단위라 소수 한 자리까지만 보인다.</summary>
        public string Format(string line, float added, float liters)
        {
            float goal = Goal;
            float left = Mathf.Max(0f, goal - liters);
            float percent = goal > 0f ? Mathf.Min(100f, liters / goal * 100f) : 100f;
            return string.Format(line, L(added), L(liters), L(goal), L(left), Mathf.FloorToInt(percent));
        }

        private static string L(float liters) => liters.ToString("0.#");
    }
}
