import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// The page is served by `cvr serve` from ui/dist on the same origin as the API,
// so it needs no proxy and no absolute asset paths.
export default defineConfig({
  plugins: [react()],
  base: "./",
  build: {
    outDir: "dist",
    emptyOutDir: true,
  },
});
