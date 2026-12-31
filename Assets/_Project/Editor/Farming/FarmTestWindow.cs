using ProjectCE.Core;
using ProjectCE.Features.Farming;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.Farming
{
    /// <summary>
    /// Play 중에 농사·목축을 기다리지 않고 보는 테스트 창(12-29). 밭·동물·시간은 방장 PC(또는 혼자)에서만 바꾼다.
    /// 아이템은 참가자도 받을 수 있다(가방은 내 PC에 있음).
    /// </summary>
    public sealed class FarmTestWindow : EditorWindow
    {
        private static readonly (ResourceType Type, int Amount)[] FarmSet =
        {
            (ResourceType.Hoe, 1), (ResourceType.CarrotSeed, 10), (ResourceType.TomatoSeed, 10), (ResourceType.PotatoSeed, 10),
        };

        private static readonly (ResourceType Type, int Amount)[] WaterSet = { (ResourceType.BottlePondWater, 3), (ResourceType.BottlePureWater, 3) };

        private static readonly (ResourceType Type, int Amount)[] YardSet =
        {
            (ResourceType.Lasso, 1), (ResourceType.TroughKit, 1), (ResourceType.Carrot, 10),
        };

        // 4m×4m 우리 하나에 넉넉한 만큼.
        private static readonly (ResourceType Type, int Amount)[] FenceSet =
        {
            (ResourceType.FencePostKit, 12), (ResourceType.FencePanelKit, 12), (ResourceType.DoorKit, 1), (ResourceType.StoneAxe, 1),
        };

        private static readonly ResourceType[] Animals = { ResourceType.CaughtRabbit, ResourceType.CaughtChicken, ResourceType.CaughtDeer };

        // 우리 판정은 땅을 훑어 보는 일이라 다시 그릴 때마다 하지 않는다(초).
        private const double StateEvery = 1;
        private const float TillAhead = 3f;

        private PlayerInventory _bag;
        private IslandField _field;
        private Vector2 _scroll;
        private int _side = 3;
        private string _message, _state;
        private double _nextState;

        [MenuItem("ProjectCE/Test/농사·목축")]
        private static void Open() => GetWindow<FarmTestWindow>("농사·목축");

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            if (Application.isPlaying)
            {
                if (_bag == null) _bag = FindFirstObjectByType<PlayerInventory>();
                if (_field == null) _field = FindFirstObjectByType<IslandField>();
            }
            if (!Application.isPlaying || _bag == null || _field == null)
            {
                _message = _state = null;
                EditorGUILayout.HelpBox("Play를 눌러 섬이 열리면 쓸 수 있습니다.", MessageType.Info);
                return;
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawState();
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, MessageType.None);

            Title("아이템 받기");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("괭이·씨앗")) Give(FarmSet);
                if (GUILayout.Button("연못물·정제수")) Give(WaterSet);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("올가미·먹이통·당근")) Give(YardSet);
                if (GUILayout.Button("목책·문")) Give(FenceSet);
            }
            using (new EditorGUILayout.HorizontalScope())
                foreach (var animal in Animals)
                    if (GUILayout.Button(ResourceTypeNames.Korean(animal) + " ×2")) Give(new[] { (animal, 2) });

            using (new EditorGUI.DisabledScope(!FarmField.IsHost))
            {
                DrawFarm();
                DrawAnimals();
                Title("시간");
                if (GUILayout.Button("하루 넘기기 (같은 시각, 다음 날)")) SkipDay();
            }
            if (!FarmField.IsHost) EditorGUILayout.HelpBox("친구 방에 들어간 참가자 PC에서는 아이템 받기만 됩니다. 나머지는 방장 PC에서 하세요.", MessageType.Info);
            EditorGUILayout.EndScrollView();
        }

        private void DrawState()
        {
            if (_state == null || EditorApplication.timeSinceStartup >= _nextState)
            {
                _nextState = EditorApplication.timeSinceStartup + StateEvery;
                _field.DebugLivestockState(out int adults, out int babies, out bool penned, out float area, out int inside);
                _state = $"{WorldClock.Day}일째  ·  밭 {FarmField.Count(FarmKind.Plot)}/{FarmField.MaxPlots}  ·  들작물 {FarmField.Count(FarmKind.WildCrop)}"
                    + $"  ·  먹이통 {FarmField.Count(FarmKind.Trough)}/{FarmField.MaxTroughs}"
                    + $"\n가축 {adults + babies}/{Livestock.PerIsland} (새끼 {babies})"
                    + (penned ? $"\n내가 선 곳: 막힌 우리 (약 {area:0}㎡, 가축 {inside}/{Livestock.PerPen})" : "\n내가 선 곳: 막히지 않음 (틈이 있거나 너무 넓음)");
            }
            EditorGUILayout.HelpBox(_state, MessageType.None);
        }

        private void DrawFarm()
        {
            Title("밭");
            using (new EditorGUILayout.HorizontalScope())
            {
                _side = EditorGUILayout.IntSlider("한 변(칸)", _side, 1, 5);
                if (GUILayout.Button("앞에 밭 만들기", GUILayout.Width(110)))
                {
                    var body = _bag.transform;
                    int made = FarmField.DebugTill(body.position + body.forward * (TillAhead + _side * .5f), _side, out var problem);
                    _message = $"밭 {made}칸을 만들었습니다." + (problem != null ? " 못 만든 칸: " + problem : "");
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("빈 밭에 심기")) _message = FarmField.DebugPlant() + "칸에 심었습니다.";
                if (GUILayout.Button("연못물 주기")) _message = FarmField.DebugWater(false) + "칸에 물을 주었습니다.";
                if (GUILayout.Button("정제수 주기")) _message = FarmField.DebugWater(true) + "칸에 정제수를 주었습니다.";
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("바로 다 자라게")) _message = FarmField.DebugRipen() + "칸이 다 자랐습니다.";
                if (GUILayout.Button("밭 모두 치우기")) _message = FarmField.DebugClearPlots() + "칸을 치웠습니다.";
            }
        }

        private void DrawAnimals()
        {
            Title("동물");
            if (GUILayout.Button("작물 먹으러 오게")) Lure();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("바로 새끼 낳기"))
                {
                    int born = _field.DebugBirth();
                    _message = born > 0 ? born + "마리가 태어났습니다."
                        : "태어난 새끼가 없습니다. 막힌 우리에 같은 종류의 다 자란 가축이 둘 있어야 하고, 마릿수가 차면 낳지 않습니다.";
                }
                if (GUILayout.Button("새끼 다 자라게"))
                {
                    _field.DebugGrowBabies();
                    _message = "새끼가 다 자랐습니다.";
                }
                if (GUILayout.Button("가축 모두 치우기")) _message = _field.DebugClearLivestock() + "마리를 치웠습니다.";
            }
            EditorGUILayout.LabelField("야생 동물이 근처에 없으면 Test > 동물 소환에서 먼저 부르세요.", EditorStyles.miniLabel);
        }

        private void Lure()
        {
            int sent = _field.DebugLure();
            _message = sent > 0 ? sent + "마리가 나섰습니다. 가까이 있으면 놀라 달아나니 떨어져서 보세요."
                : "나선 동물이 없습니다. 조금 자란 작물과 80m 안의 사슴·토끼·닭이 있어야 하고, 막힌 우리 안의 작물은 알아채지 못합니다.";
        }

        // 시각은 그대로 두고 날짜만 넘긴다. 자라기·먹이·번식이 실제와 같은 계산으로 하루치 흐른다.
        private void SkipDay()
        {
            WorldClock.Day++;
            _state = null;
            _message = WorldClock.Day + "일째로 넘겼습니다. 밭의 물은 하루치라 다시 줘야 계속 자랍니다.";
        }

        private static void Title(string text)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
        }

        private void Give((ResourceType Type, int Amount)[] items)
        {
            _message = "가방에 넣었습니다.";
            foreach (var (type, amount) in items)
                if (_bag.Add(type, amount) < amount) _message = "가방이 가득 차서 다 넣지 못했습니다.";
        }
    }
}
