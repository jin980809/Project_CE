using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 놓은 통나무 묶음 한 개(12-10). 길이 <see cref="Length"/>m × 폭 <see cref="Width"/>m, 두께는 통나무 지름(<see cref="Thickness"/>m).
    /// 처음엔 1m 판자 → 3m×3m 묶음 → 3m×1m 묶음 → 12-18 사용자 결정으로 1m×1m 묶음(짧은 통나무 3개)이 됐다. 놓는 격자는 1m.
    /// 문은 폭 1m·높이 2m(DoorLength, 1m 벽 두 단)이고 문짝만 얇다(DoorThickness). 자리는 벽과 똑같이 차지한다(12-23, 전에는 높이 3m).
    /// - 눕힌 것(바닥): 1m 칸 하나를 덮는다. 생존자가 올라설 수 있다(기본 레이어 = 딛고 서는 건축물).
    /// - 세운 것(벽): 통나무가 세로로 서서 칸 경계선 위에 폭 1m·높이 1m로 선다(울타리처럼). 옆으로 잇고 위로 쌓아 벽을 만든다.
    /// 모양의 로컬 축: x = 폭, y = 두께, z = 길이(통나무 방향).
    /// - 비스듬한 것(12-29): 45°로 한 칸에 1m 오른다. 길이는 √2m(BoardSlope).
    /// 눕힌 것은 y축으로만 돌고(길이가 x 또는 z), 세운 것은 x축으로 -90° 세워 길이가 위를 본 뒤 y축으로 돈다.
    /// 그래서 회전만 보면 눕혔는지 세웠는지 알 수 있다(멀티에 따로 담지 않음).
    /// 아래가 받쳐지지 않은 덩어리(맞닿은 묶음들)는 떨어진다(BoardSupport).
    /// 모델이 없어 원기둥 통나무 세 개와 묶는 띠 두 줄로 그린다. 충돌은 상자 하나(뿌리).
    /// 문(12-10)도 같은 클래스로 놓는다: 세운 묶음과 같은 자리·크기, 문짝이 경첩 둘레로 열린다(BoardDoor). 회수하면 문을 돌려받는다.
    /// 도끼를 들고 바라보며 우클릭 길게(회수)로 치우면 통나무 묶음을 그대로 돌려받는다(IDemolishable).
    /// 로컬 멀티는 LocalBuildSync가 All을 훑어 새 묶음·없어진 묶음을 다른 PC에 알린다.
    /// </summary>
    public sealed class PlacedBoard : MonoBehaviour, IDemolishable
    {
        public const float Length = 1f;
        // 문 높이(세우면). 묶음 벽 두 단.
        public const float DoorLength = 2f;
        // 문짝 두께. 놓는 자리·겹침은 벽과 같은 Thickness로 본다.
        private const float DoorThickness = .12f;
        public const float Width = 1f;
        // 통나무 굵기 = 놓는 격자의 1칸(묶음은 3 × 3 × 1칸).
        public const float Thickness = 1f / 3f;
        // 통나무 개수(지름 = Width / LogCount = Thickness).
        private const int LogCount = 3;

        private static readonly List<PlacedBoard> AllBoards = new List<PlacedBoard>();
        public static IReadOnlyList<PlacedBoard> All => AllBoards;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        internal static readonly Color Wood = new Color(.5f, .35f, .21f);
        private static readonly Color Band = new Color(.3f, .24f, .15f);
        private static Material _woodMaterial, _bandMaterial, _baseMaterial;
        // 회수하면 통나무 묶음 아이템을 그대로 돌려준다.
        private static readonly ResourceCost[] Refund = { new ResourceCost(ResourceType.BoardKit, 1) };
        private static readonly ResourceCost[] DoorRefund = { new ResourceCost(ResourceType.DoorKit, 1) };

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        // 문인지(Door는 AddComponent 뒤에 붙어서, 크기를 바로 알 수 있게 따로 둔다).
        private bool _door;
        // 두 경사 사이에 맞춘 판(12-29)의 길이. 0이면 정해진 크기.
        private float _fit;
        // 잘라 낸 위 끝(m).
        private float _trim;

        /// <summary>로컬 멀티 번호. 0이면 아직 알리지 않은 새 묶음.</summary>
        public long NetId { get; set; }

        public bool Upright => _fit <= 0f && IsUpright(transform.rotation);

        /// <summary>두 경사 사이에 맞춘 판의 길이(저장·멀티에 담는다). 0이면 정해진 크기.</summary>
        public float Fit => _fit;

        /// <summary>비스듬히 놓은 것(BoardSlope). 맞춘 판은 평평해도 격자에 맞지 않아 여기에 든다.</summary>
        public bool Sloped => _fit > 0f || BoardSlope.Is(transform.rotation);

        /// <summary>위아래 반 높이: 눕힌 것은 두께의 반, 세운 것은 길이의 반, 비스듬한 것은 오르는 높이의 반.</summary>
        public float HalfHeight => Upright ? Span * .5f : Sloped ? Mathf.Max(Thickness * .5f, Mathf.Abs(transform.forward.y) * Span * .5f) : Thickness * .5f;

        /// <summary>길이(문 2m, 묶음 1m, 비스듬한 묶음 √2m). 세우면 높이.</summary>
        public float Span => _fit > 0f ? _fit : SpanOf(transform.rotation, _door);

        internal static float SpanOf(Quaternion rotation, bool door) => !door && BoardSlope.Is(rotation) ? BoardSlope.Length : LengthOf(door);

        public static float LengthOf(bool door) => door ? DoorLength : Length;

        /// <summary>윗면(눕힌 것) 또는 윗변(세운 것)의 높이.</summary>
        public float Top => transform.position.y + HalfHeight;

        /// <summary>아랫면·아랫변 높이.</summary>
        public float Bottom => transform.position.y - HalfHeight;

        /// <summary>문으로 놓은 것(늘 세운 모양, BoardDoor가 붙어 있음).</summary>
        public BoardDoor Door { get; private set; }

        public bool IsDoor => Door != null;

        /// <summary>이음부 마감 통나무(BoardJointView). 붙을 이음부가 없으면 null.</summary>
        internal BoardJointView Joints { get; set; }

        /// <summary>비스듬한 것의 자리(Sloped이고 맞춘 판이 아닐 때만 뜻이 있음).</summary>
        internal BoardSlope.Piece Slope => new BoardSlope.Piece { Base = transform.position + Vector3.down * (BoardSlope.Rise * .5f), Run = BoardSlope.RunOf(transform.rotation) };

        /// <summary>위 끝을 top(m)만큼 잘라 보이고 부딪히게 한다(맞은편 경사와 만나는 꼭대기, BoardSlope.Trim). 0이면 원래대로. 자리 계산에 쓰는 크기는 그대로다.</summary>
        internal void TrimTop(float top)
        {
            if (Mathf.Abs(top - _trim) < .001f) return;
            _trim = top;
            float length = Span - top;
            if (TryGetComponent<BoxCollider>(out var box))
            {
                box.size = new Vector3(Width, Thickness, length);
                box.center = Vector3.back * (top * .5f);
            }
            var model = transform.Find("Fit");
            if (model == null) return;
            model.localScale = new Vector3(1f, 1f, length / Length);
            model.localPosition = Vector3.back * (top * .5f);
        }

        /// <summary>길이 방향 끝의 가운데 점(-1 아래쪽, 1 위쪽).</summary>
        internal Vector3 EndPoint(float side) => transform.position + transform.forward * (Span * .5f * side);

        /// <summary>자리·이음부 계산에 쓰는 모양. 비스듬한 것에는 쓰지 않는다(Slope).</summary>
        internal BoardSlots.Piece Piece
        {
            get
            {
                bool upright = Upright;
                var axis = upright ? transform.right : transform.forward;
                return new BoardSlots.Piece { Center = transform.position, Upright = upright, AlongX = Mathf.Abs(axis.x) > .5f, Height = HalfHeight * 2f };
            }
        }

        /// <summary>위에 목책이 서 있는지. 서 있으면 목책부터 회수해야 한다(12-29).</summary>
        public bool HasPosts
        {
            get
            {
                foreach (var site in ConstructionSite.All)
                    if (site != null && site.isActiveAndEnabled && site.Deck == this) return true;
                return false;
            }
        }

        public string DisplayName => IsDoor ? "문" : "통나무 묶음";

        public Vector3 Position => transform.position;

        // 생기거나 없어지면 받침을 다시 본다(받침 없는 덩어리는 떨어짐, BoardSupport).
        private void OnEnable()
        {
            AllBoards.Add(this);
            BoardSupport.BoardAdded();
        }

        private void OnDisable()
        {
            AllBoards.Remove(this);
            BoardSupport.BoardRemoved();
        }

        /// <summary>두께 방향(로컬 y)이 수평이면 세운 것.</summary>
        public static bool IsUpright(Quaternion rotation) => Mathf.Abs(Vector3.Dot(rotation * Vector3.up, Vector3.up)) < .5f;

        /// <summary>묶음(또는 문)을 놓는다(자리·방향은 BoardBuilder가 격자에 맞춘 것, 또는 다른 PC가 보낸 것).</summary>
        public static PlacedBoard Build(Vector3 position, Quaternion rotation, bool door = false, float fit = 0f)
        {
            Transform hinge = null;
            var go = door ? DoorShape(WoodMaterial(), BandMaterial(), true, out hinge) : Shape(WoodMaterial(), BandMaterial(), true, size: fit > 0f ? fit : SpanOf(rotation, false));
            go.name = door ? "Log Door" : "Log Bundle";
            go.transform.SetPositionAndRotation(position, rotation);
            var board = go.AddComponent<PlacedBoard>();
            board._door = door;
            board._fit = door ? 0f : fit;
            board._renderers = go.GetComponentsInChildren<Renderer>();
            if (door)
            {
                board.Door = go.AddComponent<BoardDoor>();
                board.Door.Setup(board, hinge, hinge.Find("Leaf"));
            }
            return board;
        }

        /// <summary>
        /// 문 모양: 폭 W, 두께 DoorThickness, 길이 DoorLength(세우면 높이). 문짝(통나무·띠·손잡이·충돌체)을 경첩 밑에 둔다.
        /// 경첩은 로컬 x = -W/2 변(세우면 왼쪽 세로 변)에 있고 로컬 z 둘레로 돈다. 양문이면 BoardDoor가 반대 변으로 옮긴다.
        /// </summary>
        internal static GameObject DoorShape(Material log, Material band, bool collider, out Transform hinge)
        {
            var root = new GameObject("Log Door") { layer = 0 };
            hinge = new GameObject("Hinge") { layer = 0 }.transform;
            hinge.SetParent(root.transform, false);
            hinge.localPosition = new Vector3(-Width * .5f, 0f, 0f);
            var leaf = Shape(log, band, collider, door: true);
            leaf.name = "Leaf";
            leaf.transform.SetParent(hinge, false);
            leaf.transform.localPosition = new Vector3(Width * .5f, 0f, 0f);
            if (leaf.transform.Find("Fit/log_door") != null) return root;
            // 가운데 띠와 양면 손잡이(경첩 반대쪽).
            AddBox(leaf.transform, "Band", band, Vector3.zero, new Vector3(Width * 1.02f, DoorThickness * 1.04f, .08f));
            for (int s = -1; s <= 1; s += 2)
                AddBox(leaf.transform, "Handle", band, new Vector3(Width * .33f, s * (DoorThickness * .5f + .04f), 0f), new Vector3(.07f, .08f, .28f));
            return root;
        }

        private static void AddBox(Transform parent, string name, Material material, Vector3 position, Vector3 scale)
        {
            var box = RuntimeMaterials.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(box.GetComponent<Collider>());
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = scale;
            box.GetComponent<Renderer>().sharedMaterial = material;
            box.layer = parent.gameObject.layer;
        }

        /// <summary>
        /// 묶음 모양(가운데 기준). 통나무는 로컬 z 방향(길이)으로 눕혀 x 방향(폭)으로 나란히 놓는다.
        /// collider면 뿌리에 상자 충돌체 하나를 붙인다(미리보기는 없이).
        /// </summary>
        internal static GameObject Shape(Material log, Material band, bool collider, bool door = false, float size = 0f)
        {
            var root = new GameObject("Log Bundle");
            // 기본 레이어(0): 생존자가 딛고 서는 건축물. 놓기 레이캐스트에도 걸린다.
            root.layer = 0;
            float thick = door ? DoorThickness : Thickness;
            float span = size > 0f ? size : LengthOf(door);
            if (collider)
            {
                var box = root.AddComponent<BoxCollider>();
                box.size = new Vector3(Width, thick, span);
            }
            // 모델은 실제 크기 그대로다: log_panel은 통나무 굵기 1칸(1/3m)씩 1m × 1m × 1칸(12-23, Tools/Blender/log_panel.py), log_door는 1m × 2m로 얇다.
            var fit = new GameObject("Fit") { layer = root.layer };
            fit.transform.SetParent(root.transform, false);
            // 비스듬한 묶음은 통나무 길이만 늘린다.
            fit.transform.localScale = new Vector3(1f, 1f, span / LengthOf(door));
            if (WorldPropModels.Create(door ? "log_door" : "log_panel", fit.transform) != null) return root;
            Object.Destroy(fit);
            float diameter = Width / LogCount;
            for (int i = 0; i < LogCount; i++)
            {
                var piece = RuntimeMaterials.CreatePrimitive(PrimitiveType.Cylinder);
                // 미리보기도 같은 프레임에 레이캐스트를 막지 않게 바로 지운다.
                Object.DestroyImmediate(piece.GetComponent<Collider>());
                piece.name = "Log";
                piece.transform.SetParent(root.transform, false);
                // 원기둥은 로컬 y로 높이 2(반지름 .5)라 x축으로 눕혀 z 방향 길이로.
                piece.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                piece.transform.localPosition = new Vector3(-Width * .5f + diameter * (i + .5f), 0f, 0f);
                // 가운데 통나무만 조금 짧게 해 묶음처럼 보이게.
                float length = span * (i == 1 ? .97f : 1f);
                piece.transform.localScale = new Vector3(diameter * .98f, length * .5f, thick * .98f);
                piece.GetComponent<Renderer>().sharedMaterial = log;
                piece.layer = root.layer;
            }
            // 묶는 띠: 양쪽 끝에서 안쪽으로 들어온 자리에 통나무를 가로지르는 납작한 띠.
            for (int s = -1; s <= 1; s += 2)
            {
                var strap = RuntimeMaterials.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(strap.GetComponent<Collider>());
                strap.name = "Band";
                strap.transform.SetParent(root.transform, false);
                strap.transform.localPosition = new Vector3(0f, 0f, s * span * .32f);
                strap.transform.localScale = new Vector3(Width * 1.02f, thick * 1.04f, .08f);
                strap.GetComponent<Renderer>().sharedMaterial = band;
                strap.layer = root.layer;
            }
            return root;
        }

        // 철거 거리: 묶음 가장자리까지 평면 거리. 높이 차가 크면(위층·아래) 닿지 않는다. 묶음은 여러 층 쌓은 것도 아래에서 치울 수 있게 넉넉히(12-23), 문은 E로도 이 거리를 써서 예전대로.
        public float DistanceTo(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position);
            var clamped = new Vector3(
                Mathf.Clamp(local.x, -Width * .5f, Width * .5f),
                Mathf.Clamp(local.y, -Thickness * .5f, Thickness * .5f),
                Mathf.Clamp(local.z, -Span * .5f, Span * .5f));
            var near = transform.TransformPoint(clamped);
            if (position.y - Top > 2.5f || Bottom - position.y > (_door ? 3.7f : 6.5f)) return float.MaxValue;
            return Vector2.Distance(new Vector2(near.x, near.z), new Vector2(position.x, position.z));
        }

        public void SetHighlight(bool highlighted)
        {
            if (_renderers == null) return;
            if (_block == null) _block = new MaterialPropertyBlock();
            var color = Color.Lerp(Wood, new Color(1, .25f, .2f), .6f);
            _block.SetColor(BaseColorId, color);
            _block.SetColor(ColorId, color);
            foreach (var renderer in _renderers)
            {
                if (renderer == null) continue;
                renderer.SetPropertyBlock(highlighted ? _block : null);
            }
        }

        public IReadOnlyList<ResourceCost> Demolish()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            // 킷 대신 만들 때 든 재료 전부(12-18).
            return Salvage.Breakdown(IsDoor ? DoorRefund : Refund);
        }

        // ---- 재질

        internal static Material WoodMaterial() => _woodMaterial != null ? _woodMaterial : _woodMaterial = PrimitiveMaterial(Wood);

        internal static Material BandMaterial() => _bandMaterial != null ? _bandMaterial : _bandMaterial = PrimitiveMaterial(Band);

        // 기본 도형의 URP Lit 재질을 복사해 색만 바꾼다(셰이더를 이름으로 찾지 않아 빌드에서도 같은 셰이더).
        private static Material PrimitiveMaterial(Color color)
        {
            if (_baseMaterial == null)
            {
                var probe = RuntimeMaterials.CreatePrimitive(PrimitiveType.Cube);
                _baseMaterial = probe.GetComponent<Renderer>().sharedMaterial;
                Destroy(probe);
            }
            var material = new Material(_baseMaterial);
            if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, color);
            if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
            return material;
        }
    }
}
