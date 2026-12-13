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
  build: {
    // Fluent UI alone is larger than the default of 500 kB (180 kB over the network).
    chunkSizeWarningLimit: 800,
    rolldownOptions: {
      // demo.html is left out on purpose: it is only for development.
      input: ['index.html', 'redirect.html'],
      output: {
        // These change less often than our own code, so browsers can keep them longer.
        codeSplitting: {
          groups: [
            { name: 'fluent', test: /node_modules[\\/](@fluentui|@griffel|tabster|keyborg)/ },
            { name: 'sign-in', test: /node_modules[\\/]@azure/ },
            {
              name: 'react',
              test: /node_modules[\\/](react|react-dom|react-router|scheduler)[\\/]/,
            },
          ],
        },
      },
      onLog: (level, log, handle) => {
        // A dependency asks the React compiler to skip it. We do not use that compiler.
        if (log.code !== 'MODULE_LEVEL_DIRECTIVE') {
          handle(level, log);
        }
      },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: './src/test/setup.ts',
    restoreMocks: true,
  },
});
