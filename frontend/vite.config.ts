import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  test: {
    environment: 'jsdom',
    // Keep the jsdom suites from competing during cold route imports.
    maxWorkers: 1,
    setupFiles: ['./src/test/setup.ts'],
    css: true
  },
  server: {
    port: 5173,
    proxy: {
      '/health': {
        target: 'http://localhost:8080',
        changeOrigin: true
      },
      '/ready': {
        target: 'http://localhost:8080',
        changeOrigin: true
      },
      '/api': {
        target: 'http://localhost:8080',
        changeOrigin: true
      }
    }
  }
});
