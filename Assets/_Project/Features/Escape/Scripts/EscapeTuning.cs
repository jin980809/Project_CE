using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 연료·기장·엔딩 수치와 기장 대사. 탈출·수리에 필요한 통 개수는 기획 시트(GlobalConfig)를 먼저 보고, 나머지는 여기에 둔다.
    /// 통 하나의 양은 시트(FuelCan…)에서 읽었지만, 통 개수로 판정하게 되어 기획이 그 키를 지우기로 해서 더 읽지 않는다(12-22).
    /// 기획이 바꾸려면 메뉴 Create > ProjectCE > Escape > Escape Tuning으로 에셋을 만들어
    /// Assets/_Project/Features/Escape/Resources/Escape/EscapeTuning.asset에 두면 된다. 없으면 아래 기본값을 쓴다.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectCE/Escape/Escape Tuning", fileName = "EscapeTuning")]
    public sealed class EscapeTuning : ScriptableObject
    {
        private const string ResourcePath = "Escape/EscapeTuning";

        [Header("연료통 양 (L02 기준 섬 배치, 시트에 없는 값)")]
        [Tooltip("시작 안전 위치의 첫 연료통(L).")]
        [Min(0)] public float StartCanLiters = 1f;
        [Tooltip("해안·작은 섬의 미량 연료통 하나(L). 섬에 3개.")]
        [Min(0)] public float TraceCanLiters = 1f;
        [Tooltip("큰 나무 꼭대기 연료통(L).")]
        [Min(0)] public float BigTreeCanLiters = 6f;
        [Tooltip("동굴 연료통(L). 동굴 안은 다음 범위라 지금 섬에는 이 통이 없다.")]
        [Min(0)] public float CaveCanLiters = 8f;
        [Tooltip("멧돼지 서식지 연료통(L).")]
        [Min(0)] public float BoarHabitatCanLiters = 16f;
        [Tooltip("늑대 서식지 연료통(L).")]
        [Min(0)] public float WolfHabitatCanLiters = 16f;
        [Tooltip("절벽 고원 연료통(L).")]
        [Min(0)] public float CliffPlateauCanLiters = 16f;

        [Header("연료통·기장 거리")]
        [Tooltip("연료통을 들 수 있는 거리(m, 수평).")]
        [Min(.3f)] public float PickupRange = 1.4f;
        [Tooltip("기장과 이야기할 수 있는 거리(m, 수평).")]
        [Min(.5f)] public float CaptainRange = 2.6f;

        [Header("엔딩 (12-10 임시 엔딩: 리터 대신 넣은 통 개수로 판정)")]
        // 12-22 기획: 프로토타입은 3개면 탈출 실패, 4개면 성공.
        [Tooltip("시트 EscapeCanCount가 비었을 때만 쓴다. 탈출에 성공하려면 기장에게 넣어야 하는 연료통 개수. 첫 통과 기믹 통만 세고, 해안·작은 섬의 미량 통은 세지 않는다.")]
        [Min(1)] public int FallbackRequiredCans = 4;
        [Tooltip("이 개수를 넣으면 기장이 부러진 날개로 가서 고치기 시작한다(비행기: 고치는 중 모델).")]
        [Min(1)] public int RepairStartCans = 1;
        [Tooltip("시트 RepairCanCount가 비었을 때만 쓴다. 이 개수를 넣으면 수리가 끝난다(비행기: 고친 모델). 이때부터 방장이 기장에게 '떠난다'를 고를 수 있다.")]
        [Min(1)] public int FallbackRepairedCans = 2;
        [Tooltip("기장이 걷는 속도(m/s).")]
        [Min(.2f)] public float CaptainWalkSpeed = 1.4f;
        [Tooltip("기장이 날개를 고치러 물에 들어가는 최대 깊이(m).")]
        [Min(0)] public float CaptainMaxWadeDepth = .8f;
        [Tooltip("화면이 어두워지는/밝아지는 시간(초).")]
        [Min(.1f)] public float FadeSeconds = 1.5f;
        [Tooltip("검은 화면에 결과 문구를 보여 주는 시간(초).")]
        [Min(.5f)] public float ResultSeconds = 3f;
        [TextArea] public string EscapeSuccessText = "탈출에 성공했다!";
        [TextArea] public string EscapeFailText = "연료가 모자라 탈출에 실패했다…\n섬으로 돌아왔다.";

        [Header("기장")]
        [Tooltip("기장 키를 내 생존자 키의 몇 배로 맞출지(1 = 같은 키). 생존자를 못 찾으면 CaptainHeight(m)를 쓴다.")]
        [Min(.1f)] public float CaptainHeightScale = 1f;
        [Tooltip("생존자 키를 못 잴 때 기장 키(m).")]
        [Min(.3f)] public float CaptainHeight = 1.8f;

        [Header("시트 값이 비어 있을 때")]
        [Min(0)] public float FallbackMax = 100f;

        [Header("말풍선")]
        [Min(.5f)] public float BubbleSeconds = 4f;
        [Tooltip("말풍선이 보이는 최대 거리(m).")]
        [Min(1f)] public float BubbleDistance = 40f;

        [Header("기장 대사  {0} 넣은 통 개수, {1} 필요한 통 개수, {2} 남은 통 개수")]
        [TextArea] public string PourLine = "좋아, 연료통 {0}개째야. 뜨려면 {1}개는 있어야 해.";
        [TextArea] public string TraceLine = "고마워. 그런데 거의 빈 통이라 개수에는 못 넣겠어. ({0}/{1})";
        [TextArea] public string RepairStartLine = "고마워! 연료가 왔으니 부러진 날개부터 고쳐 볼게. ({0}/{1})";
        [TextArea] public string RepairedLine = "날개 수리 끝! 연료통 {2}개만 더 있으면 안전하게 뜰 수 있어. ({0}/{1})";
        [TextArea] public string PourReadyLine = "연료통 {0}개! 이제 뜰 수 있겠어!";
        [TextArea] public string StatusLine = "지금 연료통 {0}개야. {2}개만 더 모아 줘.";
        [TextArea] public string StatusEmptyLine = "아직 연료가 한 방울도 없어. 연료통을 찾아 줘.";
        [TextArea] public string StatusRepairingLine = "날개를 고치는 중이야. 연료통은 계속 가져다줘. ({0}/{1})";
        [TextArea] public string StatusReadyLine = "연료통 {0}개 있어. 이제 언제든 뜰 수 있어.";
        [TextArea] public string StatusWaitHostLine = "비행기는 고쳤어. 떠날지는 방장이 정해 줘. ({0}/{1})";
        [TextArea] public string FullLine = "탱크가 꽉 찼어. 더는 못 넣어.";

        /// <summary>구조물에 놓인 통 하나에 든 연료(L). L01 6장 합계: 6 + 16 + 16 + 16 + 1×3 = 57L(동굴 통은 다음 범위).</summary>
        public float LitersFor(FuelSite site) => site switch
        {
            FuelSite.Start => StartCanLiters,
            FuelSite.Trace => TraceCanLiters,
            FuelSite.BigTree => BigTreeCanLiters,
            FuelSite.Cave => CaveCanLiters,
            FuelSite.BoarHabitat => BoarHabitatCanLiters,
            FuelSite.WolfHabitat => WolfHabitatCanLiters,
            FuelSite.CliffPlateau => CliffPlateauCanLiters,
            _ => StartCanLiters,
        };

        /// <summary>탈출에 성공하는 통 개수(시트 GlobalConfig 1028, 첫 통 포함).</summary>
        public int RequiredCans => Count(Tables.Config.EscapeCanCount, FallbackRequiredCans);

        /// <summary>비행기 수리가 끝나는 통 개수(시트 GlobalConfig 1077).</summary>
        public int RepairedCans => Count(Tables.Config.RepairCanCount, FallbackRepairedCans);

        private static int Count(int? sheet, int fallback) => sheet is int count && count > 0 ? count : fallback;

        /// <summary>최대 급유량(L). 시트의 FuelMax가 없어져서(12/16, 통 개수 기준으로 바뀜) 여기 값을 쓴다.</summary>
        public float Max => FallbackMax;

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

        /// <summary>대사 틀에 넣은 통 개수를 넣는다.</summary>
        public string Format(string line, int cans)
        {
            int left = Mathf.Max(0, RequiredCans - cans);
            return string.Format(line, cans, RequiredCans, left);
        }
    }
}
