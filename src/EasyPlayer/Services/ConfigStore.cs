using System.Text.Json;
using EasyPlayer.Models;

namespace EasyPlayer.Services;

public sealed class ConfigStore : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly object _lock = new();
    private readonly string _dataDir;
    private readonly string _configPath;
    private CancellationTokenSource? _debounceCts;
    private AppConfig _current = new();
    private bool _disposed;

    public string DataDirectory => _dataDir;
    public string UploadsDirectory => Path.Combine(_dataDir, "uploads");
    public string ConfigPath => _configPath;

    public ConfigStore()
    {
        string cwdConfig = Path.Combine(Directory.GetCurrentDirectory(), "bgm_config.json");
        string baseConfig = Path.Combine(AppContext.BaseDirectory, "bgm_config.json");

        if (File.Exists(cwdConfig) && !File.Exists(baseConfig))
        {
            _dataDir = Directory.GetCurrentDirectory();
        }
        else
        {
            _dataDir = AppContext.BaseDirectory;
        }

        _configPath = Path.Combine(_dataDir, "bgm_config.json");
    }

    public AppConfig Current
    {
        get
        {
            lock (_lock)
            {
                return CloneConfig(_current);
            }
        }
    }

    public AppConfig Load()
    {
        lock (_lock)
        {
            if (File.Exists(_configPath))
            {
                try
                {
                    string json = File.ReadAllText(_configPath);
                    var loaded = JsonSerializer.Deserialize<AppConfig>(json);
                    if (loaded != null)
                    {
                        loaded.FadeDuration = Math.Clamp(loaded.FadeDuration <= 0 ? 1.0 : loaded.FadeDuration, 0.1, 10.0);
                        loaded.LanPort = loaded.LanPort is >= 1024 and <= 65535 ? loaded.LanPort : 18080;
                        loaded.PinCode = string.IsNullOrWhiteSpace(loaded.PinCode) ? "1234" : loaded.PinCode.Trim();
                        loaded.Tracks ??= new();
                        _current = loaded;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to parse bgm_config.json: {ex.Message}");
                }
            }
            return CloneConfig(_current);
        }
    }

    public void Update(Action<AppConfig> mutator, bool immediate = false)
    {
        lock (_lock)
        {
            if (_disposed) return;
            mutator(_current);

            if (immediate)
            {
                _debounceCts?.Cancel();
                WriteToDiskLocked();
                return;
            }

            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            var cts = new CancellationTokenSource();
            _debounceCts = cts;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(250, cts.Token);
                    lock (_lock)
                    {
                        if (!cts.IsCancellationRequested && !_disposed)
                        {
                            WriteToDiskLocked();
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                }
            });
        }
    }

    public void SaveNow(Action<AppConfig>? mutator = null)
    {
        lock (_lock)
        {
            if (_disposed) return;
            _debounceCts?.Cancel();
            mutator?.Invoke(_current);
            WriteToDiskLocked();
        }
    }

    private void WriteToDiskLocked()
    {
        try
        {
            string json = JsonSerializer.Serialize(_current, JsonOptions);
            File.WriteAllText(_configPath, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Failed to save bgm_config.json: {ex.Message}");
        }
    }

    private static AppConfig CloneConfig(AppConfig src) => new()
    {
        DeviceId = src.DeviceId,
        DeviceName = src.DeviceName,
        FadeDuration = src.FadeDuration,
        LanPort = src.LanPort,
        PinEnabled = src.PinEnabled,
        PinCode = src.PinCode,
        Tracks = src.Tracks.Select(t => new TrackConfig
        {
            Path = t.Path,
            Volume = t.Volume,
            Loop = t.Loop,
            Boost = t.Boost,
            IsUploaded = t.IsUploaded
        }).ToList()
    };

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _debounceCts?.Cancel();
            WriteToDiskLocked();
            _debounceCts?.Dispose();
            _disposed = true;
        }
    }
}
