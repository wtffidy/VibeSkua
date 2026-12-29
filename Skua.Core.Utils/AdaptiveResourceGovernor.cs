namespace Skua.Core.Utils;

/// <summary>The rendering pressure level selected by the adaptive resource governor.</summary>
public enum ResourcePressureLevel
{
    Normal,
    Elevated,
    Critical,
    Headless
}

/// <summary>
/// Adapts visible-client rendering to sustained machine-wide CPU or physical-memory pressure. Escalation and recovery
/// use separate thresholds and consecutive samples to avoid rapid changes when resource use fluctuates.
/// </summary>
public sealed class AdaptiveResourceGovernor
{
    public const int ElevatedFpsLimit = 30;
    public const int CriticalFpsLimit = 15;

    public const int ElevatedPressureThreshold = 75;
    public const int CriticalPressureThreshold = 85;
    public const int HeadlessPressureThreshold = 90;

    private const int ElevatedRecoveryThreshold = 70;
    private const int CriticalRecoveryThreshold = 82;
    private const int HeadlessRecoveryThreshold = 88;
    private const int SamplesToElevated = 3;
    private const int SamplesToCritical = 2;
    private const int SamplesToHeadless = 2;
    private const int SamplesToRecoverNormal = 5;
    private const int SamplesToRecoverElevated = 4;
    private const int SamplesToRecoverCritical = 4;

    private int _elevatedSamples;
    private int _criticalSamples;
    private int _headlessSamples;
    private int _recoverySamples;

    /// <summary>The current system pressure level.</summary>
    public ResourcePressureLevel Level { get; private set; }

    /// <summary>True when the governor has requested automatic headless mode.</summary>
    public bool IsHeadless => Level == ResourcePressureLevel.Headless;

    /// <summary>The maximum FPS for visible clients, or null when no adaptive FPS cap is needed.</summary>
    public int? FpsLimit => Level switch
    {
        ResourcePressureLevel.Elevated => ElevatedFpsLimit,
        ResourcePressureLevel.Critical => CriticalFpsLimit,
        _ => null
    };

    /// <summary>
    /// Updates the pressure level from one valid system sample. The higher of CPU and physical-memory usage
    /// determines the pressure tier.
    /// </summary>
    /// <returns>True only when the pressure level changed.</returns>
    public bool Update(SystemResourceSample sample)
    {
        if (sample.CpuPercent is < 0 or > 100 || sample.MemoryPercent is < 0 or > 100)
            return false;

        int pressure = Math.Max(sample.CpuPercent, sample.MemoryPercent);
        ResourcePressureLevel previous = Level;

        switch (Level)
        {
            case ResourcePressureLevel.Normal:
                if (pressure >= HeadlessPressureThreshold)
                {
                    _headlessSamples++;
                    _criticalSamples = 0;
                    _elevatedSamples = 0;
                    if (_headlessSamples >= SamplesToHeadless)
                        Level = ResourcePressureLevel.Headless;
                }
                else if (pressure >= CriticalPressureThreshold)
                {
                    _criticalSamples++;
                    _headlessSamples = 0;
                    _elevatedSamples = 0;
                    if (_criticalSamples >= SamplesToCritical)
                        Level = ResourcePressureLevel.Critical;
                }
                else if (pressure >= ElevatedPressureThreshold)
                {
                    _elevatedSamples++;
                    _criticalSamples = 0;
                    _headlessSamples = 0;
                    if (_elevatedSamples >= SamplesToElevated)
                        Level = ResourcePressureLevel.Elevated;
                }
                else
                {
                    ResetEscalationCounters();
                }
                break;

            case ResourcePressureLevel.Elevated:
                if (pressure >= HeadlessPressureThreshold)
                {
                    _headlessSamples++;
                    _criticalSamples = 0;
                    if (_headlessSamples >= SamplesToHeadless)
                        Level = ResourcePressureLevel.Headless;
                }
                else if (pressure >= CriticalPressureThreshold)
                {
                    _criticalSamples++;
                    _headlessSamples = 0;
                    if (_criticalSamples >= SamplesToCritical)
                        Level = ResourcePressureLevel.Critical;
                }
                else
                {
                    _criticalSamples = 0;
                    _headlessSamples = 0;
                }

                if (pressure <= ElevatedRecoveryThreshold)
                    _recoverySamples++;
                else
                    _recoverySamples = 0;

                if (_recoverySamples >= SamplesToRecoverNormal)
                    Level = ResourcePressureLevel.Normal;
                break;

            case ResourcePressureLevel.Critical:
                if (pressure >= HeadlessPressureThreshold)
                {
                    _headlessSamples++;
                    if (_headlessSamples >= SamplesToHeadless)
                        Level = ResourcePressureLevel.Headless;
                }
                else
                {
                    _headlessSamples = 0;
                }

                if (pressure <= CriticalRecoveryThreshold)
                    _recoverySamples++;
                else
                    _recoverySamples = 0;

                if (_recoverySamples >= SamplesToRecoverElevated)
                    Level = ResourcePressureLevel.Elevated;
                break;

            case ResourcePressureLevel.Headless:
                if (pressure < HeadlessRecoveryThreshold)
                    _recoverySamples++;
                else
                    _recoverySamples = 0;

                if (_recoverySamples >= SamplesToRecoverCritical)
                    Level = ResourcePressureLevel.Critical;
                break;
        }

        if (Level == previous)
            return false;

        ResetCounters();
        return true;
    }

    /// <summary>Disables adaptive pressure and returns to the normal rendering policy.</summary>
    /// <returns>True when an active pressure level was cleared.</returns>
    public bool Reset()
    {
        bool changed = Level != ResourcePressureLevel.Normal;
        Level = ResourcePressureLevel.Normal;
        ResetCounters();
        return changed;
    }

    private void ResetEscalationCounters()
    {
        _elevatedSamples = 0;
        _criticalSamples = 0;
        _headlessSamples = 0;
    }

    private void ResetCounters()
    {
        ResetEscalationCounters();
        _recoverySamples = 0;
    }
}
