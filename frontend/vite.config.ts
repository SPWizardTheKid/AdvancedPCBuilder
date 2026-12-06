import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// "npm run dev" (http://localhost:5173) passes API requests to the API started with
// "dotnet run --project src/AdvancedPCBuilder.Api" (http://localhost:5080), so the browser sees one origin,
// exactly like behind nginx in Docker (frontend/nginx.conf). "npm run build" writes the static files to dist/.
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      "/api": "http://localhost:5080",
      "/scalar": "http://localhost:5080",
      "/openapi": "http://localhost:5080",
    },
  },
});
