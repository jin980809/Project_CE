using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>색 옷 아이템(<see cref="CosmeticItems"/>)의 아이콘. 대기실 옷 고르기와 같은 그림을 쓴다.</summary>
    public static class CosmeticIcons
    {
        /// <summary>색 옷이 아니면 null(원래 아이콘을 쓴다).</summary>
        public static Texture2D Of(ResourceType item)
        {
            if (!CosmeticItems.TryGet(item, out var part, out var id) || id.Length == 0) return null;
            var catalog = CosmeticCatalog.Current;
            return catalog != null ? catalog.Find(part, id)?.Icon as Texture2D : null;
        }
    }
}
