using ProjectCE.Core;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>선착장 기념품점: 도구를 하나 사면 다른 것 하나, 소모품만 사면 3~4개.</summary>
public class SouvenirShopTests
{
    private static SouvenirShop.Ware Ware(ResourceType item) => SouvenirShop.Wares.Single(w => w.Item == item);

    private static int BuyAll(ResourceType item)
    {
        SouvenirShop.Open();
        int n = 0;
        while (SouvenirShop.Buy(Ware(item))) n++;
        return n;
    }

    [Fact]
    public void Money_allows_three_or_four_consumables()
    {
        Assert.Equal(3, BuyAll(ResourceType.BottlePureWater));
        Assert.Equal(4, BuyAll(ResourceType.ChocoBar));
    }

    [Theory]
    [InlineData(ResourceType.SwissKnife)]
    [InlineData(ResourceType.TinPot)]
    [InlineData(ResourceType.FryingPan)]
    public void Tool_leaves_money_for_exactly_one_more(ResourceType tool)
    {
        foreach (var other in SouvenirShop.Wares.Where(w => w.Item != ResourceType.SwissKnife && w.Item != ResourceType.TinPot && w.Item != ResourceType.FryingPan))
        {
            SouvenirShop.Open();
            Assert.True(SouvenirShop.Buy(Ware(tool)));
            Assert.False(SouvenirShop.Buy(Ware(tool)));
            Assert.True(SouvenirShop.Buy(other));
            Assert.All(SouvenirShop.Wares, w => Assert.False(SouvenirShop.Buy(w)));
        }
    }

    [Fact]
    public void Bought_items_are_handed_out_once()
    {
        SouvenirShop.Open();
        SouvenirShop.Buy(Ware(ResourceType.HatSouvenir));
        SouvenirShop.Buy(Ware(ResourceType.ChocoBar));
        Assert.Equal(new[] { ResourceType.HatSouvenir, ResourceType.ChocoBar }, SouvenirShop.TakeAll());
        Assert.Empty(SouvenirShop.TakeAll());
        Assert.Equal(SouvenirShop.StartMoney, SouvenirShop.Money);
    }
}
