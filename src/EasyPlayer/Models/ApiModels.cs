namespace EasyPlayer.Models;

public sealed record TrackDto(
    string Id,
    string Name,
    string Path,
    string Status,
    int Volume,
    bool Loop,
    bool Boost,
    long DurationMs,
    long PositionMs,
    double FadeProgress,
    bool IsUploaded
);

public sealed record DeviceDto(
    string Id,
    string Name,
    bool IsDefault,
    bool IsSelected
);

public sealed record LanAddressDto(
    string InterfaceName,
    string Ip,
    string Url,
    bool IsRecommended
);

public sealed record LanInfoDto(
    int Port,
    string PrimaryUrl,
    List<LanAddressDto> Urls,
    bool PinEnabled,
    string PinCode
);

public sealed record AppStateDto(
    string DeviceId,
    string DeviceName,
    double FadeDuration,
    List<DeviceDto> Devices,
    List<TrackDto> Tracks,
    LanInfoDto Lan
);

public sealed record TrackTickDto(
    string Id,
    string Status,
    long PositionMs,
    long DurationMs,
    double FadeProgress
);

public sealed record TickDto(
    string Type,
    float MasterPeak,
    List<TrackTickDto> Tracks
);

public sealed record SwitchDeviceRequest(string? DeviceId, string? DeviceName);
public sealed record FadeDurationRequest(double FadeDuration);
public sealed record AddPathsRequest(List<string> Paths);
public sealed record ReorderTracksRequest(List<string> OrderedIds);
public sealed record SeekRequest(long PositionMs, bool? AutoPlay);
public sealed record VolumeRequest(int Volume);
public sealed record LoopRequest(bool Loop);
public sealed record BoostRequest(bool Boost);
public sealed record LanSettingsRequest(bool PinEnabled, string? PinCode, int? LanPort);
public sealed record VerifyPinRequest(string Pin);
