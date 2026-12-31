import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5174,
    proxy: {
      '/health': { target: 'http://127.0.0.1:5102', changeOrigin: true },
      '/ready': { target: 'http://127.0.0.1:5102', changeOrigin: true },
      '/api': { target: 'http://127.0.0.1:5102', changeOrigin: true }
    }
  }
});
