using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    sealed class WatercraftGhost : MonoBehaviour
    {
        Material material;

        public static GameObject Create(string name, float scale = 1f)
        {
            var root = new GameObject(name + " preview");
            var ghost = root.AddComponent<WatercraftGhost>();
            ghost.material = CampfireBuilder.MakeTransparent(RuntimeMaterials.Lit);
            var model = WorldPropModels.Load(name);
            if (model != null) WorldPropModels.Create(model, root.transform, ghost.material).localScale *= scale;
            return root;
        }

        public static void ColorGhost(GameObject root, Color color) => root.GetComponent<WatercraftGhost>().material.color = color;

        void OnDestroy() => Destroy(material);
    }
}
