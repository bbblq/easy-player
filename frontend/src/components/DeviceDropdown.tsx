import { useEffect, useRef, useState } from "react";
import { Check, ChevronDown, Volume2 } from "lucide-react";
import { DeviceDto } from "../types";

interface DeviceDropdownProps {
  devices: DeviceDto[];
  selectedDeviceId: string;
  onSelect: (deviceId: string) => void;
}

export function DeviceDropdown({ devices, selectedDeviceId, onSelect }: DeviceDropdownProps) {
  const [open, setOpen] = useState(false);
  const rootRef = useRef<HTMLDivElement | null>(null);

  const selected =
    devices.find((d) => d.id === selectedDeviceId) ??
    devices.find((d) => d.isDefault) ??
    devices[0];

  const triggerLabel = selected
    ? `${selected.name}${selected.isDefault ? " (默认)" : ""}`
    : "无可用输出设备";

  useEffect(() => {
    if (!open) return;

    const handlePointerDown = (e: PointerEvent) => {
      if (rootRef.current && !rootRef.current.contains(e.target as Node)) {
        setOpen(false);
      }
    };

    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        setOpen(false);
      }
    };

    document.addEventListener("pointerdown", handlePointerDown);
    document.addEventListener("keydown", handleKeyDown);
    return () => {
      document.removeEventListener("pointerdown", handlePointerDown);
      document.removeEventListener("keydown", handleKeyDown);
    };
  }, [open]);

  return (
    <div className="device-dropdown" ref={rootRef}>
      <button
        type="button"
        className={`device-trigger ${open ? "is-open" : ""}`}
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-label="音频输出设备"
        disabled={devices.length === 0}
        onClick={() => setOpen((prev) => !prev)}
      >
        <Volume2 size={16} className="device-trigger-icon" aria-hidden="true" />
        <span className="device-trigger-text">{triggerLabel}</span>
        <ChevronDown size={16} className="device-trigger-chevron" aria-hidden="true" />
      </button>

      {open && devices.length > 0 && (
        <div className="device-menu" role="listbox" aria-label="选择音频输出设备">
          {devices.map((d) => {
            const isSelected = d.id === selectedDeviceId;
            return (
              <button
                key={d.id}
                type="button"
                role="option"
                aria-selected={isSelected}
                className={`device-option ${isSelected ? "is-selected" : ""}`}
                onClick={() => {
                  setOpen(false);
                  if (d.id !== selectedDeviceId) {
                    onSelect(d.id);
                  }
                }}
              >
                <span className="device-option-label">
                  <span className="device-option-name">{d.name}</span>
                  {d.isDefault && <span className="device-option-default">默认</span>}
                </span>
                {isSelected && <Check size={16} className="device-option-check" aria-hidden="true" />}
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
}
