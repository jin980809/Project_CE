using ProjectCE.Core;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>선착장 기념품점: 돈은 모두가 함께 쓰고, 산 것은 산 사람이 섬에서 받는다.</summary>
public class SouvenirShopTests
{
    private static int Ware(ResourceType item) => SouvenirShop.Wares.ToList().FindIndex(w => w.Item == item);

    private static int BuyAll(ResourceType item)
    {
        var purse = new SouvenirPurse();
        int n = 0;
        while (purse.Buy(1, Ware(item))) n++;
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
            var purse = new SouvenirPurse();
            Assert.True(purse.Buy(1, Ware(tool)));
            Assert.False(purse.Buy(1, Ware(tool)));
            Assert.True(purse.Buy(1, Ware(other.Item)));
            for (int i = 0; i < SouvenirShop.Wares.Count; i++) Assert.False(purse.Buy(1, i));
        }
    }

    [Fact]
    public void Money_is_shared_but_items_belong_to_the_buyer()
    {
        var purse = new SouvenirPurse();
        Assert.True(purse.Buy(1, Ware(ResourceType.SwissKnife)));
        // 남은 돈 4,000원으로는 두 번째 사람도 도구를 못 산다.
        Assert.False(purse.Buy(2, Ware(ResourceType.TinPot)));
        Assert.True(purse.Buy(2, Ware(ResourceType.HatSouvenir)));
        Assert.Equal(0, purse.Money);
        Assert.Equal(new[] { ResourceType.SwissKnife }, purse.Of(1));
        Assert.Equal(new[] { ResourceType.HatSouvenir }, purse.Of(2));
    }

    [Fact]
    public void Leaving_before_departure_refunds_the_team()
    {
        var purse = new SouvenirPurse();
        purse.Buy(1, Ware(ResourceType.ChocoBar));
        purse.Buy(2, Ware(ResourceType.TinPot));
        Assert.True(purse.Leave(2));
        Assert.False(purse.Leave(2));
        Assert.Equal(SouvenirShop.StartMoney - 2500, purse.Money);
        Assert.Empty(purse.Of(2));
        Assert.Single(purse.Of(1));
    }

    [Fact]
    public void Unknown_ware_is_refused()
    {
        var purse = new SouvenirPurse();
        Assert.False(purse.Buy(1, -1));
        Assert.False(purse.Buy(1, SouvenirShop.Wares.Count));
        Assert.Equal(SouvenirShop.StartMoney, purse.Money);
    }

    [Fact]
    public void Wares_fit_the_shelves() => Assert.True(SouvenirShop.Wares.Count <= SouvenirShop.Slots);

    [Fact]
    public void Bought_items_are_handed_out_once()
    {
        SouvenirShop.Set(3500, new[] { ResourceType.HatSouvenir, ResourceType.ChocoBar });
        Assert.Equal(new[] { ResourceType.HatSouvenir, ResourceType.ChocoBar }, SouvenirShop.TakeAll());
        Assert.Empty(SouvenirShop.TakeAll());
        Assert.Equal(SouvenirShop.StartMoney, SouvenirShop.Money);
    }
}
