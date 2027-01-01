using System.Text.Json.Serialization;

namespace EasyPlayer.Models;

public sealed class AppConfig
{
    [JsonPropertyName("device_id")]
    public string? DeviceId { get; set; }

    [JsonPropertyName("device_name")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonPropertyName("fade_duration")]
    public double FadeDuration { get; set; } = 1.0;

    [JsonPropertyName("lan_port")]
    public int LanPort { get; set; } = 18080;

    [JsonPropertyName("pin_enabled")]
    public bool PinEnabled { get; set; } = false;

    [JsonPropertyName("pin_code")]
    public string PinCode { get; set; } = "1234";

    [JsonPropertyName("tracks")]
    public List<TrackConfig> Tracks { get; set; } = new();
}

public sealed class TrackConfig
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("volume")]
    public int Volume { get; set; } = 100;

    [JsonPropertyName("loop")]
    public bool Loop { get; set; } = true;

    [JsonPropertyName("boost")]
    public bool Boost { get; set; } = false;

    [JsonPropertyName("is_uploaded")]
    public bool IsUploaded { get; set; } = false;
}
