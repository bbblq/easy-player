import { AppStateDto, AuthStatusDto, LanInfoDto } from "./types";

const TOKEN_KEY = "easyplayer_pin_token";

export function getSavedToken(): string | null {
  try {
    return localStorage.getItem(TOKEN_KEY);
  } catch {
    return null;
  }
}

export function saveToken(token: string | null): void {
  try {
    if (token) {
      localStorage.setItem(TOKEN_KEY, token);
    } else {
      localStorage.removeItem(TOKEN_KEY);
    }
  } catch {
    // Ignore storage errors
  }
}

export function isWebViewHost(): boolean {
  const w = window as unknown as {
    chrome?: {
      webview?: {
        postMessageWithAdditionalObjects?: (msg: string, objs: unknown[]) => void;
      };
    };
  };
  return Boolean(w.chrome?.webview?.postMessageWithAdditionalObjects);
}

export function postDroppedFilesToWebView(files: FileList): boolean {
  const w = window as unknown as {
    chrome?: {
      webview?: {
        postMessageWithAdditionalObjects?: (msg: string, objs: unknown[]) => void;
      };
    };
  };
  if (!w.chrome?.webview?.postMessageWithAdditionalObjects) {
    return false;
  }
  w.chrome.webview.postMessageWithAdditionalObjects("drop-files", Array.from(files));
  return true;
}

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const token = getSavedToken();
  const headers = new Headers(init?.headers ?? {});
  if (token && !headers.has("X-EasyPlayer-Token")) {
    headers.set("X-EasyPlayer-Token", token);
  }
  if (init?.body && !(init.body instanceof FormData) && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }

  const res = await fetch(url, { ...init, headers });
  if (res.status === 401) {
    throw new UnauthorizedError();
  }
  if (!res.ok) {
    let msg = `请求失败 (${res.status})`;
    try {
      const data = await res.json();
      if (data?.error) msg = data.error;
    } catch {
      // Ignore parse error
    }
    throw new Error(msg);
  }
  return res.json() as Promise<T>;
}

export class UnauthorizedError extends Error {
  constructor() {
    super("PIN authentication required");
  }
}

export const api = {
  getAuthStatus: () => request<AuthStatusDto>("/api/auth/status"),

  verifyPin: async (pin: string) => {
    const res = await request<{ token: string }>("/api/auth/verify", {
      method: "POST",
      body: JSON.stringify({ pin }),
    });
    saveToken(res.token);
    return res.token;
  },

  getState: () => request<AppStateDto>("/api/state"),

  refreshDevices: () =>
    request("/api/devices/refresh", { method: "POST" }),

  switchDevice: (deviceId: string, deviceName?: string) =>
    request("/api/device", {
      method: "POST",
      body: JSON.stringify({ deviceId, deviceName }),
    }),

  setFadeDuration: (fadeDuration: number) =>
    request("/api/fade-duration", {
      method: "POST",
      body: JSON.stringify({ fadeDuration }),
    }),

  pickLocalFiles: () =>
    request("/api/local/pick-files", { method: "POST" }),

  uploadFiles: async (files: FileList | File[]) => {
    const form = new FormData();
    Array.from(files).forEach((f) => form.append("files", f));
    return request("/api/tracks/upload", {
      method: "POST",
      body: form,
    });
  },

  reorderTracks: (orderedIds: string[]) =>
    request("/api/tracks/reorder", {
      method: "POST",
      body: JSON.stringify({ orderedIds }),
    }),

  deleteTrack: (id: string) =>
    request(`/api/tracks/${encodeURIComponent(id)}`, { method: "DELETE" }),

  toggleTrack: (id: string) =>
    request(`/api/tracks/${encodeURIComponent(id)}/toggle`, { method: "POST" }),

  fadeOutTrack: (id: string) =>
    request(`/api/tracks/${encodeURIComponent(id)}/fade-out`, { method: "POST" }),

  seekTrack: (id: string, positionMs: number, autoPlay = true) =>
    request(`/api/tracks/${encodeURIComponent(id)}/seek`, {
      method: "POST",
      body: JSON.stringify({ positionMs, autoPlay }),
    }),

  setTrackVolume: (id: string, volume: number) =>
    request(`/api/tracks/${encodeURIComponent(id)}/volume`, {
      method: "POST",
      body: JSON.stringify({ volume }),
    }),

  setTrackLoop: (id: string, loop: boolean) =>
    request(`/api/tracks/${encodeURIComponent(id)}/loop`, {
      method: "POST",
      body: JSON.stringify({ loop }),
    }),

  setTrackBoost: (id: string, boost: boolean) =>
    request(`/api/tracks/${encodeURIComponent(id)}/boost`, {
      method: "POST",
      body: JSON.stringify({ boost }),
    }),

  fadeAll: () => request("/api/master/fade-all", { method: "POST" }),
  killAll: () => request("/api/master/kill-all", { method: "POST" }),

  saveLanSettings: (pinEnabled: boolean, pinCode: string, lanPort: number) =>
    request<LanInfoDto>("/api/settings/lan", {
      method: "POST",
      body: JSON.stringify({ pinEnabled, pinCode, lanPort }),
    }),
};

export function buildWsUrl(): string {
  const proto = window.location.protocol === "https:" ? "wss:" : "ws:";
  const token = getSavedToken();
  const qs = token ? `?token=${encodeURIComponent(token)}` : "";
  return `${proto}//${window.location.host}/ws${qs}`;
}
