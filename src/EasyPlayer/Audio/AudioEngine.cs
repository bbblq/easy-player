using EasyPlayer.Models;
using NAudio.CoreAudioApi;
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace EasyPlayer.Audio;

public sealed class AudioEngine : IDisposable
{
    private readonly object _tracksLock = new();
    private readonly object _outputLock = new();

    private readonly MixingSampleProvider _mixer;
    private readonly SoftLimiterSampleProvider _limiter;
    private readonly List<AudioTrack> _tracks = new();

    private WasapiOut? _wasapiOut;
    private List<DeviceDto> _devices = new();
    private string _selectedDeviceId = string.Empty;
    private string _selectedDeviceName = string.Empty;
    private double _fadeDuration = 1.0;
    private bool _disposed;

    public event Action? StateChanged;

    public AudioEngine()
    {
        MediaFoundationApi.Startup();

        _mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(AudioTrack.TargetSampleRate, AudioTrack.TargetChannels))
        {
            ReadFully = true
        };
        _limiter = new SoftLimiterSampleProvider(_mixer);

        RefreshDevicesInternal(preserveSelection: false);
        InitializeOutputDevice(_selectedDeviceId);
    }

    public double FadeDuration
    {
        get { lock (_tracksLock) return _fadeDuration; }
        set
        {
            lock (_tracksLock)
            {
                _fadeDuration = Math.Clamp(Math.Round(value, 1), 0.1, 10.0);
            }
            RaiseStateChanged();
        }
    }

    public float MasterPeak => _limiter.PeakLevel;

    public bool HasActivePlayback
    {
        get
        {
            lock (_tracksLock)
            {
                return _tracks.Any(t => t.Status is TrackPlayStatus.Playing or TrackPlayStatus.Fading);
            }
        }
    }

    public void LoadFromConfig(AppConfig config)
    {
        _fadeDuration = Math.Clamp(config.FadeDuration, 0.1, 10.0);

        RefreshDevicesInternal(preserveSelection: false);

        string? targetId = null;
        if (!string.IsNullOrWhiteSpace(config.DeviceId) &&
            _devices.Any(d => d.Id == config.DeviceId))
        {
            targetId = config.DeviceId;
        }
        else if (!string.IsNullOrWhiteSpace(config.DeviceName))
        {
            var byName = _devices.FirstOrDefault(d => string.Equals(d.Name, config.DeviceName, StringComparison.OrdinalIgnoreCase));
            if (byName != null)
                targetId = byName.Id;
        }

        if (!string.IsNullOrWhiteSpace(targetId) && targetId != _selectedDeviceId)
        {
            InitializeOutputDevice(targetId);
        }

        foreach (var tc in config.Tracks)
        {
            if (string.IsNullOrWhiteSpace(tc.Path) || !File.Exists(tc.Path))
                continue;
            try
            {
                AddTrackInternal(tc.Path, tc.Volume, tc.Loop, tc.Boost, tc.IsUploaded);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to load track '{tc.Path}': {ex.Message}");
            }
        }

        RaiseStateChanged();
    }

    public void ApplyToConfig(AppConfig config)
    {
        lock (_tracksLock)
        {
            config.DeviceId = _selectedDeviceId;
            config.DeviceName = _selectedDeviceName;
            config.FadeDuration = _fadeDuration;
            config.Tracks = _tracks.Select(t => new TrackConfig
            {
                Path = t.FilePath,
                Volume = t.Volume,
                Loop = t.Loop,
                Boost = t.Boost,
                IsUploaded = t.IsUploaded
            }).ToList();
        }
    }

    public List<DeviceDto> RefreshDevices()
    {
        lock (_outputLock)
        {
            RefreshDevicesInternal(preserveSelection: true);
        }
        RaiseStateChanged();
        return GetDevices();
    }

    public List<DeviceDto> GetDevices()
    {
        lock (_outputLock)
        {
            return _devices.Select(d => d with { IsSelected = d.Id == _selectedDeviceId }).ToList();
        }
    }

    private void RefreshDevicesInternal(bool preserveSelection)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string defaultId = string.Empty;
            try
            {
                using var def = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                defaultId = def.ID;
            }
            catch
            {
                // Machine may have no active default render endpoint
            }

            var endpoints = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            var list = new List<DeviceDto>();
            foreach (var ep in endpoints)
            {
                using (ep)
                {
                    list.Add(new DeviceDto(
                        Id: ep.ID,
                        Name: ep.FriendlyName,
                        IsDefault: ep.ID == defaultId,
                        IsSelected: false
                    ));
                }
            }

            _devices = list;

            if (preserveSelection && _devices.Any(d => d.Id == _selectedDeviceId))
            {
                _selectedDeviceName = _devices.First(d => d.Id == _selectedDeviceId).Name;
                return;
            }

            var preferred = _devices.FirstOrDefault(d => d.Id == defaultId) ?? _devices.FirstOrDefault();
            if (preferred != null)
            {
                _selectedDeviceId = preferred.Id;
                _selectedDeviceName = preferred.Name;
            }
            else
            {
                _selectedDeviceId = string.Empty;
                _selectedDeviceName = "无可用输出设备";
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error enumerating audio devices: {ex.Message}");
            _devices = new();
        }
    }

    public bool SwitchDevice(string? deviceId, string? deviceName)
    {
        lock (_outputLock)
        {
            RefreshDevicesInternal(preserveSelection: true);
            DeviceDto? target = null;

            if (!string.IsNullOrWhiteSpace(deviceId))
                target = _devices.FirstOrDefault(d => d.Id == deviceId);

            if (target == null && !string.IsNullOrWhiteSpace(deviceName))
                target = _devices.FirstOrDefault(d => string.Equals(d.Name, deviceName, StringComparison.OrdinalIgnoreCase));

            if (target == null)
                return false;

            InitializeOutputDevice(target.Id);
        }

        RaiseStateChanged();
        return true;
    }

    private void InitializeOutputDevice(string? deviceId)
    {
        lock (_outputLock)
        {
            if (_wasapiOut != null)
            {
                try { _wasapiOut.Stop(); } catch { }
                try { _wasapiOut.Dispose(); } catch { }
                _wasapiOut = null;
            }

            if (string.IsNullOrWhiteSpace(deviceId))
                return;

            try
            {
                using var enumerator = new MMDeviceEnumerator();
                var mmDevice = enumerator.GetDevice(deviceId);
                if (mmDevice == null || mmDevice.State != DeviceState.Active)
                    return;

                _selectedDeviceId = mmDevice.ID;
                _selectedDeviceName = mmDevice.FriendlyName;

                ISampleProvider outputSource = _limiter;
                int mixRate = mmDevice.AudioClient.MixFormat.SampleRate;
                if (mixRate != AudioTrack.TargetSampleRate && mixRate > 0)
                {
                    outputSource = new WdlResamplingSampleProvider(_limiter, mixRate);
                }

                var wasapi = new WasapiOut(mmDevice, AudioClientShareMode.Shared, useEventSync: true, latency: 50);
                wasapi.Init(outputSource);
                wasapi.Play();
                _wasapiOut = wasapi;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to initialize WASAPI output '{deviceId}': {ex.Message}");
            }
        }
    }

    public TrackDto? AddTrack(string filePath, bool isUploaded = false)
    {
        TrackDto? dto = AddTrackInternal(filePath, 100, true, false, isUploaded);
        if (dto != null)
            RaiseStateChanged();
        return dto;
    }

    public List<TrackDto> AddTracks(IEnumerable<string> filePaths, bool isUploaded = false)
    {
        var added = new List<TrackDto>();
        foreach (var path in filePaths)
        {
            try
            {
                var dto = AddTrackInternal(path, 100, true, false, isUploaded);
                if (dto != null)
                    added.Add(dto);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Skipping '{path}': {ex.Message}");
            }
        }

        if (added.Count > 0)
            RaiseStateChanged();

        return added;
    }

    private TrackDto? AddTrackInternal(string filePath, int volume, bool loop, bool boost, bool isUploaded)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        string normalized = Path.GetFullPath(filePath);
        lock (_tracksLock)
        {
            var existing = _tracks.FirstOrDefault(t => string.Equals(t.FilePath, normalized, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
                return existing.ToDto();

            var track = new AudioTrack(normalized, volume, loop, boost, isUploaded);
            track.StateChanged += OnTrackStateChanged;
            _tracks.Add(track);
            _mixer.AddMixerInput(track);
            return track.ToDto();
        }
    }

    public bool RemoveTrack(string trackId)
    {
        AudioTrack? target;
        lock (_tracksLock)
        {
            target = _tracks.FirstOrDefault(t => t.Id == trackId);
            if (target == null)
                return false;

            _tracks.Remove(target);
            _mixer.RemoveMixerInput(target);
            target.StateChanged -= OnTrackStateChanged;
        }

        target.Dispose();
        RaiseStateChanged();
        return true;
    }

    public bool ReorderTracks(List<string> orderedIds)
    {
        lock (_tracksLock)
        {
            if (orderedIds.Count == 0)
                return false;

            var byId = _tracks.ToDictionary(t => t.Id);
            var reordered = new List<AudioTrack>(_tracks.Count);

            foreach (var id in orderedIds)
            {
                if (byId.Remove(id, out var t))
                    reordered.Add(t);
            }
            reordered.AddRange(byId.Values);

            _tracks.Clear();
            _tracks.AddRange(reordered);
        }

        RaiseStateChanged();
        return true;
    }

    public AudioTrack? GetTrack(string id)
    {
        lock (_tracksLock)
        {
            return _tracks.FirstOrDefault(t => t.Id == id);
        }
    }

    public void FadeAll()
    {
        List<AudioTrack> snapshot;
        double fadeSec;
        lock (_tracksLock)
        {
            fadeSec = _fadeDuration;
            snapshot = _tracks.Where(t => t.Status == TrackPlayStatus.Playing).ToList();
        }

        foreach (var t in snapshot)
        {
            t.StartFadeOut(fadeSec);
        }
    }

    public void KillAll()
    {
        List<AudioTrack> snapshot;
        lock (_tracksLock)
        {
            snapshot = _tracks.ToList();
        }

        foreach (var t in snapshot)
        {
            t.StopInstant();
        }
    }

    public AppStateDto GetState(LanInfoDto lanInfo)
    {
        List<TrackDto> trackDtos;
        double fadeDuration;
        lock (_tracksLock)
        {
            fadeDuration = _fadeDuration;
            trackDtos = _tracks.Select(t => t.ToDto()).ToList();
        }

        List<DeviceDto> devices = GetDevices();
        string devId;
        string devName;
        lock (_outputLock)
        {
            devId = _selectedDeviceId;
            devName = _selectedDeviceName;
        }

        return new AppStateDto(
            DeviceId: devId,
            DeviceName: devName,
            FadeDuration: fadeDuration,
            Devices: devices,
            Tracks: trackDtos,
            Lan: lanInfo
        );
    }

    public TickDto GetTick()
    {
        List<TrackTickDto> trackTicks;
        lock (_tracksLock)
        {
            trackTicks = _tracks
                .Where(t => t.Status is TrackPlayStatus.Playing or TrackPlayStatus.Fading)
                .Select(t => t.ToTickDto())
                .ToList();
        }

        return new TickDto(
            Type: "tick",
            MasterPeak: _limiter.PeakLevel,
            Tracks: trackTicks
        );
    }

    private void OnTrackStateChanged(AudioTrack _)
    {
        RaiseStateChanged();
    }

    private void RaiseStateChanged()
    {
        StateChanged?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        lock (_outputLock)
        {
            if (_wasapiOut != null)
            {
                try { _wasapiOut.Stop(); } catch { }
                try { _wasapiOut.Dispose(); } catch { }
                _wasapiOut = null;
            }
        }

        lock (_tracksLock)
        {
            _mixer.RemoveAllMixerInputs();
            foreach (var t in _tracks)
            {
                t.StateChanged -= OnTrackStateChanged;
                t.Dispose();
            }
            _tracks.Clear();
        }

        try { MediaFoundationApi.Shutdown(); } catch { }
    }
}
