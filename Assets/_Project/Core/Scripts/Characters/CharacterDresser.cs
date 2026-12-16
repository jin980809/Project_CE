using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 캐릭터 모델에 고른 꾸미기 옷을 입힌다. 모델·뼈대·옷 보이기/숨기기는 건드리지 않고 머터리얼만 바꾼다.
    /// 여러 번 불러도 항상 원래 머터리얼에서 다시 고른다. 섬에서는 신발이 몸보다 늦게 생기므로, 신발이 생긴 뒤 <see cref="Dress"/>를 다시 부르면 신발도 입힌다.
    /// 꾸밀 수 있는 옷·신발만 다룬다. 손에 든 도구처럼 같은 모델에 붙은 다른 것은 건드리지 않는다.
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
            }

            dresser.FindNew();
            dresser.Apply(look);
        }

        /// <summary>손에 들거나 바닥에 놓인 옷 모델에 그 아이템의 색을 입힌다. 색 옷이 아니면 아무것도 하지 않는다.</summary>
        public static void DressItem(GameObject model, ResourceType item)
        {
            if (CosmeticItems.TryGet(item, out var part, out var id) && id.Length > 0)
            {
                Dress(model, default(CharacterLook).With(part, id));
            }
        }

        // 아직 모르는 옷·신발을 찾아 원래 머터리얼과 함께 적어 둔다. 이미 갈아 끼운 것은 원래 이름이 아니라서 다시 잡히지 않는다.
        private void FindNew()
        {
            var catalog = CosmeticCatalog.Current;
            if (catalog == null)
            {
                return;
            }

            _renderers.RemoveAll(r => r.Renderer == null);
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (_renderers.Exists(r => r.Renderer == renderer))
                {
                    continue;
                }

                var materials = renderer.sharedMaterials;
                foreach (var material in materials)
                {
                    if (material != null && catalog.IsReplaceable(material.name))
                    {
                        _renderers.Add((renderer, materials));
                        break;
                    }
                }
            }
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
