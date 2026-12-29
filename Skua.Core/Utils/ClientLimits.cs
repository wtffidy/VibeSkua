using Skua.Core.Interfaces;

namespace Skua.Core.Utils;

/// <summary>
/// Applies rendering and sound limits to a client behind another tab or in headless mode, and gives the account's own
/// settings back when the limit ends. An optional adaptive FPS cap can also be applied to visible clients.
/// </summary>
/// <remarks>
/// A Flash write that fails says nothing, so every setting given back is read again: it is forgotten only once the
/// game shows it, and the next <see cref="Update"/> tries again until then. The volume is the exception: it is given up
/// after a few tries.
/// </remarks>
public sealed class ClientLimits(IFlashUtil flash)
{
    public const int LimitedFps = 2;
    private const string MixerVolumePath = "mixer.stf.volume";
    private const int UnreadableVolumePause = 10;
    private const int MaxVolumeRestores = 5;

    private int? _ownFps;
    private int? _lastAppliedFpsLimit;
    private string? _ownQuality;
    private double? _ownVolume;
    private int _volumePause;
    private int _volumeRestores;

    /// <summary>Whether a setting is still waiting to be given back.</summary>
    public bool HasSavedSettings => _ownFps is not null || _ownQuality is not null || _ownVolume is not null;

    /// <summary>
    /// Applies or lifts the limits. Hidden tabs and headless clients always use the existing 2 FPS/LOW-quality limit.
    /// An adaptive FPS cap applies only when the client is otherwise visible and never raises the account's own FPS.
    /// </summary>
    /// <param name="limitGraphics">A hidden tab or headless mode.</param>
    /// <param name="mute">Headless mode.</param>
    /// <param name="adaptiveFpsLimit">An optional maximum FPS for visible clients under system resource pressure.</param>
    public void Update(bool limitGraphics, bool mute, int? adaptiveFpsLimit = null)
    {
        int? fpsLimit = limitGraphics ? LimitedFps : adaptiveFpsLimit is > 0 ? adaptiveFpsLimit : null;

        Try(() =>
        {
            if (fpsLimit is { } limit)
                LimitFps(limit);
            else
                RestoreFps();
        });
        Try(limitGraphics ? LimitQuality : RestoreQuality);
        Try(mute ? Mute : RestoreVolume);
    }

    private static void Try(Action action)
    {
        try { action(); }
        catch { }
    }

    private void LimitFps(int limit)
    {
        int fps = flash.GetGameObject<int>("stage.frameRate");
        if (fps <= 0)
            return;

        // When the game still shows our previous cap, change the cap without mistaking it for the user's setting.
        // This matters when a hidden tab (2 FPS) becomes visible while the adaptive 30 FPS cap is still active.
        if (_ownFps is { } savedFps && _lastAppliedFpsLimit is { } lastApplied && fps == lastApplied)
        {
            int desired = Math.Min(savedFps, limit);
            if (desired != fps)
                flash.SetGameObject("stage.frameRate", desired);
            _lastAppliedFpsLimit = desired;
            return;
        }

        // The user or the game changed FPS while a cap was active. Remember that newer value if it exceeds the cap.
        if (fps > limit)
        {
            _ownFps = fps;
            flash.SetGameObject("stage.frameRate", limit);
            _lastAppliedFpsLimit = limit;
            return;
        }

        // A lower value that is not our previous cap is a newer user/game setting; do not overwrite it on restore.
        _ownFps = null;
        _lastAppliedFpsLimit = null;
    }

    private void RestoreFps()
    {
        if (_ownFps is not { } fps)
            return;

        int currentFps = flash.GetGameObject<int>("stage.frameRate");
        if (currentFps <= 0)
            return;

        // Do not overwrite an FPS change made after the last adaptive update.
        if (_lastAppliedFpsLimit is { } lastApplied && currentFps != lastApplied)
        {
            _ownFps = null;
            _lastAppliedFpsLimit = null;
            return;
        }

        flash.SetGameObject("stage.frameRate", fps);
        if (flash.GetGameObject<int>("stage.frameRate") == fps)
        {
            _ownFps = null;
            _lastAppliedFpsLimit = null;
        }
    }

    private void LimitQuality()
    {
        if (flash.GetGameObject<string>("stage.quality") is { Length: > 0 } quality
            && !quality.Equals("LOW", StringComparison.OrdinalIgnoreCase))
        {
            _ownQuality = quality;
            flash.SetGameObject("stage.quality", "LOW");
        }
    }

    private void RestoreQuality()
    {
        if (_ownQuality is not { } quality)
            return;

        flash.SetGameObject("stage.quality", quality);
        if (string.Equals(flash.GetGameObject<string>("stage.quality"), quality, StringComparison.OrdinalIgnoreCase))
            _ownQuality = null;
    }

    private void Mute()
    {
        _volumeRestores = 0;
        if (_volumePause > 0)
        {
            _volumePause--;
            return;
        }

        if (flash.GetGameObject<double?>(MixerVolumePath) is not { } volume)
        {
            _volumePause = UnreadableVolumePause - 1;
            return;
        }
        if (volume <= 0)
            return;
        _ownVolume = volume;
        flash.SetGameObject(MixerVolumePath, 0);
    }

    private void RestoreVolume()
    {
        _volumePause = 0;
        if (_ownVolume is not { } volume)
            return;
        bool lastTry = ++_volumeRestores >= MaxVolumeRestores;
        if (lastTry)
            _ownVolume = null;
        flash.SetGameObject(MixerVolumePath, volume);
        if (!lastTry && flash.GetGameObject<double?>(MixerVolumePath) is { } now && Math.Abs(now - volume) < 0.001)
            _ownVolume = null;
    }
}
