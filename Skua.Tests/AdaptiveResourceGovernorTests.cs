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
    }

    [Fact]
    public void Elevated_pressure_requires_three_consecutive_samples()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample sample = new(80, 84);

        Assert.False(governor.Update(sample));
        Assert.False(governor.Update(sample));
        Assert.True(governor.Update(sample));

        Assert.Equal(ResourcePressureLevel.Elevated, governor.Level);
        Assert.Equal(AdaptiveResourceGovernor.ElevatedFpsLimit, governor.FpsLimit);
    }

    [Fact]
    public void Memory_pressure_alone_triggers_the_elevated_limit()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample sample = new(40, 85);

        Assert.False(governor.Update(sample));
        Assert.False(governor.Update(sample));
        Assert.True(governor.Update(sample));

        Assert.Equal(ResourcePressureLevel.Elevated, governor.Level);
        Assert.Equal(AdaptiveResourceGovernor.ElevatedFpsLimit, governor.FpsLimit);
    }

    [Fact]
    public void Critical_pressure_escalates_an_elevated_governor_after_two_samples()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample elevated = new(80, 84);
        governor.Update(elevated);
        governor.Update(elevated);
        governor.Update(elevated);

        SystemResourceSample critical = new(93, 90);
        Assert.False(governor.Update(critical));
        Assert.True(governor.Update(critical));

        Assert.Equal(ResourcePressureLevel.Critical, governor.Level);
        Assert.Equal(AdaptiveResourceGovernor.CriticalFpsLimit, governor.FpsLimit);
    }

    [Fact]
    public void Critical_pressure_requires_two_consecutive_samples()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample sample = new(94, 90);

        Assert.False(governor.Update(sample));
        Assert.True(governor.Update(sample));

        Assert.Equal(ResourcePressureLevel.Critical, governor.Level);
        Assert.Equal(AdaptiveResourceGovernor.CriticalFpsLimit, governor.FpsLimit);
    }

    [Fact]
    public void Critical_pressure_recovers_to_elevated_before_normal()
    {
        AdaptiveResourceGovernor governor = new();
        governor.Update(new SystemResourceSample(95, 94));
        governor.Update(new SystemResourceSample(95, 94));
        SystemResourceSample recovery = new(84, 87);

        Assert.False(governor.Update(recovery));
        Assert.False(governor.Update(recovery));
        Assert.False(governor.Update(recovery));
        Assert.True(governor.Update(recovery));
        Assert.Equal(ResourcePressureLevel.Elevated, governor.Level);
        Assert.Equal(AdaptiveResourceGovernor.ElevatedFpsLimit, governor.FpsLimit);
    }

    [Fact]
    public void Elevated_pressure_requires_five_low_samples_to_recover()
    {
        AdaptiveResourceGovernor governor = new();
        SystemResourceSample elevated = new(80, 84);
        governor.Update(elevated);
        governor.Update(elevated);
        governor.Update(elevated);
        SystemResourceSample recovery = new(70, 78);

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

        Assert.False(governor.Update(new SystemResourceSample(82, 70)));
        Assert.False(governor.Update(new SystemResourceSample(65, 70)));
        Assert.False(governor.Update(new SystemResourceSample(82, 70)));
        Assert.False(governor.Update(new SystemResourceSample(65, 70)));
        Assert.Equal(ResourcePressureLevel.Normal, governor.Level);
    }

    [Fact]
    public void Reset_clears_the_pressure_level_and_pending_samples()
    {
        AdaptiveResourceGovernor governor = new();
        governor.Update(new SystemResourceSample(80, 84));
        governor.Update(new SystemResourceSample(80, 84));
        governor.Update(new SystemResourceSample(80, 84));
        Assert.Equal(ResourcePressureLevel.Elevated, governor.Level);

        Assert.True(governor.Reset());
        Assert.False(governor.Reset());
        Assert.Equal(ResourcePressureLevel.Normal, governor.Level);
        Assert.Null(governor.FpsLimit);
        Assert.False(governor.Update(new SystemResourceSample(65, 70)));
    }
}
