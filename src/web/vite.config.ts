import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

// Set by the Aspire AppHost through WithReference(api). The fallback is the API's own launch profile.
const apiTarget = process.env.API_HTTPS ?? process.env.API_HTTP ?? 'http://localhost:5080';

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': { target: apiTarget, changeOrigin: true, secure: false },
      '/hubs': { target: apiTarget, changeOrigin: true, secure: false, ws: true },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: './src/test/setup.ts',
    restoreMocks: true,
  },
});
