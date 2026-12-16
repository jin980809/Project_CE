using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 캐릭터 모델에 고른 꾸미기 옷을 입힌다. 모델·뼈대·옷 보이기/숨기기는 건드리지 않고 머터리얼만 바꾼다.
    /// 옷·신발이 다 만들어진 모델에 <see cref="Dress"/>를 부른다. 여러 번 불러도 항상 원래 머터리얼에서 다시 고른다.
    /// </summary>
    public sealed class CharacterDresser : MonoBehaviour
    {
        // 갈아 끼우면 원래 이름을 알 수 없게 되므로 처음 머터리얼을 기억해 둔다.
        private readonly List<(Renderer Renderer, Material[] Originals)> _renderers = new List<(Renderer, Material[])>();

        public static void Dress(GameObject model, CharacterLook look)
        {
            if (model == null)
            {
                return;
            }

            if (!model.TryGetComponent(out CharacterDresser dresser))
            {
                dresser = model.AddComponent<CharacterDresser>();
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    dresser._renderers.Add((renderer, renderer.sharedMaterials));
                }
            }

            dresser.Apply(look);
        }

        private void Apply(CharacterLook look)
        {
            var swaps = new Dictionary<string, Material>();
            var catalog = CosmeticCatalog.Current;
            for (var i = 0; catalog != null && i < CharacterLook.PartCount; i++)
            {
                var part = (CosmeticPart)i;
                var option = catalog.Find(part, look.Get(part));
                if (option == null)
                {
                    continue;
                }

                foreach (var swap in option.Swaps)
                {
                    if (swap.Material != null)
                    {
                        swaps[swap.Source] = swap.Material;
                    }
                }
            }

            foreach (var (renderer, originals) in _renderers)
            {
                if (renderer == null)
                {
                    continue;
                }

                var materials = (Material[])originals.Clone();
                for (var i = 0; i < materials.Length; i++)
                {
                    if (materials[i] != null && swaps.TryGetValue(materials[i].name, out var replacement))
                    {
                        materials[i] = replacement;
                    }
                }

                renderer.sharedMaterials = materials;
            }
        }
    }
}
