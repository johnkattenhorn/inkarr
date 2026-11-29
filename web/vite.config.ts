import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';

const apiTarget = process.env['services__api__http__0'] ?? 'http://localhost:5058';

export default defineConfig({
  plugins: [react()],
  server: {
    port: Number(process.env['PORT']) || 5173,
    proxy: {
      '/api': apiTarget,
      '/alive': apiTarget,
      '/health': apiTarget,
      '/openapi': apiTarget,
    },
  },
  test: {
    environment: 'jsdom',
    environmentOptions: {
      jsdom: {
        url: 'http://localhost',
      },
    },
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
  },
});
