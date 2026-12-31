using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 아이템을 손에 들었을 때와, 퀵슬롯에 넣어 둔 도구를 몸(등·허리)에 붙였을 때 보여 줄 모델과 자리(HeldItemView가 씀).
    /// 모델·애니메이션은 아트 담당이 통째로 바꿀 예정이라, 자리는 특정 모델이 아니라 Humanoid 뼈(손·가슴·엉덩이) 기준으로 적는다.
    /// 사용법: Project 창에서 Create > ProjectCE > Item Held Models로 만들고 이름을 ItemHeldModels로 해서
    /// 아무 Resources 폴더에 두면 자동으로 읽는다(씬 수정 없음). 항목이 없는 아이템은 HeldItemView의 기본 자리와 임시 도형을 쓴다.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectCE/Item Held Models", fileName = "ItemHeldModels")]
    public class ItemHeldModels : ScriptableObject
    {
        public const string ResourcePath = "ItemHeldModels";

        public enum Hand { Right, Left }

        /// <summary>퀵슬롯에 있고 손에 안 들었을 때 붙는 자리. None이면 몸에 붙이지 않는다.</summary>
        public enum StowPlace { None, BackRight, BackLeft, BackCenter, HipRight, HipLeft }

        [Serializable]
        public class Entry
        {
            public ResourceType Item;
            [Tooltip("비워 두면 임시 도형")]
            public GameObject Prefab;
            [Tooltip("모델 크기 배율")]
            public float Scale = 1f;

            [Header("손에 들었을 때")]
            public Hand HeldHand = Hand.Right;
            [Tooltip("손 뼈 기준 위치(m). 몸 방향 기준(앞 +z, 위 +y, 오른쪽 +x)")]
            public Vector3 HeldPosition;
            [Tooltip("몸 방향 기준 회전(도)")]
            public Vector3 HeldRotation;

            [Header("손가락 뼈가 있을 때 (주먹 기준 미세 조정)")]
            [Tooltip("주먹 틀 기준 위치(m). x 손가락 끝 쪽, y 검지(엄지) 쪽, z 손바닥에 수직")]
            public Vector3 HandOffset;
            [Tooltip("주먹 틀 기준 회전(도)")]
            public Vector3 HandRotation;

            [Header("퀵슬롯에 넣어 두었을 때 (도구만)")]
            public StowPlace Stow = StowPlace.None;
            /// <summary>손이 기울어도 똑바로 드는 것(늘어뜨린 냄비, 손잡이를 쥔 프라이팬). 손에서 원점까지가 HeldPosition. 코드로만 정한다.</summary>
            [NonSerialized] public bool Hangs;
            [Tooltip("자리 기준 위치(m). 몸 방향 기준")]
            public Vector3 StowPosition;
            [Tooltip("몸 방향 기준 회전(도)")]
            public Vector3 StowRotation;
        }

        [SerializeField] private List<Entry> _entries = new List<Entry>();

        public bool TryGet(ResourceType item, out Entry entry)
        {
            foreach (var e in _entries)
                if (e != null && e.Item == item)
                {
                    entry = e;
                    return true;
                }
            if (item == ResourceType.StoneKnife)
            {
                if (_stoneKnife == null)
                {
                    var prefab = Resources.Load<GameObject>("WorldProps/stone_knife");
                    if (prefab != null)
                        _stoneKnife = new Entry { Item = item, Prefab = prefab, Scale = KnifeScale, Stow = StowPlace.HipRight,
                            HeldPosition = new Vector3(0, 0, .03f), HandOffset = new Vector3(0, .055f * KnifeScale, 0) };
                }
                entry = _stoneKnife;
                return entry != null;
            }
            if (item == ResourceType.BedKit)
            {
                if (_bedKit == null)
                {
                    var prefab = Resources.Load<GameObject>("WorldProps/bed_kit");
                    if (prefab != null) _bedKit = new Entry { Item = item, Prefab = prefab, HeldPosition = new Vector3(0, .02f, .06f) };
                }
                entry = _bedKit;
                return entry != null;
            }
            if (item == ResourceType.StonePot)
            {
                if (_stonePot == null)
                {
                    var prefab = Resources.Load<GameObject>("WorldProps/cooking_pot");
                    // 줄이 막대에 걸리는 매듭(바닥에서 30cm)을 쥔다.
                    if (prefab != null) _stonePot = new Entry { Item = item, Prefab = prefab, Hangs = true, HeldPosition = new Vector3(0, -.30f, 0) };
                }
                entry = _stonePot;
                return entry != null;
            }
            if (TrySouvenir(item, out entry)) return true;
            if (TryRawMeat(item, out entry)) return true;
            // 상한 음식은 날고기 모양에 상한 빛깔을 입힌다(Dress).
            if (item == ResourceType.SpoiledFood) return TryGet(ResourceType.Meat, out entry);
            // 색 옷은 원래 옷과 모양이 같다. 색은 만든 뒤 CharacterDresser.DressItem으로 입힌다.
            var original = CosmeticItems.Original(item);
            if (original != item) return TryGet(original, out entry);
            entry = null;
            return false;
        }

        // 기념품점 물건. 모델은 Tools/Blender/souvenirs.py가 만든다.
        private static bool TrySouvenir(ResourceType item, out Entry entry)
        {
            if (Souvenir.TryGetValue(item, out entry) && entry.Prefab != null) return true;
            bool bottle = IsBottle(item);
            string model = item == ResourceType.SwissKnife ? "swiss_knife" : item == ResourceType.TinPot ? "tin_pot" : item == ResourceType.FryingPan ? "frying_pan"
                : item == ResourceType.ChocoBar ? "choco_bar" : bottle ? "water_bottle" : null;
            var prefab = model != null ? Resources.Load<GameObject>("WorldProps/" + model) : null;
            entry = null;
            if (prefab == null) return false;
            entry = new Entry { Item = item, Prefab = prefab, HeldPosition = new Vector3(0, 0, bottle ? .05f : .03f) };
            if (item == ResourceType.SwissKnife)
            {
                // 돌칼과 같은 크기·같은 자리.
                entry.Scale = KnifeScale;
                entry.Stow = StowPlace.HipRight;
                entry.HandOffset = new Vector3(0, .04f * KnifeScale, 0);
            }
            else if (item == ResourceType.TinPot)
            {
                entry.Hangs = true;
                entry.HeldPosition = new Vector3(0, -.30f, 0);
            }
            else if (item == ResourceType.FryingPan)
            {
                // 손잡이(모델의 -x 쪽, 원점에서 25cm)를 쥐고 팬을 앞으로 내민다. 손잡이는 바닥보다 4cm 높다.
                entry.Hangs = true;
                entry.HeldPosition = new Vector3(0, -.04f, .25f);
                entry.HeldRotation = new Vector3(0, -90f, 0);
            }
            Souvenir[item] = entry;
            return true;
        }

        // 종류별 날고기. 모델은 Tools/Blender/meat_models.py가 만든다. 모델이 없으면 원래 날것 모델을 쓴다.
        private bool TryRawMeat(ResourceType item, out Entry entry)
        {
            entry = null;
            var original = RawMeats.Original(item);
            if (original == item) return false;
            if (RawMeat.TryGetValue(item, out entry) && entry.Prefab != null) return true;
            var prefab = Resources.Load<GameObject>("WorldProps/RawMeats/" + item);
            if (prefab == null) return TryGet(original, out entry);
            RawMeat[item] = entry = new Entry { Item = item, Prefab = prefab, HeldPosition = new Vector3(0, 0, .03f) };
            return true;
        }

        private static bool IsBottle(ResourceType item) =>
            item == ResourceType.Bottle || WaterVessels.Water(item) != item && WaterVessels.Empty(item) == ResourceType.Bottle;

        // 물통은 모델이 하나다. 몸통 재질을 담긴 물 색으로 칠한다.
        private static void FillBottle(GameObject model, ResourceType item)
        {
            var block = new MaterialPropertyBlock();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !materials[i].name.StartsWith("Bottle water", StringComparison.Ordinal)) continue;
                    renderer.GetPropertyBlock(block, i);
                    block.SetColor(BaseColorId, ItemColors.Of(item));
                    renderer.SetPropertyBlock(block, i);
                }
            }
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color SpoiledTint = new Color(.55f, .72f, .38f);

        /// <summary>같은 모델을 나눠 쓰는 아이템에 제 빛깔을 입힌다(색 옷, 상한 음식). 만든 직후 부른다.</summary>
        internal static void Dress(GameObject model, ResourceType item)
        {
            CharacterDresser.DressItem(model, item);
            if (IsBottle(item)) FillBottle(model, item);
            if (item != ResourceType.SpoiledFood) return;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                var material = renderer.sharedMaterial;
                if (material == null || !material.HasProperty(BaseColorId)) continue;
                renderer.GetPropertyBlock(block);
                block.SetColor(BaseColorId, material.GetColor(BaseColorId) * SpoiledTint);
                renderer.SetPropertyBlock(block);
            }
        }

        /// <summary>
        /// 손잡이로 쥐는 것은 "원점 = 손잡이, 머리 = +y"로 세우는 회전(모델 자신의 축 기준).
        /// 가져오기 축 변환이 어떻든 같게 나오도록, 모양의 가장 긴 축에서 원점(작가가 정한 손잡이)보다 더 먼 끝을 머리로 본다.
        /// 쓰는 법: visual.localRotation = UprightFix(visual) * visual.localRotation (visual이 부모 기준 회전 0일 때).
        /// </summary>
        internal static Quaternion UprightFix(Transform visual)
        {
            bool any = false;
            var box = new Bounds();
            foreach (var filter in visual.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var b = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var p = visual.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any) box = new Bounds(p, Vector3.zero);
                    else box.Encapsulate(p);
                    any = true;
                }
            }
            if (!any) return Quaternion.identity;
            var size = box.size;
            int axis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            var head = Vector3.zero;
            head[axis] = Mathf.Abs(box.max[axis]) >= Mathf.Abs(box.min[axis]) ? 1 : -1;
            // 날 쪽: 나머지 두 축 중 원점(손잡이)에서 한쪽으로 더 튀어나온 축. 도끼는 날이 등보다 길게 나온다.
            // 거의 대칭(곡괭이·망치)이면 더 넓은 축을 쓴다. 모델 +x로 보내 손에서 몸 바깥을 보게 한다.
            int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
            float bias1 = box.max[a1] + box.min[a1], bias2 = box.max[a2] + box.min[a2];
            int side = Mathf.Abs(bias1) >= Mathf.Abs(bias2) ? a1 : a2;
            float bias = side == a1 ? bias1 : bias2;
            if (Mathf.Abs(bias) < .02f) { side = size[a1] >= size[a2] ? a1 : a2; bias = 1; }
            var blade = Vector3.zero;
            blade[side] = bias >= 0 ? 1 : -1;
            return Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(blade, head), head));
        }

        internal static Transform CreateVisual(ResourceType item, Transform parent)
        {
            var data = Load();
            if (data == null || !data.TryGet(item, out var entry) || entry.Prefab == null)
                return null;

            return Instantiate(entry.Prefab, parent, false).transform;
        }
        // 원래 크기(31cm)는 몸에 비해 작아 잘 안 보여 키운다(약 43cm, 12-15 사용자). 쥐는 자리도 같은 비율로 옮겨 손잡이 가운데를 쥔다.
        private const float KnifeScale = 1.4f;
        private static Entry _stoneKnife, _bedKit, _stonePot;
        private static readonly Dictionary<ResourceType, Entry> Souvenir = new Dictionary<ResourceType, Entry>();
        private static readonly Dictionary<ResourceType, Entry> RawMeat = new Dictionary<ResourceType, Entry>();
        private static ItemHeldModels _loaded;
        private static bool _tried;

        // 사냥 쪽(헤엄치는 물고기, 창 등)도 같은 모델을 쓰게 Core에 알려 준다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterModels()
        {
            _tried = false;
            _loaded = null;
            _stoneKnife = _bedKit = _stonePot = null;
            Souvenir.Clear();
            RawMeat.Clear();
            ItemModels.SetSource(item =>
            {
                var data = Load();
                return data != null && data.TryGet(item, out var entry) ? entry.Prefab : null;
            });
        }

        /// <summary>Resources의 ItemHeldModels. 없으면 null.</summary>
        public static ItemHeldModels Load()
        {
            if (!_tried)
            {
                _tried = true;
                _loaded = Resources.Load<ItemHeldModels>(ResourcePath);
            }
            return _loaded;
        }
    }
}
