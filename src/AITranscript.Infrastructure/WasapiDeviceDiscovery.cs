using AITranscript.Application;
using AITranscript.Domain;
using NAudio.CoreAudioApi;

namespace AITranscript.Infrastructure;

public sealed class WasapiDeviceDiscovery : IAudioDeviceDiscovery
{
    public Task<IReadOnlyList<AudioDevice>> DiscoverAsync() => Task.Run<IReadOnlyList<AudioDevice>>(() =>
    {
        using var enumerator = new MMDeviceEnumerator();
        var result = new List<AudioDevice>();
        foreach (var (flow, kind) in new[]
        {
            (DataFlow.Capture, AudioSourceKind.Microphone),
            (DataFlow.Render, AudioSourceKind.SystemAudio)
        })
        {
            foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                using (device)
                    result.Add(new AudioDevice(device.ID, device.FriendlyName, kind));
            }
        }
        return result.OrderBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    });
}
