namespace Soundpad.Services;

public sealed class AudioDeviceInfo
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public bool IsDefault { get; init; }
    public bool IsVirtualHint { get; init; }

    public string DisplayName
    {
        get
        {
            if (string.IsNullOrEmpty(Id)) return Name;
            if (IsVirtualHint) return $"★ {Name}";
            if (IsDefault) return $"{Name} (Varsayılan)";
            return Name;
        }
    }

    public override string ToString() => DisplayName;
}
