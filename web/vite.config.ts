import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';
import type { Plugin } from 'vite';

const apiTarget = process.env['services__api__http__0'] ?? 'http://localhost:5058';

/**
 * Strips `allow-scripts` from foliate-js chapter iframe sandboxes so untrusted
 * EPUB XHTML documents can never execute JavaScript inside Inkarr's origin.
 */
function stripFoliateIframeAllowScripts(): Plugin {
  return {
    name: 'inkarr-strip-foliate-iframe-allow-scripts',
    enforce: 'pre',
    transform(code, id) {
      if (
        !id.includes('foliate-js') ||
        (!id.endsWith('paginator.js') && !id.endsWith('fixed-layout.js'))
      ) {
        return null;
      }
      if (!code.includes('allow-same-origin allow-scripts')) {
        return null;
      }
      return {
        code: code.replaceAll('allow-same-origin allow-scripts', 'allow-same-origin'),
        map: null,
      };
    },
  };
}

export default defineConfig({
  plugins: [stripFoliateIframeAllowScripts(), react()],
  server: {
    port: Number(process.env['PORT']) || 5173,
    proxy: {
      '/api': apiTarget,
      '/opds': apiTarget,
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
