using Skua.Core.Utils;

namespace Skua.Tests;

public sealed class AdaptiveResourceGovernorTests
{
    [Fact]
    public void Normal_pressure_does_not_limit_fps()
    {
        AdaptiveResourceGovernor governor = new();

        Assert.False(governor.Update(new SystemResourceSample(65, 70)));
        Assert.Equal(ResourcePressureLevel.Normal, governor.Level);
        Assert.Null(governor.FpsLimit);
        Assert.False(governor.IsHeadless);
    }

    [Theory]
    [InlineData(75, 20)]
    [InlineData(20, 75)]
    public void Pressure_at_75_percent_uses_the_30_fps_tier(int cpu, int memory)
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample sample = new(cpu, memory);

        Assert.False(governor.Update(sample));
        Assert.False(governor.Update(sample));
        Assert.True(governor.Update(sample));

        Assert.Equal(ResourcePressureLevel.Elevated, governor.Level);
        Assert.Equal(AdaptiveResourceGovernor.ElevatedFpsLimit, governor.FpsLimit);
    }

    [Theory]
    [InlineData(85, 20)]
    [InlineData(20, 85)]
    public void Pressure_at_85_percent_uses_the_15_fps_tier(int cpu, int memory)
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample sample = new(cpu, memory);

        Assert.False(governor.Update(sample));
        Assert.True(governor.Update(sample));

        Assert.Equal(ResourcePressureLevel.Critical, governor.Level);
        Assert.Equal(AdaptiveResourceGovernor.CriticalFpsLimit, governor.FpsLimit);
        Assert.False(governor.IsHeadless);
    }

    [Theory]
    [InlineData(90, 40)]
    [InlineData(40, 90)]
    public void Pressure_at_90_percent_enters_headless_mode(int cpu, int memory)
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample sample = new(cpu, memory);

        Assert.False(governor.Update(sample));
        Assert.True(governor.Update(sample));

        Assert.Equal(ResourcePressureLevel.Headless, governor.Level);
        Assert.True(governor.IsHeadless);
        Assert.Null(governor.FpsLimit);
    }

    [Fact]
    public void Critical_pressure_escalates_an_elevated_governor_after_two_samples()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample elevated = new(75, 20);
        governor.Update(elevated);
        governor.Update(elevated);
        governor.Update(elevated);

        SystemResourceSample critical = new(85, 20);
        Assert.False(governor.Update(critical));
        Assert.True(governor.Update(critical));

        Assert.Equal(ResourcePressureLevel.Critical, governor.Level);
        Assert.Equal(AdaptiveResourceGovernor.CriticalFpsLimit, governor.FpsLimit);
    }

    [Fact]
    public void Critical_pressure_escalates_directly_to_headless()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample critical = new(85, 20);
        governor.Update(critical);
        governor.Update(critical);

        SystemResourceSample headless = new(90, 20);
        Assert.False(governor.Update(headless));
        Assert.True(governor.Update(headless));

        Assert.Equal(ResourcePressureLevel.Headless, governor.Level);
        Assert.True(governor.IsHeadless);
    }

    [Fact]
    public void Headless_recovers_to_the_15_fps_tier_after_four_samples_below_88_percent()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample headless = new(90, 20);
        governor.Update(headless);
        governor.Update(headless);
        SystemResourceSample recovery = new(87, 20);

        for (int i = 0; i < 3; i++)
            Assert.False(governor.Update(recovery));

        Assert.True(governor.Update(recovery));
        Assert.Equal(ResourcePressureLevel.Critical, governor.Level);
        Assert.False(governor.IsHeadless);
        Assert.Equal(AdaptiveResourceGovernor.CriticalFpsLimit, governor.FpsLimit);
    }

    [Fact]
    public void Critical_pressure_recovers_to_elevated_before_normal()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample critical = new(85, 20);
        governor.Update(critical);
        governor.Update(critical);
        SystemResourceSample recovery = new(82, 20);

        for (int i = 0; i < 3; i++)
            Assert.False(governor.Update(recovery));

        Assert.True(governor.Update(recovery));
        Assert.Equal(ResourcePressureLevel.Elevated, governor.Level);
        Assert.Equal(AdaptiveResourceGovernor.ElevatedFpsLimit, governor.FpsLimit);
    }

    [Fact]
    public void Elevated_pressure_recovers_to_normal_after_five_samples_at_or_below_70_percent()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample elevated = new(75, 20);
        governor.Update(elevated);
        governor.Update(elevated);
        governor.Update(elevated);
        SystemResourceSample recovery = new(70, 20);

        for (int i = 0; i < 4; i++)
            Assert.False(governor.Update(recovery));

        Assert.True(governor.Update(recovery));
        Assert.Equal(ResourcePressureLevel.Normal, governor.Level);
        Assert.Null(governor.FpsLimit);
    }

    [Fact]
    public void Brief_pressure_spikes_do_not_accumulate_across_normal_samples()
    {
        AdaptiveResourceGovernor governor = new();

        Assert.False(governor.Update(new SystemResourceSample(76, 40)));
        Assert.False(governor.Update(new SystemResourceSample(65, 40)));
        Assert.False(governor.Update(new SystemResourceSample(76, 40)));
        Assert.False(governor.Update(new SystemResourceSample(65, 40)));
        Assert.Equal(ResourcePressureLevel.Normal, governor.Level);
    }

    [Fact]
    public void Invalid_samples_do_not_change_the_current_level()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample elevated = new(75, 20);
        governor.Update(elevated);
        governor.Update(elevated);
        governor.Update(elevated);

        Assert.False(governor.Update(new SystemResourceSample(101, 20)));
        Assert.False(governor.Update(new SystemResourceSample(20, -1)));
        Assert.Equal(ResourcePressureLevel.Elevated, governor.Level);
    }

    [Fact]
    public void Reset_clears_headless_pressure_and_pending_samples()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample headless = new(90, 20);
        governor.Update(headless);
        governor.Update(headless);
        Assert.True(governor.IsHeadless);

        Assert.True(governor.Reset());
        Assert.False(governor.Reset());
        Assert.Equal(ResourcePressureLevel.Normal, governor.Level);
        Assert.Null(governor.FpsLimit);
        Assert.False(governor.IsHeadless);
    }
}
