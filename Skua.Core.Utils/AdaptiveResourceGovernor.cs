namespace Skua.Core.Utils;

/// <summary>The rendering pressure level selected by the adaptive resource governor.</summary>
public enum ResourcePressureLevel
{
    Normal,
    Elevated,
    Critical
}

/// <summary>
/// Applies conservative FPS caps only after sustained system pressure. Escalation and recovery use separate thresholds
/// and consecutive samples, so brief CPU or memory spikes do not make client rendering oscillate.
/// </summary>
public sealed class AdaptiveResourceGovernor
{
    public const int ElevatedFpsLimit = 30;
    public const int CriticalFpsLimit = 15;

    private const int ElevatedCpuThreshold = 80;
    private const int CriticalCpuThreshold = 92;
    private const int ElevatedMemoryThreshold = 85;
    private const int CriticalMemoryThreshold = 92;
    private const int RecoveryCpuThreshold = 72;
    private const int RecoveryMemoryThreshold = 80;
    private const int CriticalRecoveryCpuThreshold = 85;
    private const int CriticalRecoveryMemoryThreshold = 88;
    private const int SamplesToElevated = 3;
    private const int SamplesToCritical = 2;
    private const int SamplesToRecoverNormal = 5;
    private const int SamplesToRecoverElevated = 4;

    private int _elevatedSamples;
    private int _criticalSamples;
    private int _recoverySamples;

    /// <summary>The current system pressure level.</summary>
    public ResourcePressureLevel Level { get; private set; }

    /// <summary>The maximum FPS for visible clients, or null when no adaptive cap is needed.</summary>
    public int? FpsLimit => Level switch
    {
        ResourcePressureLevel.Elevated => ElevatedFpsLimit,
        ResourcePressureLevel.Critical => CriticalFpsLimit,
        _ => null
    };

    /// <summary>Updates the pressure level from one valid system sample.</summary>
    /// <returns>True only when the pressure level changed.</returns>
    public bool Update(SystemResourceSample sample)
    {
        if (sample.CpuPercent is < 0 or > 100 || sample.MemoryPercent is < 0 or > 100)
            return false;

        bool criticalPressure = sample.CpuPercent >= CriticalCpuThreshold || sample.MemoryPercent >= CriticalMemoryThreshold;
        bool elevatedPressure = sample.CpuPercent >= ElevatedCpuThreshold || sample.MemoryPercent >= ElevatedMemoryThreshold;
        ResourcePressureLevel previous = Level;

        switch (Level)
        {
            case ResourcePressureLevel.Normal:
                if (criticalPressure)
                {
                    _criticalSamples++;
                    _elevatedSamples = 0;
                    if (_criticalSamples >= SamplesToCritical)
                        Level = ResourcePressureLevel.Critical;
                }
                else if (elevatedPressure)
                {
                    _criticalSamples = 0;
                    _elevatedSamples++;
                    if (_elevatedSamples >= SamplesToElevated)
                        Level = ResourcePressureLevel.Elevated;
                }
                else
                {
                    _elevatedSamples = 0;
                    _criticalSamples = 0;
                }
                break;

            case ResourcePressureLevel.Elevated:
                if (criticalPressure)
                {
                    _criticalSamples++;
                    if (_criticalSamples >= SamplesToCritical)
                        Level = ResourcePressureLevel.Critical;
                }
                else
                {
                    _criticalSamples = 0;
                }

                if (sample.CpuPercent <= RecoveryCpuThreshold && sample.MemoryPercent <= RecoveryMemoryThreshold)
                    _recoverySamples++;
                else
                    _recoverySamples = 0;

                if (_recoverySamples >= SamplesToRecoverNormal)
                    Level = ResourcePressureLevel.Normal;
                break;

            case ResourcePressureLevel.Critical:
                if (sample.CpuPercent <= CriticalRecoveryCpuThreshold && sample.MemoryPercent <= CriticalRecoveryMemoryThreshold)
                    _recoverySamples++;
                else
                    _recoverySamples = 0;

                if (_recoverySamples >= SamplesToRecoverElevated)
                    Level = ResourcePressureLevel.Elevated;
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

    private void ResetCounters()
    {
        _elevatedSamples = 0;
        _criticalSamples = 0;
        _recoverySamples = 0;
    }
}
