import { useEffect, useState } from "react";
import QRCode from "qrcode";
import { Check, Copy, X } from "lucide-react";
import { LanInfoDto } from "../types";

interface LanModalProps {
  lan: LanInfoDto;
  isLoopback: boolean;
  onClose: () => void;
  onSaveSettings: (pinEnabled: boolean, pinCode: string, lanPort: number) => Promise<void>;
}

export function LanModal({ lan, isLoopback, onClose, onSaveSettings }: LanModalProps) {
  const [selectedUrl, setSelectedUrl] = useState(lan.primaryUrl);
  const [qrSvg, setQrSvg] = useState("");
  const [copied, setCopied] = useState(false);

  const [pinEnabled, setPinEnabled] = useState(lan.pinEnabled);
  const [pinCode, setPinCode] = useState(lan.pinCode || "1234");
  const [lanPort, setLanPort] = useState(lan.port);
  const [saving, setSaving] = useState(false);
  const [saveMessage, setSaveMessage] = useState<string | null>(null);

  useEffect(() => {
    setSelectedUrl((prev) =>
      lan.urls.some((u) => u.url === prev) ? prev : lan.primaryUrl
    );
  }, [lan.primaryUrl, lan.urls]);

  useEffect(() => {
    setPinEnabled(lan.pinEnabled);
    if (lan.pinCode) {
      setPinCode(lan.pinCode);
    }
    setLanPort(lan.port);
  }, [lan.pinEnabled, lan.pinCode, lan.port]);

  useEffect(() => {
    let active = true;
    QRCode.toString(selectedUrl, {
      type: "svg",
      margin: 1,
      color: { dark: "#0E1116", light: "#FFFFFF" },
    })
      .then((svg) => {
        if (active) setQrSvg(svg);
      })
      .catch(() => {
        if (active) setQrSvg("");
      });
    return () => {
      active = false;
    };
  }, [selectedUrl]);

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(selectedUrl);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      // Fallback ignored
    }
  };

  const handleSave = async () => {
    setSaving(true);
    setSaveMessage(null);
    try {
      await onSaveSettings(pinEnabled, pinCode.trim() || "1234", lanPort);
      setSaveMessage(
        lanPort !== lan.port ? "已保存，端口修改将在重启软件后生效" : "局域网设置已保存"
      );
    } catch (err) {
      setSaveMessage(err instanceof Error ? err.message : "保存失败");
    } finally {
      setSaving(false);
    }
  };

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div
        className="modal-panel"
        role="dialog"
        aria-modal="true"
        aria-label="局域网控制面板"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="modal-header">
          <h2>局域网控制面板</h2>
          <button
            type="button"
            className="icon-btn"
            aria-label="关闭窗口"
            onClick={onClose}
          >
            <X size={18} />
          </button>
        </div>

        <div className="qr-stage">
          {qrSvg && (
            <div
              className="qr-frame"
              aria-label="局域网控制面板二维码"
              dangerouslySetInnerHTML={{ __html: qrSvg }}
            />
          )}

          {lan.urls.length > 1 && (
            <div className="field-group" style={{ width: "100%" }}>
              <label className="field-label" htmlFor="lan-adapter-select">
                选择网卡地址
              </label>
              <select
                id="lan-adapter-select"
                className="field-select"
                value={selectedUrl}
                onChange={(e) => setSelectedUrl(e.target.value)}
              >
                {lan.urls.map((item) => (
                  <option key={item.url} value={item.url}>
                    {item.interfaceName} — {item.ip}
                    {item.isRecommended ? " (推荐)" : ""}
                  </option>
                ))}
              </select>
            </div>
          )}

          <div className="lan-url-row">
            <input
              type="text"
              readOnly
              className="lan-url-input tabular"
              aria-label="局域网访问地址"
              value={selectedUrl}
            />
            <button type="button" className="btn btn-surface" onClick={handleCopy}>
              {copied ? <Check size={16} /> : <Copy size={16} />}
              <span>{copied ? "已复制" : "复制"}</span>
            </button>
          </div>
          <p className="field-hint">
            手机、平板或另一台电脑连入同一局域网后，扫码或浏览器打开上方地址即可远程切歌、调音量并切换宿主机音频输出设备。
          </p>
        </div>

        <div className="settings-divider" />

        <div className="settings-row">
          <div>
            <div className="field-label" style={{ color: "var(--text-primary)" }}>
              局域网访问 PIN 码保护
            </div>
            <p className="field-hint">默认关闭；开启后外部设备首次打开需输入 PIN 码。</p>
          </div>
          <label className="switch-label">
            <input
              type="checkbox"
              className="switch-input"
              disabled={!isLoopback}
              checked={pinEnabled}
              onChange={(e) => setPinEnabled(e.target.checked)}
            />
            <span className="switch-track">
              <span className="switch-thumb" />
            </span>
          </label>
        </div>

        {isLoopback && pinEnabled && (
          <div className="field-group">
            <label className="field-label" htmlFor="lan-pin-input">
              PIN 码
            </label>
            <input
              id="lan-pin-input"
              type="text"
              className="field-input tabular"
              maxLength={12}
              value={pinCode}
              onChange={(e) => setPinCode(e.target.value)}
            />
          </div>
        )}

        {isLoopback && (
          <div className="field-group">
            <label className="field-label" htmlFor="lan-port-input">
              监听端口（重启生效）
            </label>
            <input
              id="lan-port-input"
              type="number"
              className="field-input tabular"
              min={1024}
              max={65535}
              value={lanPort}
              onChange={(e) => {
                const p = parseInt(e.target.value, 10);
                if (!Number.isNaN(p)) setLanPort(p);
              }}
            />
          </div>
        )}

        {!isLoopback && (
          <p className="field-hint">安全提示：仅本机桌面端可修改 PIN 码与监听端口。</p>
        )}

        {saveMessage && <p className="field-hint" style={{ color: "var(--accent-play)" }}>{saveMessage}</p>}

        <div className="modal-footer">
          <button type="button" className="btn btn-surface" onClick={onClose}>
            关闭
          </button>
          {isLoopback && (
            <button
              type="button"
              className="btn btn-add"
              disabled={saving}
              onClick={handleSave}
            >
              {saving ? "保存中..." : "保存设置"}
            </button>
          )}
        </div>
      </div>
    </div>
  );
}
