using Newtonsoft.Json;
using Skua.Core.Interfaces;
using Skua.Core.Utils;
using System.Xml.Linq;

namespace Skua.Tests;

public sealed class ClientLimitsTests
{
    private sealed class FakeFlash : IFlashUtil
    {
        private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal)
        {
            ["stage.frameRate"] = 60,
            ["stage.quality"] = "HIGH",
            ["mixer.stf.volume"] = 1d
        };

        public object? Read(string path) => _values.GetValueOrDefault(path);

        public void Write(string path, object value) => _values[path] = value;

        public event FlashCallHandler? FlashCall
        {
            add { }
            remove { }
        }

        public void InitializeFlash() { }

        public string? Call(string function, params object[] args)
        {
            if (function == "getGameObject" && args.Length > 0)
                return JsonConvert.SerializeObject(Read((string)args[0]));

            if (function == "setGameObject" && args.Length > 1)
            {
                Write((string)args[0], args[1]);
                return null;
            }

            return null;
        }

        public T? Call<T>(string function, params object[] args) => (T?)Call(function, typeof(T), args);

        public object? Call(string function, Type type, params object[] args)
        {
            if (function == "isNull")
                return false;
            string? result = Call(function, args);
            return result is null ? null : JsonConvert.DeserializeObject(result, type);
        }

        public object FromFlashXml(XElement element) => element;

        public IFlashObject<T> CreateFlashObject<T>(string path) => throw new NotSupportedException();

        public void Dispose() { }
    }

    [Fact]
    public void Automatic_headless_policy_uses_existing_limits_and_restores_account_settings()
    {
        FakeFlash flash = new();
        ClientLimits limits = new(flash);

        limits.Update(true, true, null);
        Assert.Equal(ClientLimits.LimitedFps, flash.Read("stage.frameRate"));
        Assert.Equal("LOW", flash.Read("stage.quality"));
        Assert.Equal(0d, Convert.ToDouble(flash.Read("mixer.stf.volume")));

        limits.Update(false, false, null);
        Assert.Equal(60, flash.Read("stage.frameRate"));
        Assert.Equal("HIGH", flash.Read("stage.quality"));
        Assert.Equal(1d, flash.Read("mixer.stf.volume"));
    }

    [Fact]
    public void Adaptive_caps_change_without_losing_the_original_fps()
    {
        FakeFlash flash = new();
        ClientLimits limits = new(flash);

        limits.Update(false, false, 30);
        Assert.Equal(30, flash.Read("stage.frameRate"));

        limits.Update(false, false, 15);
        Assert.Equal(15, flash.Read("stage.frameRate"));

        limits.Update(false, false, null);
        Assert.Equal(60, flash.Read("stage.frameRate"));
    }

    [Fact]
    public void Hidden_tab_limit_takes_priority_then_returns_to_the_adaptive_cap()
    {
        FakeFlash flash = new();
        ClientLimits limits = new(flash);

        limits.Update(true, false, 30);
        Assert.Equal(ClientLimits.LimitedFps, flash.Read("stage.frameRate"));
        Assert.Equal("LOW", flash.Read("stage.quality"));

        limits.Update(false, false, 30);
        Assert.Equal(30, flash.Read("stage.frameRate"));
        Assert.Equal("HIGH", flash.Read("stage.quality"));

        limits.Update(false, false, null);
        Assert.Equal(60, flash.Read("stage.frameRate"));
    }

    [Fact]
    public void Adaptive_cap_does_not_raise_a_lower_user_fps_setting()
    {
        FakeFlash flash = new();
        flash.Write("stage.frameRate", 20);
        ClientLimits limits = new(flash);

        limits.Update(false, false, 30);
        Assert.Equal(20, flash.Read("stage.frameRate"));

        limits.Update(false, false, null);
        Assert.Equal(20, flash.Read("stage.frameRate"));
    }

    [Fact]
    public void A_new_user_fps_value_is_restored_after_the_adaptive_cap_ends()
    {
        FakeFlash flash = new();
        ClientLimits limits = new(flash);

        limits.Update(false, false, 30);
        flash.Write("stage.frameRate", 45);
        limits.Update(false, false, 15);
        Assert.Equal(15, flash.Read("stage.frameRate"));

        limits.Update(false, false, null);
        Assert.Equal(45, flash.Read("stage.frameRate"));
    }

    [Fact]
    public void Disabling_the_governor_does_not_overwrite_a_user_fps_change_since_the_last_update()
    {
        FakeFlash flash = new();
        ClientLimits limits = new(flash);

        limits.Update(false, false, 30);
        flash.Write("stage.frameRate", 45);
        limits.Update(false, false, null);

        Assert.Equal(45, flash.Read("stage.frameRate"));
    }

    [Fact]
    public void A_lower_user_fps_value_is_not_replaced_when_the_cap_ends()
    {
        FakeFlash flash = new();
        ClientLimits limits = new(flash);

        limits.Update(false, false, 30);
        flash.Write("stage.frameRate", 20);
        limits.Update(false, false, 30);

        Assert.Equal(20, flash.Read("stage.frameRate"));
        limits.Update(false, false, null);
        Assert.Equal(20, flash.Read("stage.frameRate"));
    }
}
