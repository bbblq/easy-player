import { RefreshCw, Wifi, Plus, VolumeX, Square, Minus } from "lucide-react";
import { DeviceDto, LanInfoDto } from "../types";
import { DeviceDropdown } from "./DeviceDropdown";

interface HeaderBarProps {
  devices: DeviceDto[];
  selectedDeviceId: string;
  fadeDuration: number;
  lan: LanInfoDto;
  masterPeak: number;
  hasPlayingTracks: boolean;
  hasAnyTracks: boolean;
  onSelectDevice: (deviceId: string) => void;
  onRefreshDevices: () => void;
  onChangeFadeDuration: (seconds: number) => void;
  onOpenLanModal: () => void;
  onAddTracks: () => void;
  onFadeAll: () => void;
  onKillAll: () => void;
}

export function HeaderBar({
  devices,
  selectedDeviceId,
  fadeDuration,
  lan,
  masterPeak,
  hasPlayingTracks,
  hasAnyTracks,
  onSelectDevice,
  onRefreshDevices,
  onChangeFadeDuration,
  onOpenLanModal,
  onAddTracks,
  onFadeAll,
  onKillAll,
}: HeaderBarProps) {
  const meterPct = Math.min(100, Math.round(masterPeak * 100));
  const lanDisplay = lan.primaryUrl.replace(/^https?:\/\//, "");

  const stepFade = (delta: number) => {
    const next = Math.round(Math.min(10, Math.max(0.1, fadeDuration + delta)) * 10) / 10;
    onChangeFadeDuration(next);
  };

  return (
    <>
      <header className="console-header">
        <div className="console-header-inner">
          <div className="header-left">
            <div className="brand-wordmark">
              <span className="brand-meter" aria-hidden="true">
                <span className="brand-meter-fill" style={{ height: `${meterPct}%` }} />
              </span>
              <span>EasyPlayer</span>
            </div>

            <div className="device-control">
              <DeviceDropdown
                devices={devices}
                selectedDeviceId={selectedDeviceId}
                onSelect={onSelectDevice}
              />
              <button
                type="button"
                className="icon-btn"
                title="刷新音频输出设备"
                aria-label="刷新音频输出设备"
                onClick={onRefreshDevices}
              >
                <RefreshCw size={16} />
              </button>
            </div>

            <div className="fade-duration-control">
              <span className="fade-duration-label">渐隐</span>
              <button
                type="button"
                className="fade-step-btn"
                aria-label="减少渐隐时长"
                onClick={() => stepFade(-0.5)}
              >
                <Minus size={14} />
              </button>
              <input
                type="number"
                className="fade-duration-input"
                aria-label="渐隐时长（秒）"
                min={0.1}
                max={10}
                step={0.5}
                value={fadeDuration}
                onChange={(e) => {
                  const v = parseFloat(e.target.value);
                  if (!Number.isNaN(v)) {
                    onChangeFadeDuration(Math.min(10, Math.max(0.1, v)));
                  }
                }}
              />
              <span className="fade-duration-unit">s</span>
              <button
                type="button"
                className="fade-step-btn"
                aria-label="增加渐隐时长"
                onClick={() => stepFade(0.5)}
              >
                <Plus size={14} />
              </button>
            </div>
          </div>

          <div className="header-right">
            <button
              type="button"
              className="btn btn-lan"
              onClick={onOpenLanModal}
              title="打开局域网控制面板信息"
              aria-label="打开局域网控制面板"
            >
              <Wifi size={16} />
              <span className="lan-url-text tabular">{lanDisplay}</span>
            </button>

            <button type="button" className="btn btn-add desktop-master-btn" onClick={onAddTracks}>
              <Plus size={16} />
              <span>加歌</span>
            </button>

            <button
              type="button"
              className="btn btn-fade-all desktop-master-btn"
              disabled={!hasPlayingTracks}
              onClick={onFadeAll}
            >
              <VolumeX size={16} />
              <span>全部渐隐</span>
            </button>

            <button
              type="button"
              className="btn btn-kill-all desktop-master-btn"
              disabled={!hasAnyTracks}
              onClick={onKillAll}
            >
              <Square size={14} fill="currentColor" />
              <span>急停</span>
            </button>
          </div>
        </div>
      </header>

      <nav className="mobile-master-dock" aria-label="快捷总控">
        <button type="button" className="btn btn-add" onClick={onAddTracks}>
          <Plus size={18} />
          <span>加歌</span>
        </button>

        <button
          type="button"
          className="btn btn-fade-all"
          disabled={!hasPlayingTracks}
          onClick={onFadeAll}
        >
          <VolumeX size={18} />
          <span>全部渐隐</span>
        </button>

        <button
          type="button"
          className="btn btn-kill-all"
          disabled={!hasAnyTracks}
          onClick={onKillAll}
        >
          <Square size={15} fill="currentColor" />
          <span>急停</span>
        </button>
      </nav>
    </>
  );
}
