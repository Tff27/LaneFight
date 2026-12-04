using LaneFight.Core.Math;

namespace LaneFight.Core.Tests;

public class RngTests
{
    [Fact]
    public void SameSeed_ProducesSameSequence()
    {
        Rng first = new Rng(123u);
        Rng second = new Rng(123u);

        for (int i = 0; i < 1000; i++)
        {
            Assert.Equal(first.NextUInt(), second.NextUInt());
        }
    }

    [Fact]
    public void DifferentSeed_ProducesDifferentSequence()
    {
        Rng first = new Rng(1u);
        Rng second = new Rng(2u);

        Assert.NotEqual(first.NextUInt(), second.NextUInt());
    }

    [Fact]
    public void ZeroSeed_IsRemapped()
    {
        Rng rng = new Rng(0u);

        Assert.NotEqual(0u, rng.State);
    }

    [Fact]
    public void NextInt_StaysBelowBound()
    {
        Rng rng = new Rng(7u);

        for (int i = 0; i < 1000; i++)
        {
            Assert.InRange(rng.NextInt(7), 0, 6);
        }
    }

    [Fact]
    public void NextFloat_StaysInUnitInterval()
    {
        Rng rng = new Rng(7u);

        for (int i = 0; i < 1000; i++)
        {
            Assert.InRange(rng.NextFloat(), 0f, 1f);
        }
    }
}
