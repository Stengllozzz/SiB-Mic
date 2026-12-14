namespace SiBMic.Core.Audio;

/// <summary>Устройство воспроизведения Windows (то, куда мы пишем звук).</summary>
public sealed record AudioDeviceInfo(string Id, string Name, bool IsVirtualCable)
{
    public override string ToString() => IsVirtualCable ? $"{Name}  [VB-CABLE]" : Name;
}
