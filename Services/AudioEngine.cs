using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Soundpad.Models;

namespace Soundpad.Services;

/// <summary>
/// Ultra-lightweight dual-output WASAPI audio engine:
/// - VirtualOutput: sends sound clips + optional live microphone passthrough (for Discord).
/// - MonitorOutput: sends sound clips ONLY to local headphones (never mic, preventing echo).
/// Streams clips from disk and disposes immediately on finish to keep RAM usage minimal.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private readonly object _sync = new();
    private OutputPipeline? _virtualPipeline;
    private OutputPipeline? _monitorPipeline;

#pragma warning disable CS0618
    private WasapiCapture? _micCapture;
#pragma warning restore CS0618
    private BufferedWaveProvider? _micBuffer;
    private ISampleProvider? _micMixerInput;

    private readonly List<ActivePlayback> _activePlaybacks = new();

    private string? _virtualDeviceId;
    private string? _monitorDeviceId;
    private string? _micDeviceId;
    private bool _enableMicPassthrough;
    private bool _enableMonitor = true;

    public bool OverlapSounds { get; set; }
    public float DiscordVolume { get; set; } = 0.85f;
    public float MonitorVolume { get; set; } = 0.70f;
    public float MicVolume { get; set; } = 1.0f;

    private float _micPeakLevel;
    public float MicPeakLevel => System.Threading.Volatile.Read(ref _micPeakLevel);
    public bool IsMicActive => _micCapture != null;

    public event Action<string, bool>? SoundPlayingStateChanged;
    public event Action<string>? StatusChanged;

    public static IReadOnlyList<AudioDeviceInfo> GetOutputDevices()
    {
        var list = new List<AudioDeviceInfo>
        {
            new() { Id = string.Empty, Name = Loc.Instance["DeviceNone"] }
        };

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string? defaultId = null;
            try
            {
                using var def = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                defaultId = def.ID;
            }
            catch { /* no default render device */ }

            foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (dev)
                {
                    var name = dev.FriendlyName;
                    bool isVirtual = IsVirtualDeviceName(name);
                    list.Add(new AudioDeviceInfo
                    {
                        Id = dev.ID,
                        Name = name,
                        IsDefault = dev.ID == defaultId,
                        IsVirtualHint = isVirtual
                    });
                }
            }
        }
        catch { /* enumerator error */ }

        return list;
    }

    public static IReadOnlyList<AudioDeviceInfo> GetInputDevices()
    {
        var list = new List<AudioDeviceInfo>
        {
            new() { Id = string.Empty, Name = Loc.Instance["DeviceNone"] }
        };

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string? defaultId = null;
            try
            {
                using var def = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                defaultId = def.ID;
            }
            catch { /* no default capture device */ }

            foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                using (dev)
                {
                    list.Add(new AudioDeviceInfo
                    {
                        Id = dev.ID,
                        Name = dev.FriendlyName,
                        IsDefault = dev.ID == defaultId,
                        IsVirtualHint = IsVirtualDeviceName(dev.FriendlyName)
                    });
                }
            }
        }
        catch { /* enumerator error */ }

        return list;
    }

    private static bool IsVirtualDeviceName(string name)
    {
        return name.Contains("CABLE", StringComparison.OrdinalIgnoreCase)
            || name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Steam Streaming", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Sonar - Aux", StringComparison.OrdinalIgnoreCase)
            || name.Contains("VoiceMeeter", StringComparison.OrdinalIgnoreCase);
    }

    public static string GetAudioDurationText(string filePath)
    {
        try
        {
            using var stream = OpenAudioStream(filePath);
            var t = stream.TotalTime;
            return t.TotalHours >= 1
                ? $"{(int)t.TotalHours}:{t.Minutes:D2}:{t.Seconds:D2}"
                : $"{t.Minutes}:{t.Seconds:D2}";
        }
        catch
        {
            return "--:--";
        }
    }

    public void ConfigureDevices(
        string? virtualOutputId,
        string? monitorOutputId,
        string? micInputId,
        bool enableMonitor,
        bool enableMicPassthrough)
    {
        lock (_sync)
        {
            _virtualDeviceId = string.IsNullOrWhiteSpace(virtualOutputId) ? null : virtualOutputId;
            _monitorDeviceId = string.IsNullOrWhiteSpace(monitorOutputId) ? null : monitorOutputId;
            _micDeviceId = string.IsNullOrWhiteSpace(micInputId) ? null : micInputId;
            _enableMonitor = enableMonitor;
            _enableMicPassthrough = enableMicPassthrough;

            StopAllInternal();
            StopMicInternal();
            DisposePipelinesInternal();

            if (_virtualDeviceId != null)
            {
                _virtualPipeline = TryCreatePipeline(_virtualDeviceId, Loc.Instance["LabelVirtualOut"]);
            }

            // Avoid opening the exact same device twice if user selected the same output for both
            bool sameDevice = _virtualDeviceId != null
                && _monitorDeviceId != null
                && string.Equals(_virtualDeviceId, _monitorDeviceId, StringComparison.OrdinalIgnoreCase);

            if (_enableMonitor && _monitorDeviceId != null && !sameDevice)
            {
                _monitorPipeline = TryCreatePipeline(_monitorDeviceId, Loc.Instance["LabelMonitorOut"]);
            }

            if (_enableMicPassthrough && _micDeviceId != null && _virtualPipeline != null)
            {
                StartMicInternal(_micDeviceId, _virtualPipeline);
            }
        }
    }

    public void PlaySound(SoundItem item)
    {
        if (string.IsNullOrWhiteSpace(item.FilePath) || !File.Exists(item.FilePath))
        {
            StatusChanged?.Invoke(Loc.Instance.Format("StatusFileNotFound", item.Name));
            return;
        }

        lock (_sync)
        {
            if (_virtualPipeline == null && _monitorPipeline == null)
            {
                StatusChanged?.Invoke(Loc.Instance["StatusNoOutputDevice"]);
                return;
            }

            if (!OverlapSounds)
            {
                StopAllInternal();
            }

            var playback = new ActivePlayback(item.Id);
            int activeTracks = 0;

            try
            {
                if (_virtualPipeline != null)
                {
                    var track = CreateClipTrack(
                        item.FilePath,
                        _virtualPipeline.SampleRate,
                        () => item.Volume * DiscordVolume,
                        () => OnTrackEnded(playback));
                    playback.Tracks.Add(track);
                    _virtualPipeline.AddInput(track);
                    activeTracks++;
                }

                if (_monitorPipeline != null)
                {
                    var track = CreateClipTrack(
                        item.FilePath,
                        _monitorPipeline.SampleRate,
                        () => item.Volume * MonitorVolume,
                        () => OnTrackEnded(playback));
                    playback.Tracks.Add(track);
                    _monitorPipeline.AddInput(track);
                    activeTracks++;
                }
            }
            catch (Exception ex)
            {
                playback.Stop();
                StatusChanged?.Invoke(Loc.Instance.Format("StatusPlayError", item.Name, ex.Message));
                return;
            }

            if (activeTracks > 0)
            {
                playback.RemainingTracks = activeTracks;
                _activePlaybacks.Add(playback);
                SoundPlayingStateChanged?.Invoke(item.Id, true);
                StatusChanged?.Invoke(Loc.Instance.Format("StatusPlaying", item.Name));
            }
        }
    }

    public void StopSound(string soundId)
    {
        lock (_sync)
        {
            var matches = _activePlaybacks.Where(p => p.SoundId == soundId).ToList();
            foreach (var p in matches)
            {
                p.Stop();
                _activePlaybacks.Remove(p);
            }
            if (matches.Count > 0)
            {
                SoundPlayingStateChanged?.Invoke(soundId, false);
            }
        }
    }

    public void StopAll()
    {
        lock (_sync)
        {
            StopAllInternal();
        }
        StatusChanged?.Invoke(Loc.Instance["StatusStoppedAll"]);
    }

    private void StopAllInternal()
    {
        var ids = _activePlaybacks.Select(p => p.SoundId).Distinct().ToList();
        foreach (var p in _activePlaybacks)
        {
            p.Stop();
        }
        _activePlaybacks.Clear();

        foreach (var id in ids)
        {
            SoundPlayingStateChanged?.Invoke(id, false);
        }
    }

    private void OnTrackEnded(ActivePlayback playback)
    {
        bool finishedAll = false;
        bool anyStillPlayingForSameSound = false;

        lock (_sync)
        {
            playback.RemainingTracks--;
            if (playback.RemainingTracks <= 0)
            {
                finishedAll = _activePlaybacks.Remove(playback);
                anyStillPlayingForSameSound = _activePlaybacks.Any(p => p.SoundId == playback.SoundId);
            }
        }

        if (finishedAll && !anyStillPlayingForSameSound)
        {
            SoundPlayingStateChanged?.Invoke(playback.SoundId, false);
        }
    }

    private OutputPipeline? TryCreatePipeline(string deviceId, string label)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var device = enumerator.GetDevice(deviceId);
            if (device.State != DeviceState.Active)
            {
                device.Dispose();
                StatusChanged?.Invoke(Loc.Instance.Format("StatusDeviceInactive", label));
                return null;
            }
            return new OutputPipeline(device);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke(Loc.Instance.Format("StatusDeviceStartFailed", label, ex.Message));
            return null;
        }
    }

    private void StartMicInternal(string micDeviceId, OutputPipeline targetPipeline)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var micDevice = enumerator.GetDevice(micDeviceId);
            if (micDevice.State != DeviceState.Active)
            {
                micDevice.Dispose();
                StatusChanged?.Invoke(Loc.Instance["StatusMicInactive"]);
                return;
            }

#pragma warning disable CS0618
            _micCapture = new WasapiCapture(micDevice, useEventSync: true, audioBufferMillisecondsLength: 40);
#pragma warning restore CS0618
            var captureFormat = _micCapture.WaveFormat;

            _micBuffer = new BufferedWaveProvider(captureFormat, TimeSpan.FromMilliseconds(100))
            {
                DiscardOnBufferOverflow = true,
                ReadFully = true
            };

            _micCapture.DataAvailable += (_, e) =>
            {
                if (e.BytesRecorded > 0)
                {
                    _micBuffer?.AddSamples(e.Buffer, 0, e.BytesRecorded);
                }
            };

            _micCapture.RecordingStopped += (_, e) =>
            {
                if (e.Exception != null)
                {
                    StatusChanged?.Invoke(Loc.Instance.Format("StatusMicStopped", e.Exception.Message));
                }
            };

            ISampleProvider sampleProvider = _micBuffer.ToSampleProvider();
            sampleProvider = AdaptToStereoAndRate(sampleProvider, targetPipeline.SampleRate);
            _micMixerInput = new DynamicGainSampleProvider(
                sampleProvider,
                () => MicVolume,
                peak => System.Threading.Volatile.Write(ref _micPeakLevel, peak));

            targetPipeline.AddInput(_micMixerInput);
            _micCapture.StartRecording();
            StatusChanged?.Invoke(Loc.Instance.Format("StatusMicActive", micDevice.FriendlyName));
        }
        catch (Exception ex)
        {
            StopMicInternal();
            StatusChanged?.Invoke(Loc.Instance.Format("StatusMicFailed", ex.Message));
        }
    }

    private void StopMicInternal()
    {
        if (_micMixerInput != null && _virtualPipeline != null)
        {
            _virtualPipeline.RemoveInput(_micMixerInput);
        }
        _micMixerInput = null;

        if (_micCapture != null)
        {
            try { _micCapture.StopRecording(); } catch { }
            try { _micCapture.Dispose(); } catch { }
            _micCapture = null;
        }

        _micBuffer = null;
        System.Threading.Volatile.Write(ref _micPeakLevel, 0f);
    }

    private void DisposePipelinesInternal()
    {
        _virtualPipeline?.Dispose();
        _virtualPipeline = null;

        _monitorPipeline?.Dispose();
        _monitorPipeline = null;
    }

    private static WaveStream OpenAudioStream(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        if (ext.Equals(".ogg", StringComparison.OrdinalIgnoreCase))
        {
            return new VorbisWaveReader(filePath);
        }
        return new AudioFileReader(filePath);
    }

    private static ClipTrackSampleProvider CreateClipTrack(
        string filePath,
        int targetSampleRate,
        Func<float> gainProvider,
        Action onFinished)
    {
        var stream = OpenAudioStream(filePath);
        ISampleProvider provider = stream is ISampleProvider sp ? sp : stream.ToSampleProvider();
        provider = AdaptToStereoAndRate(provider, targetSampleRate);
        return new ClipTrackSampleProvider(stream, provider, gainProvider, onFinished);
    }

    private static ISampleProvider AdaptToStereoAndRate(ISampleProvider source, int targetSampleRate)
    {
        ISampleProvider current = source;

        if (current.WaveFormat.Channels != 2)
        {
            current = new ChannelAdapterSampleProvider(current, 2);
        }

        if (current.WaveFormat.SampleRate != targetSampleRate)
        {
            current = new WdlResamplingSampleProvider(current, targetSampleRate);
        }

        return current;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            StopAllInternal();
            StopMicInternal();
            DisposePipelinesInternal();
        }
    }

    private sealed class OutputPipeline : IDisposable
    {
        private readonly MMDevice _device;
#pragma warning disable CS0618
        private readonly WasapiOut _wasapiOut;
#pragma warning restore CS0618
        private readonly MixingSampleProvider _mixer;

        public int SampleRate { get; }

        public OutputPipeline(MMDevice device)
        {
            _device = device;
            using var audioClient = device.CreateAudioClient();
            var mixFormat = audioClient.MixFormat;
            SampleRate = mixFormat.SampleRate;
            int targetChannels = mixFormat.Channels;

            _mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2))
            {
                ReadFully = true
            };

            ISampleProvider outputProvider = targetChannels == 2
                ? _mixer
                : new ChannelAdapterSampleProvider(_mixer, targetChannels);

            IWaveProvider waveProvider = new MixFormatWaveProvider(outputProvider, mixFormat);

#pragma warning disable CS0618
            _wasapiOut = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latency: 40);
#pragma warning restore CS0618
            try
            {
                _wasapiOut.Init(waveProvider);
                _wasapiOut.Play();
            }
            catch
            {
                try { _wasapiOut.Dispose(); } catch { }
                try { _device.Dispose(); } catch { }
                throw;
            }
        }

        public void AddInput(ISampleProvider input) => _mixer.AddMixerInput(input);
        public void RemoveInput(ISampleProvider input) => _mixer.RemoveMixerInput(input);

        public void Dispose()
        {
            try { _wasapiOut.Stop(); } catch { }
            try { _wasapiOut.Dispose(); } catch { }
            try { _device.Dispose(); } catch { }
        }
    }

    private sealed class ActivePlayback
    {
        public string SoundId { get; }
        public List<ClipTrackSampleProvider> Tracks { get; } = new(2);
        public int RemainingTracks { get; set; }

        public ActivePlayback(string soundId) => SoundId = soundId;

        public void Stop()
        {
            foreach (var t in Tracks)
            {
                t.Stop();
            }
        }
    }

    private sealed class ClipTrackSampleProvider : ISampleProvider
    {
        private readonly WaveStream _disposableStream;
        private readonly ISampleProvider _source;
        private readonly Func<float> _gainProvider;
        private readonly Action _onFinished;
        private volatile bool _stopped;
        private int _finishedFlag;

        public WaveFormat WaveFormat => _source.WaveFormat;

        public ClipTrackSampleProvider(
            WaveStream disposableStream,
            ISampleProvider source,
            Func<float> gainProvider,
            Action onFinished)
        {
            _disposableStream = disposableStream;
            _source = source;
            _gainProvider = gainProvider;
            _onFinished = onFinished;
        }

        public void Stop() => _stopped = true;

        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public int Read(Span<float> buffer)
        {
            if (_stopped)
            {
                Finish();
                return 0;
            }

            int totalRead = 0;
            bool reachedEof = false;

            while (totalRead < buffer.Length)
            {
                int r;
                try
                {
                    r = _source.Read(buffer.Slice(totalRead));
                }
                catch
                {
                    r = 0;
                }

                if (r <= 0)
                {
                    reachedEof = true;
                    break;
                }

                totalRead += r;
            }

            if (totalRead > 0)
            {
                float gain = _gainProvider();
                if (Math.Abs(gain - 1f) > 0.001f)
                {
                    for (int i = 0; i < totalRead; i++)
                    {
                        float sample = buffer[i] * gain;
                        if (sample > 1f) sample = 1f;
                        else if (sample < -1f) sample = -1f;
                        buffer[i] = sample;
                    }
                }
            }

            if (reachedEof || totalRead == 0)
            {
                Finish();
            }

            return totalRead;
        }

        private void Finish()
        {
            if (System.Threading.Interlocked.Exchange(ref _finishedFlag, 1) == 0)
            {
                try { _disposableStream.Dispose(); } catch { }
                _onFinished();
            }
        }
    }

    /// <summary>
    /// Bridges an ISampleProvider directly to a WASAPI device's exact MixFormat (including
    /// multi-channel WaveFormatExtensible like 7.1 SteelSeries Sonar headsets) with zero allocations.
    /// </summary>
    private sealed class MixFormatWaveProvider : IWaveProvider
    {
        private readonly ISampleProvider _source;
        private readonly bool _is16BitPcm;
        private float[] _pcmTemp = Array.Empty<float>();

        public WaveFormat WaveFormat { get; }

        public MixFormatWaveProvider(ISampleProvider source, WaveFormat targetMixFormat)
        {
            _source = source;
            WaveFormat = targetMixFormat;
            _is16BitPcm = targetMixFormat.BitsPerSample == 16;
        }

        public int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public int Read(Span<byte> buffer)
        {
            if (!_is16BitPcm)
            {
                var floatSpan = MemoryMarshal.Cast<byte, float>(buffer);
                int samplesRead = _source.Read(floatSpan);
                return samplesRead * sizeof(float);
            }

            var shortSpan = MemoryMarshal.Cast<byte, short>(buffer);
            if (_pcmTemp.Length < shortSpan.Length)
            {
                _pcmTemp = new float[shortSpan.Length];
            }

            int read = _source.Read(_pcmTemp.AsSpan(0, shortSpan.Length));
            for (int i = 0; i < read; i++)
            {
                float s = Math.Clamp(_pcmTemp[i], -1f, 1f);
                shortSpan[i] = (short)(s * short.MaxValue);
            }

            return read * sizeof(short);
        }
    }

    private sealed class DynamicGainSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly Func<float> _gainProvider;
        private readonly Action<float>? _onPeak;

        public WaveFormat WaveFormat => _source.WaveFormat;

        public DynamicGainSampleProvider(ISampleProvider source, Func<float> gainProvider, Action<float>? onPeak = null)
        {
            _source = source;
            _gainProvider = gainProvider;
            _onPeak = onPeak;
        }

        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public int Read(Span<float> buffer)
        {
            int read = _source.Read(buffer);
            float gain = _gainProvider();
            float peak = 0f;

            for (int i = 0; i < read; i++)
            {
                float s = buffer[i] * gain;
                if (s > 1f) s = 1f;
                else if (s < -1f) s = -1f;
                buffer[i] = s;

                float abs = Math.Abs(s);
                if (abs > peak) peak = abs;
            }

            _onPeak?.Invoke(peak);
            return read;
        }
    }

    /// <summary>
    /// Converts any channel count (mono, stereo, 5.1/7.1) to the target channel count safely.
    /// Prevents crashes on multi-channel gaming headsets (e.g. SteelSeries Sonar 7.1) or mono mics.
    /// </summary>
    private sealed class ChannelAdapterSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly int _srcChannels;
        private readonly int _dstChannels;
        private float[] _sourceBuffer = Array.Empty<float>();

        public WaveFormat WaveFormat { get; }

        public ChannelAdapterSampleProvider(ISampleProvider source, int targetChannels)
        {
            _source = source;
            _srcChannels = source.WaveFormat.Channels;
            _dstChannels = targetChannels;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, targetChannels);
        }

        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public int Read(Span<float> buffer)
        {
            if (_srcChannels == _dstChannels)
            {
                return _source.Read(buffer);
            }

            int framesRequested = buffer.Length / _dstChannels;
            int srcSamplesNeeded = framesRequested * _srcChannels;
            if (_sourceBuffer.Length < srcSamplesNeeded)
            {
                _sourceBuffer = new float[srcSamplesNeeded];
            }

            int srcRead = _source.Read(_sourceBuffer.AsSpan(0, srcSamplesNeeded));
            int framesRead = srcRead / _srcChannels;

            for (int f = 0; f < framesRead; f++)
            {
                int sIdx = f * _srcChannels;
                int dIdx = f * _dstChannels;

                if (_srcChannels == 1 && _dstChannels >= 2)
                {
                    float mono = _sourceBuffer[sIdx];
                    buffer[dIdx] = mono;
                    buffer[dIdx + 1] = mono;
                    for (int c = 2; c < _dstChannels; c++) buffer[dIdx + c] = 0f;
                }
                else if (_srcChannels >= 2 && _dstChannels == 1)
                {
                    buffer[dIdx] = (_sourceBuffer[sIdx] + _sourceBuffer[sIdx + 1]) * 0.5f;
                }
                else
                {
                    int copyCount = Math.Min(_srcChannels, _dstChannels);
                    for (int c = 0; c < copyCount; c++)
                        buffer[dIdx + c] = _sourceBuffer[sIdx + c];
                    for (int c = copyCount; c < _dstChannels; c++)
                        buffer[dIdx + c] = 0f;
                }
            }

            return framesRead * _dstChannels;
        }
    }
}
