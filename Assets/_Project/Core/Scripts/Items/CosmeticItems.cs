using System.Collections.Generic;
using ProjectCE.Core.Api;

namespace ProjectCE.Core
{
    /// <summary>
    /// 색·무늬만 다른 옷 아이템과 원래 옷의 짝. 능력치·입는 칸·모양은 모두 원래 옷을 따르고 겉모습만 다르다.
    /// 아이템이라서 벗어 주거나 상자에 넣어 서로 바꿔 입을 수 있고, 입은 사람이 그 색으로 보인다.
    /// 옷 id는 옷 목록(<see cref="CosmeticCatalog"/>)의 id와 같아야 한다.
    /// </summary>
    public static class CosmeticItems
    {
        private static readonly (ResourceType Original, CosmeticPart Part, (ResourceType Item, string Id)[] Variants)[] Table =
        {
            (ResourceType.IslandFedora, CosmeticPart.Hat, new[]
            {
                (ResourceType.HatRed, "Red"), (ResourceType.HatNavy, "Navy"), (ResourceType.HatWhite, "White"), (ResourceType.HatDark, "Dark"),
                (ResourceType.HatSouvenir, "Souvenir"),
            }),
            (ResourceType.HawaiianShirt, CosmeticPart.Top, new[]
            {
                (ResourceType.ShirtSunsetPalm, "SunsetPalm"), (ResourceType.ShirtNavyWave, "NavyWave"),
                (ResourceType.ShirtCreamLeaf, "CreamLeaf"), (ResourceType.ShirtMintPineapple, "MintPineapple"),
            }),
            (ResourceType.CottonShorts, CosmeticPart.Bottom, new[]
            {
                (ResourceType.ShortsNavy, "Navy"), (ResourceType.ShortsOlive, "Olive"), (ResourceType.ShortsBrick, "Brick"), (ResourceType.ShortsStripe, "Stripe"),
            }),
            (ResourceType.Sneakers, CosmeticPart.Shoes, new[]
            {
                (ResourceType.SneakersWhite, "White"), (ResourceType.SneakersBlack, "Black"), (ResourceType.SneakersRed, "Red"), (ResourceType.SneakersNavy, "Navy"),
            }),
        };

        private static readonly Dictionary<ResourceType, (ResourceType Original, CosmeticPart Part, string Id)> ByItem = Index();

        private static Dictionary<ResourceType, (ResourceType, CosmeticPart, string)> Index()
        {
            var index = new Dictionary<ResourceType, (ResourceType, CosmeticPart, string)>();
            foreach (var (original, part, variants) in Table)
            {
                index.Add(original, (original, part, ""));
                foreach (var (item, id) in variants) index.Add(item, (original, part, id));
            }
            return index;
        }

        /// <summary>색 옷이면 원래 옷, 아니면 그대로. "이 옷인가"를 볼 때는 이 값으로 비교한다.</summary>
        public static ResourceType Original(ResourceType item) => ByItem.TryGetValue(item, out var found) ? found.Original : item;

        /// <summary>그 아이템이 어느 부위의 어떤 색인지. 원래 옷이면 id가 빈 문자열, 옷이 아니면 false.</summary>
        public static bool TryGet(ResourceType item, out CosmeticPart part, out string id)
        {
            bool known = ByItem.TryGetValue(item, out var found);
            part = found.Part;
            id = found.Id ?? "";
            return known;
        }

        /// <summary>그 부위·색의 아이템. 모르는 색(지워졌거나 다른 버전)이면 원래 옷.</summary>
        public static ResourceType ItemOf(CosmeticPart part, string id)
        {
            foreach (var row in Table)
            {
                if (row.Part != part) continue;
                foreach (var (item, variantId) in row.Variants)
                    if (variantId == id) return item;
                return row.Original;
            }
            return default;
        }

        /// <summary>
        /// 처음 섬에 올 때 원래 옷 대신 입을 것: 대기실에서 고른 색의 옷. 벗기를 골랐으면 false(입지도 받지도 않는다).
        /// 로그인하지 않았으면 원래 옷 그대로.
        /// </summary>
        public static bool TryChosen(ResourceType original, out ResourceType item)
        {
            item = original;
            if (!TryGet(original, out var part, out _)) return true;
            string id = CharacterLook.FromJson(LobbyApi.Current.Me?.Appearance).Get(part);
            item = ItemOf(part, id);
            return id != CharacterLook.Bare;
        }

        /// <summary>입고 있는 것들(ResourceType 번호, 빈 칸은 -1)의 겉모습.</summary>
        public static CharacterLook LookOf(int[] worn)
        {
            var look = default(CharacterLook);
            if (worn == null) return look;
            foreach (int type in worn)
                if (type >= 0 && TryGet((ResourceType)type, out var part, out var id) && id.Length > 0)
                    look = look.With(part, id);
            return look;
        }
    }
}
