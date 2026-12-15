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
            var sourceBones = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var source in outfit.GetComponentsInChildren<Transform>())
                sourceBones[BoneKey(source.name)] = source;

            if (sourceBones.TryGetValue("Hips", out var sourceHips) && sourceBones.TryGetValue("Head", out var sourceHead)
                && bones.TryGetValue("Hips", out var hips) && bones.TryGetValue("Head", out var head))
            {
                float sourceHeight = Vector3.Distance(sourceHips.position, sourceHead.position);
                if (sourceHeight > .001f)
                {
                    outfit.transform.localScale *= Vector3.Distance(hips.position, head.position) / sourceHeight;
                    outfit.transform.position += hips.position - sourceHips.position;
                }
            }

            foreach (var renderer in outfit.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mapped = renderer.bones;
                bool complete = mapped.Length > 0;
                for (int i = 0; complete && i < mapped.Length; i++)
                    complete = mapped[i] != null && bones.TryGetValue(BoneKey(mapped[i].name), out mapped[i]);
                if (!complete || renderer.rootBone == null || !bones.TryGetValue(BoneKey(renderer.rootBone.name), out var root))
                {
                    renderer.enabled = false;
                    Debug.LogWarning($"[SurvivorOutfit] {renderer.name} 장비의 본을 연결할 수 없습니다.", survivor);
                    continue;
                }

                // FBX 재내보내기로 생긴 로컬 본 축 차이를 기존 캐릭터의 바인드 포즈에 맞춘다.
                var mesh = UnityEngine.Object.Instantiate(renderer.sharedMesh);
                var bindposes = new Matrix4x4[mapped.Length];
                for (int i = 0; i < mapped.Length; i++)
                    bindposes[i] = mapped[i].worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                mesh.bindposes = bindposes;
                owner.meshes.Add(mesh);
                renderer.sharedMesh = mesh;
                renderer.bones = mapped;
                renderer.rootBone = root;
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
