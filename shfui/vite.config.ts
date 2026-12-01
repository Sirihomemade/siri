import { defineConfig, loadEnv } from "vite";
import react from "@vitejs/plugin-react";
import path from "node:path";
import { fileURLToPath } from "node:url";

const projectRoot = path.dirname(fileURLToPath(import.meta.url));
const workspaceRoot = path.resolve(projectRoot, "..");
export default defineConfig(({ mode }) => {
  const env = {
    ...loadEnv(mode, workspaceRoot, "VITE_"),
    ...loadEnv(mode, projectRoot, "VITE_"),
  };
  return {
    root: projectRoot,
    envDir: projectRoot,
    plugins: [react()],
    define: Object.fromEntries(
      Object.entries(env).map(([key, value]) => [`import.meta.env.${key}`, JSON.stringify(value)]),
    ),
    server: {
      proxy: {
        "/api": env.VITE_API_PROXY_TARGET || "http://localhost:3001",
      },
    },
  };
});
