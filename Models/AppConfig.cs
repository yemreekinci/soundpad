using System.Collections.Generic;

namespace Soundpad.Models;

public class AppConfig
{
    /// <summary>UI language code: "en" (default) or "tr".</summary>
    public string Language { get; set; } = "en";

    public string? VirtualOutputDeviceId { get; set; }
    public string? MonitorOutputDeviceId { get; set; }
    public string? MicrophoneDeviceId { get; set; }

    public bool EnableMicPassthrough { get; set; } = false;
    public bool EnableMonitor { get; set; } = true;
    public bool OverlapSounds { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;

    public float DiscordVolume { get; set; } = 0.85f;
    public float MonitorVolume { get; set; } = 0.70f;
    public float MicVolume { get; set; } = 1.0f;

    /// <summary>Default Stop All hotkey: Ctrl + Shift + Space (MOD_CONTROL|MOD_SHIFT = 6, VK_SPACE = 0x20).</summary>
    public uint StopAllModifiers { get; set; } = 0x0002 | 0x0004;
    public int StopAllVirtualKey { get; set; } = 0x20;

    public List<SoundItem> Sounds { get; set; } = new();
}
