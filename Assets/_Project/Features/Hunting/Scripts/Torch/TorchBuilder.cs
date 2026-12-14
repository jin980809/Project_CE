using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 횃불을 땅에 세우거나 벽·나무·바위 옆면에 거는 방법(Core의 Facilities에 등록). 횃불을 들고 좌클릭하면 놓기 화면(FacilityPlacement)이 이것을 찾아 쓴다.
    sealed class TorchBuilder : IFacilityBuilder, IFacilityBuildTime, IFacilitySurface
    {
        const float PersonGap = .3f, TorchGap = .4f, MaxStep = 1.2f;
        // 벽에 걸 수 있는 가장 높은 자리와, 이보다 낮으면 벽이 아니라 땅에 세우는 높이(사람 발에서 m).
        internal const float WallHeight = 2.3f;
        // 나무·바위는 낮은 곳을 가리켜도 거는 것으로 본다.
        const float WallLow = .4f, NaturalLow = .15f;
        // 이보다 누운 면은 바닥으로 본다(면 방향의 y).
        // 기울어진 나무줄기와 바위는 윗면에도 걸 수 있게 더 누운 면까지 옆면으로 친다.
        const float FloorNormal = .7f, NaturalFloorNormal = .9f;
        // 벽면에서 벌어지는 각(도).
        const float WallTilt = 35f;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        readonly IslandField field;

        public TorchBuilder(IslandField field) => this.field = field;

        public string Name => "횃불";

        public float BuildSeconds => 1.5f;

        public GameObject BuildGhost()
        {
            var root = new GameObject("TorchPreview");
            PlacedTorch.Shape(root.transform, CampfireBuilder.MakeTransparent(RuntimeMaterials.Lit));
            return root;
        }

        public void SetGhostColor(GameObject ghost, Color color)
        {
            var renderer = ghost.GetComponentInChildren<Renderer>();
            if (renderer == null) return;
            var material = renderer.sharedMaterial;
            if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, color);
            if (material.HasProperty(ColorId)) material.SetColor(ColorId, color);
        }

        public bool FindSurface(Ray pointer, float turn, Transform person, out Pose pose)
        {
            pose = default;
            if (!SurfaceProbe.Cast(person.position, pointer, 300, out var hit)) return false;
            pose = new Pose(hit.Point, RotationOn(hit, turn, person));
            return true;
        }

        // 옆면을 가리키면 바깥으로 기울인다. 기운 정도로 땅에 세운 것과 구별하므로(PlacedTorch.IsWall) 최소 15°는 준다.
        static Quaternion RotationOn(SurfaceProbe.Hit hit, float turn, Transform person)
        {
            var toPerson = person.position - hit.Point;
            toPerson.y = 0;
            var facing = toPerson.sqrMagnitude > .01f ? Quaternion.LookRotation(toPerson) : person.rotation;
            if (hit.Normal.y >= (hit.Natural ? NaturalFloorNormal : FloorNormal)
                || hit.Point.y - person.position.y < (hit.Natural ? NaturalLow : WallLow)) return facing * Quaternion.Euler(0, turn, 0);
            var outward = new Vector3(hit.Normal.x, 0, hit.Normal.z);
            if (outward.sqrMagnitude < 1e-4f) outward = facing * Vector3.forward;
            // 앞으로 기운 벽(바위 밑면)에서는 더 눕히고, 뒤로 누운 벽에서는 덜 눕혀 벽면과의 각을 비슷하게 둔다.
            float tilt = Mathf.Clamp(WallTilt - Mathf.Asin(Mathf.Clamp(hit.Normal.y, -1, 1)) * Mathf.Rad2Deg, 15, 75);
            return Quaternion.LookRotation(outward) * Quaternion.Euler(tilt, 0, 0);
        }

        static bool CheckWall(Vector3 at, Quaternion rotation, Transform person, out string reason)
        {
            reason = null;
            if (!PlacedTorch.TrySupport(at, rotation, out var wall)) reason = "여기에는 걸 수 없어요";
            else if (SurfaceProbe.OverWater(at, person.position.y)) reason = "물 위나 물속에는 걸 수 없어요";
            else if (at.y - person.position.y > WallHeight) reason = "손이 닿지 않는 높이예요";
            else if (Crowded(at)) reason = "다른 횃불과 너무 가까워요";
            else
            {
                var up = rotation * Vector3.up;
                // 같은 나무의 충돌체는 보이는 줄기보다 커서 횃불과 겹칠 수 있다.
                var root = SurfaceProbe.RootOf(wall.Collider);
                foreach (var c in Physics.OverlapCapsule(at + up * .18f, at + up * .45f, .04f, SurfaceProbe.Mask, QueryTriggerInteraction.Ignore))
                    if (c != wall.Collider && SurfaceProbe.RootOf(c) != root && !c.transform.IsChildOf(person)) reason = "다른 물체와 겹쳐요";
            }
            return reason == null;
        }

        // 가늘어서 비탈이나 집 안 바닥에도 세울 수 있다. 지붕 밑에서도 되도록 가리킨 곳 바로 위에서 내려다본다.
        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            reason = null;
            if (PlacedTorch.IsWall(rotation)) return CheckWall(at, rotation, person, out reason);
            if (!SurfaceProbe.Cast(at, new Ray(at + Vector3.up * .5f, Vector3.down), 1.5f, out var hit))
            {
                reason = "세울 바닥이 없어요";
                return false;
            }
            floor = hit.Point;
            if (SurfaceProbe.OverWater(floor, person.position.y)) reason = "물속에는 세울 수 없어요";
            else if (hit.Normal.y < FloorNormal) reason = "너무 가파른 곳이에요";
            else if (Mathf.Abs(floor.y - person.position.y) > MaxStep) reason = "서 있는 곳과 높이가 비슷한 곳에 세워야 해요";
            else if (Flat(floor, person.position) < PersonGap) reason = "몸과 겹치지 않게 조금 떨어진 곳에 세워야 해요";
            else if (Crowded(floor)) reason = "다른 횃불과 너무 가까워요";
            else if (Blocked(floor, person, SurfaceProbe.Mask)) reason = "다른 물체와 겹쳐요";
            return reason == null;
        }

        static bool Crowded(Vector3 floor)
        {
            foreach (var torch in PlacedTorch.All)
                if ((torch.transform.position - floor).sqrMagnitude < TorchGap * TorchGap) return true;
            return false;
        }

        static bool Blocked(Vector3 floor, Transform person, int mask)
        {
            foreach (var c in Physics.OverlapCapsule(floor + Vector3.up * .25f, floor + Vector3.up, .05f, mask & ~(1 << WorldLayers.Ground), QueryTriggerInteraction.Ignore))
                if (!c.transform.IsChildOf(person) && (c.attachedRigidbody == null || c.attachedRigidbody.isKinematic)) return true;
            return false;
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        public void Build(Vector3 position, Quaternion rotation) => field.PlantTorch(position, rotation);
    }
}
