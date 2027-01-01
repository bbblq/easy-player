import { useCallback, useEffect, useRef, useState } from "react";
import { Plus, Upload } from "lucide-react";
import {
  api,
  buildWsUrl,
  isWebViewHost,
  postDroppedFilesToWebView,
  saveToken,
  UnauthorizedError,
} from "./api";
import { HeaderBar } from "./components/HeaderBar";
import { LanModal } from "./components/LanModal";
import { PinGate } from "./components/PinGate";
import { TrackRow } from "./components/TrackRow";
import { AppStateDto, TickDto } from "./types";

export function App() {
  const [authChecked, setAuthChecked] = useState(false);
  const [authorized, setAuthorized] = useState(false);
  const [isLoopback, setIsLoopback] = useState(true);

  const [state, setState] = useState<AppStateDto | null>(null);
  const [masterPeak, setMasterPeak] = useState(0);
  const [wsConnected, setWsConnected] = useState(false);
  const [statusBanner, setStatusBanner] = useState<{ text: string; isError?: boolean } | null>(
    null
  );
  const [showLanModal, setShowLanModal] = useState(false);
  const [isDraggingFiles, setIsDraggingFiles] = useState(false);

  const [dragIndex, setDragIndex] = useState<number | null>(null);
  const [dragOverIndex, setDragOverIndex] = useState<number | null>(null);

  const fileUploadInputRef = useRef<HTMLInputElement | null>(null);
  const dragDepthRef = useRef(0);

  const loadInitialData = useCallback(async () => {
    try {
      const auth = await api.getAuthStatus();
      setIsLoopback(auth.isLoopback);
      setAuthorized(auth.authorized);
      setAuthChecked(true);

      if (auth.authorized) {
        const snapshot = await api.getState();
        setState(snapshot);
      }
    } catch (err) {
      if (err instanceof UnauthorizedError) {
        setAuthorized(false);
        setAuthChecked(true);
      } else {
        setStatusBanner({
          text: err instanceof Error ? err.message : "无法连接到 EasyPlayer 服务",
          isError: true,
        });
      }
    }
  }, []);

  useEffect(() => {
    void loadInitialData();
  }, [loadInitialData]);

  // WebSocket live state & 200ms playback tick subscription
  useEffect(() => {
    if (!authChecked || !authorized) return;

    let socket: WebSocket | null = null;
    let reconnectTimer: number | undefined;
    let disposed = false;

    const connect = () => {
      if (disposed) return;
      socket = new WebSocket(buildWsUrl());

      socket.onopen = () => {
        if (!disposed) {
          setWsConnected(true);
        }
      };

      socket.onmessage = (evt) => {
        try {
          const msg = JSON.parse(evt.data);
          if (msg.type === "state" && msg.data) {
            setState(msg.data as AppStateDto);
          } else if (msg.type === "tick") {
            const tick = msg as TickDto;
            setMasterPeak(tick.masterPeak ?? 0);
            const tickMap = new Map(tick.tracks.map((t) => [t.id, t]));
            setState((prev) => {
              if (!prev) return prev;
              return {
                ...prev,
                tracks: prev.tracks.map((t) => {
                  const update = tickMap.get(t.id);
                  if (!update) return t;
                  return {
                    ...t,
                    status: update.status,
                    positionMs: update.positionMs,
                    durationMs: update.durationMs,
                    fadeProgress: update.fadeProgress,
                  };
                }),
              };
            });
          }
        } catch {
          // Ignore malformed message
        }
      };

      socket.onclose = (evt) => {
        setWsConnected(false);
        if (evt.code === 1008 || evt.code === 4401) {
          saveToken(null);
          setAuthorized(false);
          return;
        }
        if (!disposed) {
          reconnectTimer = window.setTimeout(connect, 1500);
        }
      };

      socket.onerror = () => {
        socket?.close();
      };
    };

    connect();

    return () => {
      disposed = true;
      if (reconnectTimer) window.clearTimeout(reconnectTimer);
      socket?.close();
    };
  }, [authChecked, authorized]);

  const handleAction = async (fn: () => Promise<unknown>) => {
    try {
      await fn();
    } catch (err) {
      if (err instanceof UnauthorizedError) {
        saveToken(null);
        setAuthorized(false);
        return;
      }
      setStatusBanner({
        text: err instanceof Error ? err.message : "操作失败",
        isError: true,
      });
    }
  };

  const handleAddTracks = async () => {
    if (isWebViewHost()) {
      await handleAction(() => api.pickLocalFiles());
      return;
    }
    fileUploadInputRef.current?.click();
  };

  const handleUploadSelectedFiles = async (files: FileList | null) => {
    if (!files || files.length === 0) return;
    setStatusBanner({ text: `正在上传 ${files.length} 个音频文件...` });
    try {
      await api.uploadFiles(files);
      setStatusBanner(null);
    } catch (err) {
      setStatusBanner({
        text: err instanceof Error ? err.message : "上传失败",
        isError: true,
      });
    } finally {
      if (fileUploadInputRef.current) {
        fileUploadInputRef.current.value = "";
      }
    }
  };

  // External file drag-and-drop onto console window
  const hasFilesTransfer = (e: React.DragEvent) =>
    Array.from(e.dataTransfer.types).includes("Files");

  const handleWindowDragEnter = (e: React.DragEvent) => {
    if (!hasFilesTransfer(e)) return;
    e.preventDefault();
    dragDepthRef.current += 1;
    setIsDraggingFiles(true);
  };

  const handleWindowDragOver = (e: React.DragEvent) => {
    if (!hasFilesTransfer(e)) return;
    e.preventDefault();
  };

  const handleWindowDragLeave = (e: React.DragEvent) => {
    if (!hasFilesTransfer(e)) return;
    e.preventDefault();
    dragDepthRef.current = Math.max(0, dragDepthRef.current - 1);
    if (dragDepthRef.current === 0) {
      setIsDraggingFiles(false);
    }
  };

  const handleWindowDrop = async (e: React.DragEvent) => {
    if (!hasFilesTransfer(e)) return;
    e.preventDefault();
    dragDepthRef.current = 0;
    setIsDraggingFiles(false);

    if (e.dataTransfer.files.length === 0) return;

    if (postDroppedFilesToWebView(e.dataTransfer.files)) {
      return;
    }
    await handleUploadSelectedFiles(e.dataTransfer.files);
  };

  // Track reordering
  const commitReorder = (fromIdx: number, toIdx: number) => {
    if (!state || fromIdx === toIdx || fromIdx < 0 || toIdx < 0) return;
    const next = [...state.tracks];
    const [moved] = next.splice(fromIdx, 1);
    next.splice(toIdx, 0, moved);
    setState({ ...state, tracks: next });
    void handleAction(() => api.reorderTracks(next.map((t) => t.id)));
  };

  if (!authChecked) {
    return (
      <div className="pin-gate-wrap">
        <p style={{ color: "var(--text-secondary)" }}>正在连接控制台...</p>
      </div>
    );
  }

  if (!authorized) {
    return <PinGate onVerified={() => void loadInitialData()} />;
  }

  const tracks = state?.tracks ?? [];
  const hasPlayingTracks = tracks.some((t) => t.status === "playing");

  return (
    <div
      className="app-shell"
      onDragEnter={handleWindowDragEnter}
      onDragOver={handleWindowDragOver}
      onDragLeave={handleWindowDragLeave}
      onDrop={handleWindowDrop}
    >
      <input
        ref={fileUploadInputRef}
        type="file"
        accept=".mp3,.wav,.ogg,.flac,.m4a,.aac,.wma,audio/*"
        multiple
        hidden
        onChange={(e) => void handleUploadSelectedFiles(e.target.files)}
      />

      <HeaderBar
        devices={state?.devices ?? []}
        selectedDeviceId={state?.deviceId ?? ""}
        fadeDuration={state?.fadeDuration ?? 1.0}
        lan={
          state?.lan ?? {
            port: 18080,
            primaryUrl: window.location.origin,
            urls: [],
            pinEnabled: false,
            pinCode: "",
          }
        }
        masterPeak={masterPeak}
        hasPlayingTracks={hasPlayingTracks}
        hasAnyTracks={tracks.length > 0}
        onSelectDevice={(id) => {
          const dev = state?.devices.find((d) => d.id === id);
          void handleAction(() => api.switchDevice(id, dev?.name));
        }}
        onRefreshDevices={() => void handleAction(() => api.refreshDevices())}
        onChangeFadeDuration={(sec) => {
          setState((prev) => (prev ? { ...prev, fadeDuration: sec } : prev));
          void handleAction(() => api.setFadeDuration(sec));
        }}
        onOpenLanModal={() => setShowLanModal(true)}
        onAddTracks={() => void handleAddTracks()}
        onFadeAll={() => void handleAction(() => api.fadeAll())}
        onKillAll={() => void handleAction(() => api.killAll())}
      />

      {(statusBanner || !wsConnected) && (
        <div className="status-strip">
          <div className={`status-strip-inner ${statusBanner?.isError ? "error" : ""}`}>
            <span>
              {statusBanner?.text ?? "正在同步控制台连接..."}
            </span>
            {statusBanner && (
              <button
                type="button"
                className="btn btn-surface"
                style={{ height: 30, padding: "0 10px" }}
                onClick={() => setStatusBanner(null)}
              >
                关闭
              </button>
            )}
          </div>
        </div>
      )}

      <main className="console-main">
        {tracks.length === 0 ? (
          <section className="empty-deck">
            <h2>音轨台暂无歌曲</h2>
            <p>
              点击右上角「加歌」或将本地 mp3、wav、ogg、flac、m4a 音频文件直接拖入窗口即可开始现场控台。
            </p>
            <button type="button" className="btn btn-add" onClick={() => void handleAddTracks()}>
              {isWebViewHost() ? <Plus size={16} /> : <Upload size={16} />}
              <span>{isWebViewHost() ? "添加本地音乐" : "上传音频到控制台"}</span>
            </button>
          </section>
        ) : (
          <div className="track-list">
            {tracks.map((track, idx) => (
              <TrackRow
                key={track.id}
                track={track}
                index={idx}
                totalCount={tracks.length}
                isDragging={dragIndex === idx}
                isDragOver={dragOverIndex === idx && dragIndex !== idx}
                onTogglePlay={(id) => void handleAction(() => api.toggleTrack(id))}
                onFadeOut={(id) => void handleAction(() => api.fadeOutTrack(id))}
                onSeek={(id, posMs) => void handleAction(() => api.seekTrack(id, posMs, true))}
                onVolumeChange={(id, vol) => void handleAction(() => api.setTrackVolume(id, vol))}
                onLoopToggle={(id, loop) => void handleAction(() => api.setTrackLoop(id, loop))}
                onBoostToggle={(id, boost) => void handleAction(() => api.setTrackBoost(id, boost))}
                onDelete={(id) => void handleAction(() => api.deleteTrack(id))}
                onMoveStep={(i, delta) => commitReorder(i, i + delta)}
                onDragStart={(i) => setDragIndex(i)}
                onDragOver={(e, i) => {
                  e.preventDefault();
                  setDragOverIndex(i);
                }}
                onDrop={(i) => {
                  if (dragIndex !== null) {
                    commitReorder(dragIndex, i);
                  }
                  setDragIndex(null);
                  setDragOverIndex(null);
                }}
                onDragEnd={() => {
                  setDragIndex(null);
                  setDragOverIndex(null);
                }}
              />
            ))}
          </div>
        )}
      </main>

      {isDraggingFiles && (
        <div className="drop-overlay">
          <div className="drop-overlay-box">
            <h2>松开鼠标添加音轨</h2>
            <p>支持 mp3 / wav / ogg / flac / m4a 格式</p>
          </div>
        </div>
      )}

      {showLanModal && state && (
        <LanModal
          lan={state.lan}
          isLoopback={isLoopback}
          onClose={() => setShowLanModal(false)}
          onSaveSettings={async (pinEnabled, pinCode, lanPort) => {
            await api.saveLanSettings(pinEnabled, pinCode, lanPort);
          }}
        />
      )}
    </div>
  );
}

export default App;
