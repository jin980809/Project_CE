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

        public static void Wear(GameObject survivor)
        {
            if (survivor.transform.Find(ObjectName) != null) return;
            var meshes = new List<Mesh>();
            var bound = new List<SkinnedMeshRenderer>();
            var outfit = SurvivorSkin.Bind(survivor, ResourcePath, ObjectName, meshes, bound);
            if (outfit == null) return;
            var owner = outfit.AddComponent<SurvivorOutfit>();
            owner.meshes.AddRange(meshes);
            foreach (var renderer in bound)
            {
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
