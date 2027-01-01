import { useEffect, useRef, useState } from "react";
import {
  Play,
  Pause,
  TrendingDown,
  GripVertical,
  ArrowUp,
  ArrowDown,
  Trash2,
  Minus,
  Plus,
} from "lucide-react";
import { TrackDto } from "../types";

interface TrackRowProps {
  track: TrackDto;
  index: number;
  totalCount: number;
  isDragging: boolean;
  isDragOver: boolean;
  onTogglePlay: (id: string) => void;
  onFadeOut: (id: string) => void;
  onSeek: (id: string, positionMs: number) => void;
  onVolumeChange: (id: string, volume: number) => void;
  onLoopToggle: (id: string, loop: boolean) => void;
  onBoostToggle: (id: string, boost: boolean) => void;
  onDelete: (id: string) => void;
  onMoveStep: (index: number, delta: -1 | 1) => void;
  onDragStart: (index: number) => void;
  onDragOver: (e: React.DragEvent, index: number) => void;
  onDrop: (index: number) => void;
  onDragEnd: () => void;
}

function formatMs(ms: number): string {
  const safe = Math.max(0, Math.floor(ms));
  const totalSec = Math.floor(safe / 1000);
  const m = Math.floor(totalSec / 60);
  const s = totalSec % 60;
  return `${String(m).padStart(2, "0")}:${String(s).padStart(2, "0")}`;
}

export function TrackRow({
  track,
  index,
  totalCount,
  isDragging,
  isDragOver,
  onTogglePlay,
  onFadeOut,
  onSeek,
  onVolumeChange,
  onLoopToggle,
  onBoostToggle,
  onDelete,
  onMoveStep,
  onDragStart,
  onDragOver,
  onDrop,
  onDragEnd,
}: TrackRowProps) {
  const [seekPreviewMs, setSeekPreviewMs] = useState<number | null>(null);
  const [volPreview, setVolPreview] = useState<number | null>(null);
  const [allowMouseDrag, setAllowMouseDrag] = useState(false);
  const volThrottleRef = useRef<number>(0);

  useEffect(() => {
    setSeekPreviewMs(null);
  }, [track.id]);

  const effectivePosMs = seekPreviewMs ?? track.positionMs;
  const effectiveVol = volPreview ?? track.volume;
  const seekPct =
    track.durationMs > 0
      ? Math.min(100, Math.max(0, (effectivePosMs / track.durationMs) * 100))
      : 0;

  const isPlaying = track.status === "playing";
  const isFading = track.status === "fading";
  const isPaused = track.status === "paused";

  const playLabel = isPlaying ? "暂停" : isPaused ? "继续" : isFading ? "恢复" : "播放";

  const rowClasses = [
    "track-row",
    isPlaying ? "is-playing" : "",
    isFading ? "is-fading" : "",
    isPaused ? "is-paused" : "",
    isDragging ? "is-dragging" : "",
    isDragOver ? "is-drag-over" : "",
  ]
    .filter(Boolean)
    .join(" ");

  const handleVolumeInput = (val: number) => {
    setVolPreview(val);
    const now = Date.now();
    if (now - volThrottleRef.current >= 70) {
      volThrottleRef.current = now;
      onVolumeChange(track.id, val);
    }
  };

  const commitVolume = (val: number) => {
    setVolPreview(null);
    onVolumeChange(track.id, val);
  };

  const stepVolume = (delta: number) => {
    const next = Math.min(100, Math.max(0, effectiveVol + delta));
    commitVolume(next);
  };

  return (
    <article
      className={rowClasses}
      draggable={allowMouseDrag}
      onDragStart={() => onDragStart(index)}
      onDragOver={(e) => onDragOver(e, index)}
      onDrop={() => onDrop(index)}
      onDragEnd={() => {
        setAllowMouseDrag(false);
        onDragEnd();
      }}
    >
      <div className="track-top">
        <span
          className="drag-handle"
          title="拖拽调整顺序"
          aria-hidden="true"
          onPointerDown={(e) => {
            if (e.pointerType !== "touch") {
              setAllowMouseDrag(true);
            }
          }}
          onPointerUp={() => setAllowMouseDrag(false)}
        >
          <GripVertical size={18} />
        </span>

        <div className="track-actions-left">
          <button
            type="button"
            className={`btn btn-play ${isPlaying ? "active" : ""}`}
            onClick={() => onTogglePlay(track.id)}
          >
            {isPlaying ? <Pause size={16} /> : <Play size={16} fill="currentColor" />}
            <span>{playLabel}</span>
          </button>

          <button
            type="button"
            className={`btn btn-fade-track ${isFading ? "is-fading" : ""}`}
            disabled={!isPlaying}
            onClick={() => onFadeOut(track.id)}
          >
            <TrendingDown size={16} />
            <span>
              {isFading ? `${Math.round((1 - track.fadeProgress) * 100)}%` : "渐隐"}
            </span>
          </button>
        </div>

        <div className="track-title-wrap">
          <h3 className={`track-title ${track.boost ? "boosted" : ""}`} title={track.path}>
            {track.name}
          </h3>
          <div className="mobile-utility-btns">
            <button
              type="button"
              className="icon-btn mobile-util-btn"
              disabled={index === 0}
              aria-label={`上移 ${track.name}`}
              onClick={() => onMoveStep(index, -1)}
            >
              <ArrowUp size={16} />
            </button>
            <button
              type="button"
              className="icon-btn mobile-util-btn"
              disabled={index === totalCount - 1}
              aria-label={`下移 ${track.name}`}
              onClick={() => onMoveStep(index, 1)}
            >
              <ArrowDown size={16} />
            </button>
            <button
              type="button"
              className="icon-btn mobile-util-btn mobile-util-delete"
              aria-label={`移除 ${track.name}`}
              onClick={() => onDelete(track.id)}
            >
              <Trash2 size={16} />
            </button>
          </div>
        </div>

        <div className="track-actions-right">
          <button
            type="button"
            className={`btn btn-boost ${track.boost ? "active" : ""}`}
            aria-pressed={track.boost}
            title="实时 200% (+6dB) 音量增益"
            onClick={() => onBoostToggle(track.id, !track.boost)}
          >
            <span className="tabular">200%</span>
          </button>

          <button
            type="button"
            className="btn btn-delete desktop-delete-btn"
            aria-label={`删除 ${track.name}`}
            title="移除音轨"
            onClick={() => onDelete(track.id)}
          >
            <Trash2 size={16} />
          </button>
        </div>
      </div>

      <div className="track-bottom">
        <div className="seek-group">
          <span className="time-readout tabular">
            {formatMs(effectivePosMs)} / {formatMs(track.durationMs)}
          </span>
          <input
            type="range"
            className="range-slider"
            aria-label={`${track.name} 播放进度`}
            min={0}
            max={Math.max(1, track.durationMs)}
            value={Math.min(effectivePosMs, Math.max(1, track.durationMs))}
            style={{ "--progress": `${seekPct}%` } as React.CSSProperties}
            onChange={(e) => setSeekPreviewMs(Number(e.target.value))}
            onPointerUp={(e) => {
              const target = Number((e.target as HTMLInputElement).value);
              setSeekPreviewMs(null);
              onSeek(track.id, target);
            }}
            onKeyUp={(e) => {
              const target = Number((e.target as HTMLInputElement).value);
              setSeekPreviewMs(null);
              onSeek(track.id, target);
            }}
          />
        </div>

        <div className="track-mix-controls">
          <label className="switch-label">
            <input
              type="checkbox"
              className="switch-input"
              checked={track.loop}
              onChange={(e) => onLoopToggle(track.id, e.target.checked)}
            />
            <span className="switch-track">
              <span className="switch-thumb" />
            </span>
            <span>循环</span>
          </label>

          <div className="volume-group">
            <button
              type="button"
              className="vol-step-btn"
              aria-label={`降低 ${track.name} 音量`}
              onClick={() => stepVolume(-10)}
            >
              <Minus size={14} />
            </button>
            <input
              type="range"
              className="range-slider volume-slider"
              aria-label={`${track.name} 音量`}
              min={0}
              max={100}
              value={effectiveVol}
              style={{ "--progress": `${effectiveVol}%` } as React.CSSProperties}
              onChange={(e) => handleVolumeInput(Number(e.target.value))}
              onPointerUp={(e) => commitVolume(Number((e.target as HTMLInputElement).value))}
              onKeyUp={(e) => commitVolume(Number((e.target as HTMLInputElement).value))}
            />
            <button
              type="button"
              className="vol-step-btn"
              aria-label={`提高 ${track.name} 音量`}
              onClick={() => stepVolume(10)}
            >
              <Plus size={14} />
            </button>
            <span className="volume-readout tabular">{effectiveVol}%</span>
          </div>
        </div>
      </div>
    </article>
  );
}
