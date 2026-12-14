using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>월드 프랍 외형. 충돌체와 상호작용은 설치 코드에서 구성한다.</summary>
    public static class WorldPropModels
    {
        public static GameObject Load(string name) => Resources.Load<GameObject>("WorldProps/" + name);

        public static Transform Create(string name, Transform parent)
        {
            var prefab = Load(name);
            return prefab != null ? Create(prefab, parent) : null;
        }

        public static Transform Create(GameObject prefab, Transform parent, Material preview = null)
        {
            var model = Object.Instantiate(prefab, parent, false);
            model.name = prefab.name;
            if (preview != null)
                foreach (var renderer in model.GetComponentsInChildren<Renderer>())
                    SetPreviewMaterial(renderer, preview);
            return model.transform;
        }

        public static void SetPreviewMaterial(Renderer renderer, Material material)
        {
            PreviewSource.Keep(renderer);
            var slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++) slots[i] = material;
            renderer.sharedMaterials = slots;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}

