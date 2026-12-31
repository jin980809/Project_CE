using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 정제기(시설, 12-10 사용자 요청). 정제기 아이템(DistillKit)을 들고 놓으면 세워진다.
    /// 12-31 사용자: 전용 창 없이 물을 들고 E로 위 항아리에 붓는다 → 60초 동안 아래 그릇에 뚝뚝 떨어진다 → 빈 그릇을 들고 E로 옮겨 담는다.
    /// 규칙은 ProcessStation.Still.cs, E는 DistillerUse, 물이 줄고 차는 모습은 DistillerWaterView.
    /// 불은 필요 없다(가마 안에 불씨가 있는 모양). 건설 모드 철거(X)로 치우면 소금은 바닥에 쏟고(물은 없어짐) 장치를 만들 때 든 재료를 돌려받는다.
    /// 모델(water_purifier)이 없으면 기본 도형(가마·솥·관·받침 그릇)으로 만든다.
    /// </summary>
    public class Distiller : MonoBehaviour, IDemolishable
    {
        // 물 1잔을 증류하는 시간은 시트 GlobalConfig DistillTime(초 x100).
        public static float DistillSeconds => (Tables.Config.DistillTime ?? 6000) / 100f;
        // 12-31 사용자: 모델을 키운다. 아래 모양 수치는 모두 키우기 전 값이고 이 배율을 곱한다.
        public const float Scale = 1.4f;
        public static readonly Vector3 Size = new Vector3(.9f, .9f, .7f) * Scale;
        private const float PersonGap = .3f;
        private static readonly ResourceCost[] Refund = { new ResourceCost(ResourceType.DistillKit, 1) };
        private static readonly Color Clay = new Color(.55f, .36f, .26f);
        private static readonly Color Pot = new Color(.35f, .33f, .3f);
        private static readonly Color Pipe = new Color(.62f, .5f, .32f);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;

        public ProcessStation Station { get; private set; }

        private static readonly List<Distiller> Placed = new List<Distiller>();

        /// <summary>섬에 놓인 정제기 전부(동기화·저장).</summary>
        public static IReadOnlyList<Distiller> All => Placed;

        /// <summary>동기화 번호(모든 PC에서 같음). 0 = 아직 없음. 칸 동기화도 같은 번호를 쓴다.</summary>
        public long NetId
        {
            get => Station != null ? Station.NetId : 0;
            set { if (Station != null) Station.NetId = value; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry() => Placed.Clear();

        private void OnEnable() => Placed.Add(this);
        private void OnDisable() => Placed.Remove(this);

        /// <summary>다른 PC가 철거했거나 저장본으로 맞출 때: 쏟지도 돌려주지도 않고 없앤다.</summary>
        public void RemoveSilently()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterBuilder() => Facilities.Register(FacilityKind.Distiller, new Builder());

        private sealed class Builder : IFacilityBuilder
        {
            public string Name => "정제기";
            public GameObject BuildGhost() => Distiller.BuildGhost();
            public void SetGhostColor(GameObject ghost, Color color) => Workbench.SetGhostColor(ghost, color);
            public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason) =>
                Distiller.CheckSpot(at, rotation, person, out floor, out reason);
            public void Build(Vector3 position, Quaternion rotation) => Distiller.Build(position, rotation);
        }

        public string DisplayName => "정제기";
        public Vector3 Position => transform.position;

        public float DistanceTo(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position);
            if (Mathf.Abs(local.y) >= 2.5f) return float.MaxValue;
            return EdgeGap(local);
        }

        private static float EdgeGap(Vector3 local) =>
            new Vector2(Mathf.Max(0, Mathf.Abs(local.x) - Size.x * .5f), Mathf.Max(0, Mathf.Abs(local.z) - Size.z * .5f)).magnitude;

        /// <summary>at 근처 바닥에 놓을 수 있는지(보관 상자와 같은 규칙).</summary>
        public static bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            reason = null;
            int mask = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            // 1.5m 위에서 쏜다: 집 안에서 놓을 때 지붕에 먼저 걸리지 않게(작업대와 같음).
            if (!Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4.5f, mask, QueryTriggerInteraction.Ignore))
            {
                reason = "놓을 바닥이 없어요";
                return false;
            }
            floor = hit.point;
            if (hit.normal.y < .85f)
            {
                reason = "평평한 곳에 놓아야 해요";
                return false;
            }
            if (Mathf.Abs(floor.y - person.position.y) > .6f)
            {
                reason = "서 있는 곳과 높이가 비슷한 곳에 놓아야 해요";
                return false;
            }
            var local = Quaternion.Inverse(rotation) * (person.position - floor);
            if (EdgeGap(local) < PersonGap)
            {
                reason = "몸과 겹치지 않게 조금 떨어진 곳에 놓아야 해요";
                return false;
            }
            var center = floor + Vector3.up * (Size.y * .5f + .08f);
            var half = Size * .5f - new Vector3(.02f, .06f, .02f);
            foreach (var c in Physics.OverlapBox(center, half, rotation, mask & ~(1 << WorldLayers.Ground), QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(person) && (c.attachedRigidbody == null || c.attachedRigidbody.isKinematic))
                {
                    reason = "다른 물체와 겹쳐요";
                    return false;
                }
            return true;
        }

        public static Distiller Build(Vector3 position, Quaternion rotation)
        {
            var root = new GameObject("Distiller");
            root.transform.SetPositionAndRotation(position, rotation);
            var box = root.AddComponent<BoxCollider>();
            box.size = Size;
            box.center = Vector3.up * Size.y * .5f;
            var visual = BuildVisual(root.transform);
            var distiller = root.AddComponent<Distiller>();
            distiller._renderers = root.GetComponentsInChildren<Renderer>();
            distiller.Station = root.AddComponent<ProcessStation>();
            // 나올 것에는 소금만 적는다(정제수는 늘 아래 그릇에 모임). 연못물은 소금이 없다(12-18 사용자 결정, 시간은 바닷물과 같게).
            var recipes = new List<ProcessStation.Recipe>();
            foreach (var vessel in WaterVessels.Vessels)
            {
                recipes.Add(ProcessStation.Make(WaterVessels.Fill(vessel, ResourceType.SeaWater), 1, DistillSeconds, new ResourceCost(ResourceType.Salt, 1)));
                recipes.Add(ProcessStation.Make(WaterVessels.Fill(vessel, ResourceType.PondWater), 1, DistillSeconds));
            }
            distiller.Station.Setup("정제기", "바닷물·연못물을 부으면 정제수가 모여요",
                ProcessStation.StillSlots, recipes.ToArray());
            distiller.Station.UseRange = Size.x * .5f + 1.4f;
            distiller.Station.Style = ProcessStation.Look.Still;
            distiller.Station.Kind = ProcessStation.NetKind.Distiller;
            // 흰 테두리와 E 표시는 물을 뺀 몸체에만.
            distiller.Station.OutlineBody = visual.gameObject;
            var water = new GameObject("Water").transform;
            water.SetParent(root.transform, false);
            water.localScale = Vector3.one * Scale;
            water.gameObject.AddComponent<DistillerWaterView>().Setup(distiller.Station, visual);
            return distiller;
        }

        public static GameObject BuildGhost()
        {
            var root = new GameObject("DistillerPreview");
            BuildVisual(root.transform);
            Material ghost = null;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (ghost == null) ghost = Workbench.MakeTransparent(renderer.sharedMaterial);
                WorldPropModels.SetPreviewMaterial(renderer, ghost);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return root;
        }

        // 흙 가마 위 솥, 솥에서 옆 받침 그릇으로 내려가는 관. 낮은 폴리곤으로 정제기임을 알아보게.
        private static Transform BuildVisual(Transform parent)
        {
            var root = new GameObject("Visual").transform;
            root.SetParent(parent, false);
            root.localScale = Vector3.one * Scale;
            if (WorldPropModels.Create("water_purifier", root) != null) return root;
            Workbench.Part(root, new Vector3(-.15f, .2f, 0), new Vector3(.5f, .4f, .5f), Clay);
            Workbench.Part(root, new Vector3(-.15f, .13f, .26f), new Vector3(.18f, .14f, .03f), new Color(.12f, .08f, .06f));
            Workbench.Part(root, new Vector3(-.15f, .52f, 0), new Vector3(.42f, .24f, .42f), Pot);
            Workbench.Part(root, new Vector3(-.15f, .68f, 0), new Vector3(.2f, .08f, .2f), Pot * 1.15f);
            var pipe = new GameObject("Pipe").transform;
            pipe.SetParent(root, false);
            pipe.localPosition = new Vector3(.12f, .62f, 0);
            pipe.localRotation = Quaternion.Euler(0, 0, -35f);
            Workbench.Part(pipe, new Vector3(.18f, 0, 0), new Vector3(.42f, .05f, .05f), Pipe);
            Workbench.Part(root, new Vector3(.33f, .06f, 0), new Vector3(.24f, .12f, .24f), new Color(.6f, .45f, .3f));
            return root;
        }

        public void SetHighlight(bool highlighted)
        {
            if (_renderers == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            foreach (var renderer in _renderers)
            {
                if (!highlighted)
                {
                    renderer.SetPropertyBlock(null);
                    continue;
                }
                var color = Color.Lerp(renderer.sharedMaterial.color, new Color(1, .25f, .2f), .6f);
                _block.SetColor(BaseColorId, color);
                _block.SetColor(ColorId, color);
                renderer.SetPropertyBlock(_block);
            }
        }

        /// <summary>철거: 모인 소금을 바닥에 쏟고(부은 물은 그릇이 없어 흘러 없어진다) 정제기를 만들 때 든 재료를 돌려준다.</summary>
        public IReadOnlyList<ResourceCost> Demolish()
        {
            if (Station != null)
            {
                var center = transform.position + Vector3.up * (Size.y + .2f);
                int i = 0;
                foreach (var item in Station.TakeAll())
                {
                    var spread = Quaternion.Euler(0, i++ * 70f, 0) * Vector3.forward;
                    GroundItem.Spawn(item.Type, item.Amount, center + spread * .2f, spread * 1.6f + Vector3.up * 2.4f);
                }
            }
            gameObject.SetActive(false);
            Destroy(gameObject);
            return Salvage.Breakdown(Refund);
        }
    }
}
