import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import path from "node:path";

export default defineConfig({
  plugins: [react()],
  build: {
    outDir: path.resolve(__dirname, "../src/EasyPlayer/wwwroot"),
    emptyOutDir: true,
    sourcemap: false,
  },
  server: {
    proxy: {
      "/api": "http://127.0.0.1:18080",
      "/ws": {
        target: "ws://127.0.0.1:18080",
        ws: true,
      },
    },
  },
});
