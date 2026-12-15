using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    public sealed class SurvivorOutfit : MonoBehaviour
    {
        const string ResourcePath = "Player/IslandHawaiianOutfit";
        internal const string ObjectName = "Starter Travel Outfit";

        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<(SkinnedMeshRenderer Renderer, byte Piece)> pieces = new List<(SkinnedMeshRenderer, byte)>();
        ITravelWear localWear;
        byte shown;

        void Start() => localWear = GetComponentInParent<ITravelWear>();

        void LateUpdate()
        {
            if (localWear != null) Show(localWear.WornTravelGear);
        }

        public void Show(TravelWear wear)
        {
            if (wear.Mask == shown) return;
            shown = wear.Mask;
            foreach (var piece in pieces)
                piece.Renderer.enabled = wear.Has(piece.Piece);
        }

        void OnDestroy()
        {
            foreach (var mesh in meshes)
                if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        }

        static string BoneKey(string name)
        {
            const string mixamo = "mixamorig";
            return name.StartsWith(mixamo, StringComparison.OrdinalIgnoreCase)
                ? name.Substring(mixamo.Length).TrimStart(':', '_', '|') : name;
        }

        // 골반에 원점을 두고 가슴 쪽이 위, 왼팔→오른팔이 옆, 골반~가슴 길이가 1인 틀. 뼈 축은 파일마다 달라 자리만 쓴다.
        static bool RestFrame(Func<string, Vector3?> position, out Matrix4x4 frame)
        {
            frame = Matrix4x4.identity;
            if (!(position("Hips") is Vector3 hips) || !(position("Spine2") is Vector3 chest)
                || !(position("LeftArm") is Vector3 left) || !(position("RightArm") is Vector3 right)) return false;
            var up = chest - hips;
            var forward = Vector3.Cross(right - left, up);
            if (up.sqrMagnitude < 1e-10f || forward.sqrMagnitude < 1e-16f) return false;
            frame = Matrix4x4.TRS(hips, Quaternion.LookRotation(forward.normalized, up.normalized), Vector3.one * up.magnitude);
            return true;
        }

        public static void Wear(GameObject survivor)
        {
            if (survivor.transform.Find(ObjectName) != null) return;
            var prefab = Resources.Load<GameObject>(ResourcePath);
            if (prefab == null) return;

            var body = survivor.GetComponentInChildren<SkinnedMeshRenderer>();
            if (body == null) return;
            var bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var bone in body.bones)
                if (bone != null) bones[BoneKey(bone.name)] = bone;

            var outfit = UnityEngine.Object.Instantiate(prefab, survivor.transform, false);
            outfit.name = ObjectName;
            var outfitAnimator = outfit.GetComponentInChildren<Animator>();
            if (outfitAnimator != null) outfitAnimator.enabled = false;
            var owner = outfit.AddComponent<SurvivorOutfit>();

            // 몸 메시가 실제로 묶인 기준 자세(바인드 포즈). 몸·옷 FBX의 뼈대에는 기준 자세가 아니라 팔·다리가 13~30° 돌아간
            // 자세가 저장돼 있어, 지금 뼈 자리로 옷을 묶으면 그만큼 어긋나 몸이 옷을 뚫고 나온다(12-15).
            var bodyBinds = new Dictionary<Transform, Matrix4x4>();
            var bodyBones = body.bones;
            var bodyPoses = body.sharedMesh.bindposes;
            for (int i = 0; i < bodyBones.Length && i < bodyPoses.Length; i++)
                if (bodyBones[i] != null) bodyBinds[bodyBones[i]] = bodyPoses[i];
            // 옷도 바인드 포즈에서 뼈 자리를 읽는다(옷마다 쓰는 뼈가 달라 모두 모은다).
            var outfitRest = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            foreach (var renderer in outfit.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var sources = renderer.bones;
                var poses = renderer.sharedMesh.bindposes;
                for (int i = 0; i < sources.Length && i < poses.Length; i++)
                    if (sources[i] != null)
                        outfitRest[BoneKey(sources[i].name)] = (renderer.transform.localToWorldMatrix * poses[i].inverse).GetColumn(3);
            }
            // 두 뼈대의 같은 뼈 네 개로 옷 공간 → 몸 메시 공간(자리·방향·크기)을 구한다.
            if (!RestFrame(key => bones.TryGetValue(key, out var b) && bodyBinds.TryGetValue(b, out var bind)
                    ? bind.inverse.GetColumn(3) : (Vector3?)null, out var bodyFrame)
                || !RestFrame(key => outfitRest.TryGetValue(key, out var p) ? p : (Vector3?)null, out var outfitFrame))
            {
                Debug.LogWarning("[SurvivorOutfit] 기준 자세를 찾지 못해 여행복을 입히지 못했습니다.", survivor);
                foreach (var renderer in outfit.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
                return;
            }
            var outfitToBody = bodyFrame * outfitFrame.inverse;

            foreach (var renderer in outfit.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mapped = renderer.bones;
                bool complete = mapped.Length > 0;
                for (int i = 0; complete && i < mapped.Length; i++)
                    complete = mapped[i] != null && bones.TryGetValue(BoneKey(mapped[i].name), out mapped[i]);
                for (int i = 0; complete && i < mapped.Length; i++) complete = bodyBinds.ContainsKey(mapped[i]);
                if (!complete || body.rootBone == null)
                {
                    renderer.enabled = false;
                    Debug.LogWarning($"[SurvivorOutfit] {renderer.name} 장비의 본을 연결할 수 없습니다.", survivor);
                    continue;
                }

                // 몸과 똑같은 바인드 포즈를 쓰면 FBX마다 다른 본 축과 상관없이 어떤 자세에서도 몸과 함께 움직인다.
                var mesh = UnityEngine.Object.Instantiate(renderer.sharedMesh);
                var bindposes = new Matrix4x4[mapped.Length];
                for (int i = 0; i < mapped.Length; i++)
                    bindposes[i] = bodyBinds[mapped[i]] * outfitToBody * renderer.transform.localToWorldMatrix;
                mesh.bindposes = bindposes;
                owner.meshes.Add(mesh);
                renderer.sharedMesh = mesh;
                renderer.bones = mapped;
                // 화면 밖 판정 범위도 몸 것을 쓴다(뼈가 바뀌어 옷 파일의 범위는 맞지 않음). 모자 챙만큼 넓힌다.
                renderer.rootBone = body.rootBone;
                var bounds = body.localBounds;
                bounds.Expand(bounds.size.magnitude * .15f);
                renderer.localBounds = bounds;
                byte piece = renderer.name switch
                {
                    "IslandFedora" => TravelWear.Hat,
                    "HawaiianShirt" => TravelWear.Top,
                    "CottonShorts" => TravelWear.Bottom,
                    _ => 0,
                };
                if (piece != 0) owner.pieces.Add((renderer, piece));
                renderer.enabled = false;
            }
        }
    }
}
