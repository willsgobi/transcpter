using AITranscript.Domain;
using AITranscript.Infrastructure;
using NAudio.Wave;

namespace AITranscript.Tests;

public sealed class AudioCaptureTests
{
    [Fact]
    public async Task CopiesOnlyValidBytesBeforeTheNativeBufferIsReusedAndFinalizesTheWav()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AITranscript.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var file = Path.Combine(directory, "microphone.wav");
            var native = new SimulatedWaveIn();
            await using (var capture = new WasapiAudioCapture(AudioSourceKind.Microphone, _ => native))
            {
                await capture.StartAsync("simulated", file);
                // PCM16: +8192 and -8192 are valid; +32767 is outside BytesRecorded.
                byte[] buffer = [0, 32, 0, 224, 255, 127];
                native.Emit(buffer, 4);
                buffer[1] = 64;
                await capture.StopAsync();
            }

            using var reader = new WaveFileReader(file);
            Assert.Equal(8000, reader.WaveFormat.SampleRate);
            var data = new byte[checked((int)reader.Length)];
            reader.ReadExactly(data);
            var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(data).ToArray();
            Assert.Contains((short)8192, samples);
            Assert.Contains((short)-8192, samples);
            Assert.DoesNotContain(short.MaxValue, samples);
            Assert.DoesNotContain((short)16384, samples);
            Assert.True(native.IsDisposed);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task SilentLoopbackStillProducesAPlayableWavWithElapsedDuration()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AITranscript.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var file = Path.Combine(directory, "system.wav");
            await using (var capture = new WasapiAudioCapture(AudioSourceKind.SystemAudio, _ => new SimulatedWaveIn()))
            {
                await capture.StartAsync("simulated", file);
                await Task.Delay(40, TestContext.Current.CancellationToken);
                await capture.StopAsync();
            }

            using var reader = new WaveFileReader(file);
            Assert.True(reader.TotalTime >= TimeSpan.FromMilliseconds(30));
            var data = new byte[checked((int)reader.Length)];
            reader.ReadExactly(data);
            Assert.All(data, value => Assert.Equal((byte)0, value));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class SimulatedWaveIn : IWaveIn
    {
        public WaveFormat WaveFormat { get; set; } = new(8000, 16, 1);
        public bool IsDisposed { get; private set; }
        public event EventHandler<WaveInEventArgs>? DataAvailable;
        public event EventHandler<StoppedEventArgs>? RecordingStopped;
        public void Emit(byte[] buffer, int validBytes) => DataAvailable?.Invoke(this, new WaveInEventArgs(buffer, validBytes));
        public void StartRecording() { }
        public void StopRecording() => RecordingStopped?.Invoke(this, new StoppedEventArgs());
        public void Dispose() => IsDisposed = true;
    }
}
