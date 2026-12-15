using System.Diagnostics;
using System.Threading.Channels;
using AITranscript.Application;
using AITranscript.Domain;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AITranscript.Infrastructure;

public sealed class WasapiAudioCaptureFactory : IAudioCaptureFactory
{
    public IAudioCapture Create(AudioSourceKind kind) => new WasapiAudioCapture(kind);
}

// Single-use capture: resume creates a new instance and a new segment.
public sealed class WasapiAudioCapture(AudioSourceKind kind, Func<string, IWaveIn>? openDevice = null) : IAudioCapture
{
    private const long MaximumDataLength = 4_000_000_000;
    private readonly Channel<AudioPacket> _packets = Channel.CreateBounded<AudioPacket>(new BoundedChannelOptions(64)
    {
        SingleReader = true,
        SingleWriter = true,
        FullMode = BoundedChannelFullMode.Wait
    });
    private readonly TaskCompletionSource _nativeStopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Stopwatch _clock = new();
    private MMDevice? _device;
    private IWaveIn? _capture;
    private WaveFileWriter? _writer;
    private Task _completion = Task.CompletedTask;
    private Exception? _failure;
    private TimeSpan _stoppedAt;
    private int _stopRequested;
    private int _started;
    private bool _disposed;

    public Task Completion => _completion;

    public async Task StartAsync(string deviceId, string filePath)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Interlocked.Exchange(ref _started, 1) != 0)
            throw new InvalidOperationException("Uma captura só pode ser iniciada uma vez.");

        // NAudio captures SynchronizationContext in its constructor. Create it off the UI thread.
        await Task.Run(() =>
        {
            try
            {
                _capture = openDevice is null ? OpenWasapiDevice(deviceId) : openDevice(deviceId);
                var stream = new FileStream(filePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                try { _writer = new WaveFileWriter(stream, _capture.WaveFormat); }
                catch { stream.Dispose(); throw; }
                _capture.DataAvailable += OnDataAvailable;
                _capture.RecordingStopped += OnRecordingStopped;
                _clock.Start();
                _capture.StartRecording();
                _completion = ProcessAsync();
            }
            catch
            {
                _packets.Writer.TryComplete();
                _nativeStopped.TrySetResult();
                throw;
            }
        }).ConfigureAwait(false);
    }

    private IWaveIn OpenWasapiDevice(string deviceId)
    {
        using var enumerator = new MMDeviceEnumerator();
        _device = enumerator.GetDevice(deviceId);
        var expected = kind == AudioSourceKind.Microphone ? DataFlow.Capture : DataFlow.Render;
        if (_device.State != DeviceState.Active || _device.DataFlow != expected)
            throw new InvalidOperationException("Dispositivo de áudio indisponível ou incompatível.");
        return kind == AudioSourceKind.Microphone
            ? new WasapiCapture(_device)
            : new WasapiLoopbackCapture(_device);
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs args)
    {
        // Keep accepting the last native buffer during a normal stop, until RecordingStopped.
        if (Volatile.Read(ref _failure) is not null || args.BytesRecorded == 0)
            return;
        // NAudio reuses its buffer. Copy before handing it to the background writer.
        var data = args.Buffer.AsSpan(0, args.BytesRecorded).ToArray();
        if (!_packets.Writer.TryWrite(new AudioPacket(data, _clock.Elapsed)))
        {
            Interlocked.CompareExchange(ref _failure,
                new IOException("A fila de áudio excedeu o limite; captura interrompida sem descartar silenciosamente."), null);
            RequestStop();
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs args)
    {
        _stoppedAt = _clock.Elapsed;
        _clock.Stop();
        if (args.Exception is not null)
            Interlocked.CompareExchange(ref _failure, args.Exception, null);
        _packets.Writer.TryComplete();
        _nativeStopped.TrySetResult();
    }

    private async Task ProcessAsync()
    {
        var writer = _writer!;
        var format = writer.WaveFormat;
        try
        {
            await foreach (var packet in _packets.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                // Loopback produces no callbacks during silence. Preserve approximate elapsed time.
                var packetStart = Math.Max(0, BytesAt(packet.Elapsed, format) - packet.Data.Length);
                WriteSilenceUntil(writer, packetStart);
                EnsureCapacity(writer, packet.Data.Length);
                writer.Write(packet.Data, 0, packet.Data.Length);
            }
            await _nativeStopped.Task.ConfigureAwait(false);
            WriteSilenceUntil(writer, BytesAt(_stoppedAt, format));
            if (_failure is not null)
                throw new IOException("A captura de áudio foi interrompida.", _failure);
        }
        catch
        {
            RequestStop();
            await _nativeStopped.Task.ConfigureAwait(false);
            throw;
        }
        finally
        {
            writer.Dispose();
            _writer = null;
        }
    }

    private static long BytesAt(TimeSpan elapsed, WaveFormat format) =>
        (long)(elapsed.TotalSeconds * format.SampleRate) * format.BlockAlign;

    private static void WriteSilenceUntil(WaveFileWriter writer, long position)
    {
        var remaining = position - writer.Length;
        if (remaining <= 0)
            return;
        EnsureCapacity(writer, remaining);
        var alignment = writer.WaveFormat.BlockAlign;
        var silence = new byte[Math.Max(alignment, 8192 / alignment * alignment)];
        // WASAPI mix formats are normally IEEE float / signed PCM. PCM8 silence is 128.
        if (writer.WaveFormat.Encoding == WaveFormatEncoding.Pcm && writer.WaveFormat.BitsPerSample == 8)
            Array.Fill(silence, (byte)128);
        while (remaining > 0)
        {
            var count = (int)Math.Min(remaining, silence.Length);
            writer.Write(silence, 0, count);
            remaining -= count;
        }
    }

    private static void EnsureCapacity(WaveFileWriter writer, long count)
    {
        if (writer.Length + count > MaximumDataLength)
            throw new IOException("Limite de tamanho WAV atingido. Inicie outra gravação.");
    }

    private void RequestStop()
    {
        if (Interlocked.Exchange(ref _stopRequested, 1) == 0)
        {
            _stoppedAt = _clock.Elapsed;
            _capture?.StopRecording();
        }
    }

    public async Task StopAsync()
    {
        if (_capture is null || _disposed)
            return;
        await Task.Run(RequestStop).ConfigureAwait(false);
        await _completion.ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        try { await StopAsync().ConfigureAwait(false); }
        finally
        {
            _disposed = true;
            try
            {
                if (_capture is not null)
                {
                    _capture.DataAvailable -= OnDataAvailable;
                    _capture.RecordingStopped -= OnRecordingStopped;
                    _capture.Dispose();
                }
            }
            finally
            {
                try { _writer?.Dispose(); }
                finally { _device?.Dispose(); }
            }
        }
    }

    private sealed record AudioPacket(byte[] Data, TimeSpan Elapsed);
}
