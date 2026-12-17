using NAudio.CoreAudioApi;
using SiBMic.Core.Localization;
using SiBMic.Core.Logging;

namespace SiBMic.Core.Audio;

/// <summary>Список устройств воспроизведения и поиск VB-CABLE.</summary>
public static class AudioDeviceEnumerator
{
    public static IReadOnlyList<AudioDeviceInfo> GetRenderDevices(ILogSink? log = null)
    {
        var devices = new List<AudioDeviceInfo>();

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                try
                {
                    string name = device.FriendlyName;
                    devices.Add(new AudioDeviceInfo(device.ID, name, IsVirtualCable(name)));
                }
                catch (Exception ex)
                {
                    log.Warn(L.Format("Audio.Device.NameReadFailed", ex.Message));
                }
            }
        }
        catch (Exception ex)
        {
            log.Error(L.Format("Audio.Device.ListFailed", ex.Message));
        }

        return devices
            .OrderByDescending(d => d.IsVirtualCable)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// VB-CABLE создаёт пару устройств: воспроизведение "CABLE Input" и запись "CABLE Output".
    /// Нам нужно писать именно в CABLE Input.
    /// </summary>
    public static bool IsVirtualCable(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        bool hasCable = name.Contains("CABLE", StringComparison.OrdinalIgnoreCase);
        bool hasInput = name.Contains("Input", StringComparison.OrdinalIgnoreCase);
        bool isVbAudio = name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase);

        return (hasCable && hasInput) || (isVbAudio && hasInput);
    }
}
