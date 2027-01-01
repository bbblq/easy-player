export type TrackStatus = "stopped" | "playing" | "paused" | "fading";

export interface TrackDto {
  id: string;
  name: string;
  path: string;
  status: TrackStatus;
  volume: number;
  loop: boolean;
  boost: boolean;
  durationMs: number;
  positionMs: number;
  fadeProgress: number;
  isUploaded: boolean;
}

export interface DeviceDto {
  id: string;
  name: string;
  isDefault: boolean;
  isSelected: boolean;
}

export interface LanAddressDto {
  interfaceName: string;
  ip: string;
  url: string;
  isRecommended: boolean;
}

export interface LanInfoDto {
  port: number;
  primaryUrl: string;
  urls: LanAddressDto[];
  pinEnabled: boolean;
  pinCode: string;
}

export interface AppStateDto {
  deviceId: string;
  deviceName: string;
  fadeDuration: number;
  devices: DeviceDto[];
  tracks: TrackDto[];
  lan: LanInfoDto;
}

export interface TrackTickDto {
  id: string;
  status: TrackStatus;
  positionMs: number;
  durationMs: number;
  fadeProgress: number;
}

export interface TickDto {
  type: "tick";
  masterPeak: number;
  tracks: TrackTickDto[];
}

export interface AuthStatusDto {
  pinRequired: boolean;
  authorized: boolean;
  isLoopback: boolean;
}
