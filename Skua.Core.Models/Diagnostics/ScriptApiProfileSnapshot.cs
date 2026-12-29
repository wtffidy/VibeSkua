namespace Skua.Core.Models.Diagnostics;

/// <summary>
/// Aggregated timing and frequency metrics for one script-originated Flash API operation.
/// </summary>
public sealed record ScriptApiProfileSnapshot(
    string ScriptName,
    string Operation,
    long Calls,
    double CallsPerSecond,
    double AverageMilliseconds,
    double MaximumMilliseconds,
    long SlowCalls,
    long Errors,
    DateTimeOffset LastCalled);
