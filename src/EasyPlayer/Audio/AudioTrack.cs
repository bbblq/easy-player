using EasyPlayer.Models;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace EasyPlayer.Audio;

public enum TrackPlayStatus
{
    Stopped,
    Playing,
    Paused,
    Fading
}

public sealed class AudioTrack : ISampleProvider, IDisposable
{
    public const int TargetSampleRate = 48000;
    public const int TargetChannels = 2;

    private readonly object _streamLock = new();
    private readonly WaveStream _waveStream;
    private readonly ISampleProvider _sampleSource;

    private TrackPlayStatus _status = TrackPlayStatus.Stopped;
    private int _volume = 100;
    private bool _loop = true;
    private bool _boost = false;

    private float _currentGain = 1.0f;
    private long _fadeTotalSamples;
    private long _fadeSamplesRemaining;
    private bool _disposed;

    public string Id { get; }
    public string FilePath { get; }
    public string FileName { get; }
    public bool IsUploaded { get; }
    public long DurationMs { get; }
    public WaveFormat WaveFormat { get; }

    public event Action<AudioTrack>? StateChanged;

    public AudioTrack(string filePath, int volume = 100, bool loop = true, bool boost = false, bool isUploaded = false, string? id = null)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Audio file not found.", filePath);

        Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N")[..12] : id;
        FilePath = Path.GetFullPath(filePath);
        FileName = Path.GetFileName(FilePath);
        IsUploaded = isUploaded;
        _volume = Math.Clamp(volume, 0, 100);
        _loop = loop;
        _boost = boost;
        _currentGain = ComputeTargetGain();

        (_waveStream, ISampleProvider rawSamples) = OpenDecoder(FilePath);
        DurationMs = Math.Max(0, (long)_waveStream.TotalTime.TotalMilliseconds);

        ISampleProvider stereo = rawSamples.WaveFormat.Channels == TargetChannels
            ? rawSamples
            : new StereoNormalizerSampleProvider(rawSamples);

        _sampleSource = stereo.WaveFormat.SampleRate == TargetSampleRate
            ? stereo
            : new WdlResamplingSampleProvider(stereo, TargetSampleRate);

        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(TargetSampleRate, TargetChannels);
    }

    private static (WaveStream stream, ISampleProvider samples) OpenDecoder(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".ogg")
        {
            var vorbis = new VorbisWaveReader(path);
            return (vorbis, vorbis);
        }

        try
        {
            var reader = new AudioFileReader(path);
            return (reader, reader);
        }
        catch
        {
            var mf = new MediaFoundationReader(path);
            return (mf, mf.ToSampleProvider());
        }
    }

    private float ComputeTargetGain() => (_volume / 100f) * (_boost ? 2.0f : 1.0f);

    public TrackPlayStatus Status
    {
        get { lock (_streamLock) return _status; }
    }

    public int Volume
    {
        get { lock (_streamLock) return _volume; }
        set
        {
            lock (_streamLock)
            {
                _volume = Math.Clamp(value, 0, 100);
            }
            NotifyStateChanged();
        }
    }

    public bool Loop
    {
        get { lock (_streamLock) return _loop; }
        set
        {
            lock (_streamLock)
            {
                _loop = value;
            }
            NotifyStateChanged();
        }
    }

    public bool Boost
    {
        get { lock (_streamLock) return _boost; }
        set
        {
            lock (_streamLock)
            {
                _boost = value;
            }
            NotifyStateChanged();
        }
    }

    public long PositionMs
    {
        get
        {
            lock (_streamLock)
            {
                if (_disposed) return 0;
                return Math.Clamp((long)_waveStream.CurrentTime.TotalMilliseconds, 0, DurationMs);
            }
        }
    }

    public double FadeProgress
    {
        get
        {
            lock (_streamLock)
            {
                if (_status != TrackPlayStatus.Fading || _fadeTotalSamples <= 0)
                    return 0.0;
                return Math.Clamp(1.0 - ((double)_fadeSamplesRemaining / _fadeTotalSamples), 0.0, 1.0);
            }
        }
    }

    public TrackDto ToDto()
    {
        lock (_streamLock)
        {
            long pos = _disposed ? 0 : Math.Clamp((long)_waveStream.CurrentTime.TotalMilliseconds, 0, DurationMs);
            double fade = (_status == TrackPlayStatus.Fading && _fadeTotalSamples > 0)
                ? Math.Clamp(1.0 - ((double)_fadeSamplesRemaining / _fadeTotalSamples), 0.0, 1.0)
                : 0.0;

            return new TrackDto(
                Id: Id,
                Name: FileName,
                Path: FilePath,
                Status: _status.ToString().ToLowerInvariant(),
                Volume: _volume,
                Loop: _loop,
                Boost: _boost,
                DurationMs: DurationMs,
                PositionMs: pos,
                FadeProgress: fade,
                IsUploaded: IsUploaded
            );
        }
    }

    public TrackTickDto ToTickDto()
    {
        lock (_streamLock)
        {
            long pos = _disposed ? 0 : Math.Clamp((long)_waveStream.CurrentTime.TotalMilliseconds, 0, DurationMs);
            double fade = (_status == TrackPlayStatus.Fading && _fadeTotalSamples > 0)
                ? Math.Clamp(1.0 - ((double)_fadeSamplesRemaining / _fadeTotalSamples), 0.0, 1.0)
                : 0.0;

            return new TrackTickDto(
                Id: Id,
                Status: _status.ToString().ToLowerInvariant(),
                PositionMs: pos,
                DurationMs: DurationMs,
                FadeProgress: fade
            );
        }
    }

    public void Play()
    {
        lock (_streamLock)
        {
            if (_disposed) return;
            if (_status == TrackPlayStatus.Fading)
            {
                _fadeSamplesRemaining = 0;
                _fadeTotalSamples = 0;
            }
            if (_status == TrackPlayStatus.Stopped && _waveStream.Position >= _waveStream.Length)
            {
                _waveStream.Position = 0;
            }
            _currentGain = ComputeTargetGain();
            _status = TrackPlayStatus.Playing;
        }
        NotifyStateChanged();
    }

    public void Pause()
    {
        lock (_streamLock)
        {
            if (_disposed) return;
            if (_status == TrackPlayStatus.Playing || _status == TrackPlayStatus.Fading)
            {
                _fadeSamplesRemaining = 0;
                _fadeTotalSamples = 0;
                _status = TrackPlayStatus.Paused;
            }
        }
        NotifyStateChanged();
    }

    public void TogglePlay()
    {
        lock (_streamLock)
        {
            if (_disposed) return;
            if (_status == TrackPlayStatus.Fading)
            {
                // Cancel fade and resume playback at full target volume
                _fadeSamplesRemaining = 0;
                _fadeTotalSamples = 0;
                _currentGain = ComputeTargetGain();
                _status = TrackPlayStatus.Playing;
            }
            else if (_status == TrackPlayStatus.Playing)
            {
                _status = TrackPlayStatus.Paused;
            }
            else
            {
                if (_status == TrackPlayStatus.Stopped && _waveStream.Position >= _waveStream.Length)
                    _waveStream.Position = 0;
                _currentGain = ComputeTargetGain();
                _status = TrackPlayStatus.Playing;
            }
        }
        NotifyStateChanged();
    }

    public void StopInstant()
    {
        lock (_streamLock)
        {
            if (_disposed) return;
            _fadeSamplesRemaining = 0;
            _fadeTotalSamples = 0;
            _status = TrackPlayStatus.Stopped;
            _waveStream.Position = 0;
            _currentGain = ComputeTargetGain();
        }
        NotifyStateChanged();
    }

    public void StartFadeOut(double durationSeconds)
    {
        lock (_streamLock)
        {
            if (_disposed) return;
            if (_status != TrackPlayStatus.Playing)
                return;

            double clamped = Math.Clamp(durationSeconds, 0.1, 10.0);
            long totalFrames = Math.Max(1, (long)(clamped * TargetSampleRate));
            _fadeTotalSamples = totalFrames;
            _fadeSamplesRemaining = totalFrames;
            _status = TrackPlayStatus.Fading;
        }
        NotifyStateChanged();
    }

    public void Seek(long positionMs, bool? autoPlay = null)
    {
        lock (_streamLock)
        {
            if (_disposed) return;
            long maxPos = Math.Max(0, DurationMs - 10);
            long clampedMs = Math.Clamp(positionMs, 0, maxPos);
            _waveStream.CurrentTime = TimeSpan.FromMilliseconds(clampedMs);

            if (autoPlay == true && _status != TrackPlayStatus.Playing)
            {
                _fadeSamplesRemaining = 0;
                _fadeTotalSamples = 0;
                _currentGain = ComputeTargetGain();
                _status = TrackPlayStatus.Playing;
            }
        }
        NotifyStateChanged();
    }

    public int Read(float[] buffer, int offset, int count)
    {
        bool shouldNotify = false;

        lock (_streamLock)
        {
            if (_disposed || (_status != TrackPlayStatus.Playing && _status != TrackPlayStatus.Fading))
            {
                Array.Clear(buffer, offset, count);
                return count;
            }

            int totalSamplesRead = 0;
            while (totalSamplesRead < count)
            {
                int needed = count - totalSamplesRead;
                int read = _sampleSource.Read(buffer, offset + totalSamplesRead, needed);
                if (read > 0)
                {
                    totalSamplesRead += read;
                }
                else
                {
                    if (_loop)
                    {
                        _waveStream.Position = 0;
                        int retry = _sampleSource.Read(buffer, offset + totalSamplesRead, needed);
                        if (retry <= 0)
                        {
                            // Unrecoverable empty stream safeguard
                            Array.Clear(buffer, offset + totalSamplesRead, needed);
                            _status = TrackPlayStatus.Stopped;
                            _waveStream.Position = 0;
                            shouldNotify = true;
                            break;
                        }
                        totalSamplesRead += retry;
                    }
                    else
                    {
                        Array.Clear(buffer, offset + totalSamplesRead, needed);
                        _status = TrackPlayStatus.Stopped;
                        _waveStream.Position = 0;
                        _fadeSamplesRemaining = 0;
                        _fadeTotalSamples = 0;
                        shouldNotify = true;
                        break;
                    }
                }
            }

            // Apply de-clicked gain and sample-accurate fade-out per stereo frame
            float targetGain = ComputeTargetGain();
            const float gainStep = 1f / 240f; // ~5ms smooth ramp at 48kHz
            int frames = totalSamplesRead / TargetChannels;

            for (int f = 0; f < frames; f++)
            {
                if (MathF.Abs(_currentGain - targetGain) > 0.0005f)
                {
                    float diff = targetGain - _currentGain;
                    float maxStep = Math.Max(1f, targetGain) * gainStep;
                    _currentGain += Math.Clamp(diff, -maxStep, maxStep);
                }
                else
                {
                    _currentGain = targetGain;
                }

                float fadeGain = 1.0f;
                if (_status == TrackPlayStatus.Fading)
                {
                    if (_fadeSamplesRemaining > 0)
                    {
                        fadeGain = (float)_fadeSamplesRemaining / _fadeTotalSamples;
                        _fadeSamplesRemaining--;
                    }
                    else
                    {
                        fadeGain = 0f;
                        int remainingSamples = (frames - f) * TargetChannels;
                        Array.Clear(buffer, offset + (f * TargetChannels), remainingSamples);
                        _status = TrackPlayStatus.Stopped;
                        _waveStream.Position = 0;
                        _fadeTotalSamples = 0;
                        _currentGain = ComputeTargetGain();
                        shouldNotify = true;
                        break;
                    }
                }

                float effectiveGain = _currentGain * fadeGain;
                int idx = offset + (f * TargetChannels);
                buffer[idx] *= effectiveGain;
                buffer[idx + 1] *= effectiveGain;
            }
        }

        if (shouldNotify)
        {
            NotifyStateChanged();
        }

        // Always return count so MixingSampleProvider keeps this track registered
        return count;
    }

    private void NotifyStateChanged()
    {
        var handler = StateChanged;
        if (handler != null)
        {
            _ = Task.Run(() => handler.Invoke(this));
        }
    }

    public void Dispose()
    {
        lock (_streamLock)
        {
            if (_disposed) return;
            _disposed = true;
            _status = TrackPlayStatus.Stopped;
            _waveStream.Dispose();
        }
    }
}
