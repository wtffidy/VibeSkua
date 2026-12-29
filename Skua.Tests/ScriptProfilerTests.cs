using Skua.Core.Models.Diagnostics;
using Skua.Core.Services;

namespace Skua.Tests;

public sealed class ScriptProfilerTests
{
    [Fact]
    public async Task Script_profiler_is_disabled_by_default()
    {
        await using DiagnosticsService diagnostics = new();

        Assert.False(diagnostics.ScriptProfilerEnabled);
        diagnostics.RecordScriptApiCall("Farm.cs", "getGameObject: world.map", 10, false);

        Assert.Empty(diagnostics.GetRecentScriptApiProfiles());
    }

    [Fact]
    public async Task Script_profiler_aggregates_calls_and_marks_slow_and_failed_operations()
    {
        await using DiagnosticsService diagnostics = new();
        diagnostics.SetScriptProfilerEnabled(true);

        diagnostics.RecordScriptApiCall("Farm.cs", "getGameObject: world.map", 100, false);
        diagnostics.RecordScriptApiCall("Farm.cs", "getGameObject: world.map", 300, true);

        ScriptApiProfileSnapshot profile = Assert.Single(diagnostics.GetRecentScriptApiProfiles());

        Assert.Equal("Farm.cs", profile.ScriptName);
        Assert.Equal("getGameObject: world.map", profile.Operation);
        Assert.Equal(2, profile.Calls);
        Assert.True(profile.CallsPerSecond > 0);
        Assert.Equal(200, profile.AverageMilliseconds);
        Assert.Equal(300, profile.MaximumMilliseconds);
        Assert.Equal(1, profile.SlowCalls);
        Assert.Equal(1, profile.Errors);
        Assert.NotEqual(default, profile.LastCalled);
    }

    [Fact]
    public async Task Disabling_the_profiler_stops_collecting_without_erasing_existing_metrics()
    {
        await using DiagnosticsService diagnostics = new();
        diagnostics.SetScriptProfilerEnabled(true);
        diagnostics.RecordScriptApiCall("Farm.cs", "getGameObject: world.map", 10, false);

        diagnostics.SetScriptProfilerEnabled(false);
        diagnostics.RecordScriptApiCall("Farm.cs", "getGameObject: world.map", 10, false);

        ScriptApiProfileSnapshot profile = Assert.Single(diagnostics.GetRecentScriptApiProfiles());
        Assert.Equal(1, profile.Calls);
    }

    [Fact]
    public async Task Profiler_keeps_a_bounded_number_of_unique_operations()
    {
        await using DiagnosticsService diagnostics = new();
        diagnostics.SetScriptProfilerEnabled(true);

        for (int i = 0; i < 300; i++)
            diagnostics.RecordScriptApiCall("Farm.cs", $"getGameObject: path-{i}", 1, false);

        Assert.Equal(256, diagnostics.GetRecentScriptApiProfiles().Count);
    }

    [Fact]
    public async Task Clearing_the_profiler_removes_all_recorded_operations()
    {
        await using DiagnosticsService diagnostics = new();
        diagnostics.SetScriptProfilerEnabled(true);
        diagnostics.RecordScriptApiCall("Farm.cs", "getGameObject: world.map", 10, false);

        diagnostics.ClearScriptApiProfiles();

        Assert.Empty(diagnostics.GetRecentScriptApiProfiles());
        Assert.True(diagnostics.ScriptProfilerEnabled);
    }
}
