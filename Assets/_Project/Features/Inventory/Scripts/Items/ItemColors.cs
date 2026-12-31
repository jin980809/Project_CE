using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>아이콘·모델이 없어서 가방 칸과 바닥 물건을 이 색으로 구분합니다.</summary>
    public static class ItemColors
    {
        public static Color Of(ResourceType type)
        {
            if (RawMeatColors.TryGet(type, out var raw)) return raw;
            switch (type)
            {
                case ResourceType.Wood: return new Color(.55f, .36f, .2f);
                case ResourceType.Stone: return new Color(.55f, .55f, .53f);
                case ResourceType.Cloth: return new Color(.86f, .82f, .7f);
                case ResourceType.Herb: return new Color(.3f, .62f, .25f);
                case ResourceType.StoneAxe: return new Color(.42f, .5f, .58f);
                case ResourceType.StonePickaxe: return new Color(.5f, .45f, .6f);
                case ResourceType.BedKit: return new Color(.52f, .58f, .24f);
                case ResourceType.Bandage: return new Color(.95f, .95f, .92f);
                case ResourceType.Torch: return new Color(.95f, .55f, .18f);
                case ResourceType.Arrow: return new Color(.75f, .68f, .5f);
                case ResourceType.Bow: return new Color(.62f, .45f, .28f);
                case ResourceType.Meat: return new Color(.78f, .27f, .25f);
                case ResourceType.SmallMeat: return new Color(.85f, .4f, .38f);
                case ResourceType.Hide: return new Color(.6f, .45f, .32f);
                case ResourceType.Feather: return new Color(.9f, .9f, .85f);
                case ResourceType.RoastMeat: return new Color(.55f, .32f, .15f);
                case ResourceType.SmallRoastMeat: return new Color(.62f, .4f, .2f);
                case ResourceType.BurntMeat: return new Color(.15f, .11f, .09f);
                case ResourceType.SpoiledFood: return new Color(.42f, .43f, .24f);
                case ResourceType.CampfireKit: return new Color(.8f, .38f, .15f);
                case ResourceType.StonePot: return new Color(.46f, .47f, .45f);
                case ResourceType.Spear: return new Color(.6f, .52f, .4f);
                case ResourceType.FishingRod: return new Color(.66f, .5f, .3f);
                case ResourceType.Shovel: return new Color(.52f, .5f, .46f);
                case ResourceType.Hoe: return new Color(.5f, .48f, .44f);
                case ResourceType.CarrotSeed: return new Color(.86f, .62f, .36f);
                case ResourceType.TomatoSeed: return new Color(.86f, .5f, .44f);
                case ResourceType.PotatoSeed: return new Color(.7f, .6f, .42f);
                case ResourceType.Carrot: return new Color(.94f, .48f, .12f);
                case ResourceType.Tomato: return new Color(.86f, .16f, .12f);
                case ResourceType.Potato: return new Color(.76f, .6f, .36f);
                case ResourceType.TroughKit: return new Color(.5f, .36f, .22f);
                case ResourceType.Lasso: return new Color(.74f, .6f, .36f);
                case ResourceType.CaughtRabbit: return new Color(.72f, .66f, .58f);
                case ResourceType.CaughtChicken: return new Color(.92f, .84f, .66f);
                case ResourceType.CaughtDeer: return new Color(.62f, .42f, .26f);
                case ResourceType.BoardKit: return new Color(.66f, .5f, .32f);
                case ResourceType.DoorKit: return new Color(.56f, .4f, .25f);
                case ResourceType.HousePlan: return new Color(.86f, .8f, .62f);
                case ResourceType.Twig: return new Color(.5f, .38f, .22f);
                case ResourceType.Rope: return new Color(.74f, .64f, .42f);
                case ResourceType.Fish: return new Color(.55f, .66f, .74f);
                case ResourceType.RoastFish: return new Color(.72f, .5f, .28f);
                case ResourceType.Bowl: return new Color(.48f, .33f, .2f);
                case ResourceType.SeaWater: return new Color(.16f, .42f, .5f);
                case ResourceType.PondWater: return new Color(.36f, .55f, .42f);
                case ResourceType.BoiledWater: return new Color(.55f, .78f, .9f);
                case ResourceType.PureWater: return new Color(.78f, .92f, 1f);
                case ResourceType.Coconut: return new Color(.42f, .28f, .16f);
                case ResourceType.CoconutFlesh: return new Color(.95f, .93f, .86f);
                case ResourceType.CoconutShell: return new Color(.4f, .25f, .14f);
                case ResourceType.ShellSeaWater: return new Color(.2f, .38f, .42f);
                case ResourceType.ShellPondWater: return new Color(.38f, .5f, .36f);
                case ResourceType.ShellBoiledWater: return new Color(.52f, .7f, .78f);
                case ResourceType.ShellPureWater: return new Color(.74f, .88f, .95f);
                case ResourceType.ShellMedicalSaline: return new Color(.66f, .76f, .74f);
                case ResourceType.SwissKnife: return new Color(.72f, .12f, .1f);
                case ResourceType.TinPot: return new Color(.68f, .7f, .71f);
                case ResourceType.FryingPan: return new Color(.2f, .2f, .22f);
                case ResourceType.ChocoBar: return new Color(.38f, .2f, .12f);
                case ResourceType.Bottle: return new Color(.84f, .9f, .92f);
                case ResourceType.BottleSeaWater: return new Color(.18f, .46f, .58f);
                case ResourceType.BottlePondWater: return new Color(.38f, .58f, .36f);
                case ResourceType.BottleBoiledWater: return new Color(.48f, .76f, .9f);
                case ResourceType.BottlePureWater: return new Color(.68f, .9f, 1f);
                case ResourceType.BottleMedicalSaline: return new Color(.66f, .8f, .76f);
                case ResourceType.Soil: return new Color(.42f, .29f, .18f);
                case ResourceType.Salt: return new Color(.95f, .95f, .97f);
                case ResourceType.DistillKit: return new Color(.6f, .48f, .32f);
                case ResourceType.Berry: return new Color(.82f, .18f, .3f);
                case ResourceType.PoisonBerry: return new Color(.45f, .2f, .6f);
                case ResourceType.Banana: return new Color(.96f, .8f, .2f);
                default: return Color.white;
            }
        }
    }
}
