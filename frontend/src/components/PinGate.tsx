import { useState } from "react";
import { api } from "../api";

interface PinGateProps {
  onVerified: () => void;
}

export function PinGate({ onVerified }: PinGateProps) {
  const [pin, setPin] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!pin.trim()) {
      setError("请输入 PIN 码");
      return;
    }

    setLoading(true);
    setError(null);
    try {
      await api.verifyPin(pin.trim());
      onVerified();
    } catch (err) {
      setError(err instanceof Error ? err.message : "PIN 码验证失败");
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="pin-gate-wrap">
      <form className="pin-gate-card" onSubmit={handleSubmit}>
        <h1>EasyPlayer 局域网控制</h1>
        <p>宿主机已开启 PIN 码保护，请输入访问 PIN 码以继续控制。</p>
        <input
          type="password"
          inputMode="numeric"
          autoFocus
          className="field-input tabular"
          placeholder="输入 PIN 码"
          value={pin}
          onChange={(e) => setPin(e.target.value)}
        />
        {error && <p className="pin-error">{error}</p>}
        <button type="submit" className="btn btn-add" disabled={loading}>
          {loading ? "验证中..." : "解锁控制台"}
        </button>
      </form>
    </div>
  );
}
