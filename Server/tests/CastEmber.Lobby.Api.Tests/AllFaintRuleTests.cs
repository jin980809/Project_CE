using ProjectCE.Features.HostAuthority;

namespace CastEmber.Lobby.Api.Tests;

/// <summary>전원 기절 → 아침 되돌리기를 언제 시작하는지.</summary>
public sealed class AllFaintRuleTests
{
    private const float Delay = 1.5f;

    [Fact]
    public void 모두_쓰러지고_잠깐_지나면_한_번만_시작한다()
    {
        var rule = new AllFaintRule();
        Assert.False(rule.Tick(3, 2, 0f, Delay));
        Assert.False(rule.Tick(3, 3, 10f, Delay));
        Assert.False(rule.Tick(3, 3, 11f, Delay));
        Assert.True(rule.Tick(3, 3, 11.5f, Delay));
        Assert.False(rule.Tick(3, 3, 20f, Delay));
    }

    [Fact]
    public void 모두_부활을_누를_때까지_기다린다()
    {
        var rule = new AllFaintRule();
        Assert.False(rule.Tick(2, 2, 0f, Delay, ready: false));
        Assert.False(rule.Tick(2, 2, 60f, Delay, ready: false));
        Assert.True(rule.Tick(2, 2, 61f, Delay, ready: true));
        Assert.False(rule.Tick(2, 2, 62f, Delay, ready: true));
    }

    [Fact]
    public void 혼자면_시작하지_않는다()
    {
        var rule = new AllFaintRule();
        Assert.False(rule.Tick(1, 1, 0f, Delay));
        Assert.False(rule.Tick(1, 1, 100f, Delay));
        Assert.False(rule.Tick(0, 0, 200f, Delay));
    }

    [Fact]
    public void 기다리는_사이_누가_일어나면_처음부터_다시_센다()
    {
        var rule = new AllFaintRule();
        Assert.False(rule.Tick(2, 2, 0f, Delay));
        Assert.False(rule.Tick(2, 1, 1f, Delay));
        Assert.False(rule.Tick(2, 2, 2f, Delay));
        Assert.True(rule.Tick(2, 2, 3.5f, Delay));
    }

    [Fact]
    public void 일어난_뒤_또_모두_쓰러지면_다시_시작한다()
    {
        var rule = new AllFaintRule();
        rule.Tick(2, 2, 0f, Delay);
        Assert.True(rule.Tick(2, 2, 2f, Delay));
        Assert.False(rule.Tick(2, 0, 3f, Delay));
        Assert.False(rule.Tick(2, 2, 4f, Delay));
        Assert.True(rule.Tick(2, 2, 6f, Delay));
    }
}
