import { defineConfig } from 'vitest/config';
import react from '@vitejs/plugin-react';
import type { Plugin } from 'vite';

const apiTarget = process.env['services__api__http__0'] ?? 'http://localhost:5058';

const ALLOW_SCRIPTS_RE =
  /(['"])(?:allow-same-origin\s+allow-scripts|allow-scripts\s+allow-same-origin)\1/g;

/**
 * Strips `allow-scripts` from foliate-js chapter iframe sandboxes in both dev
 * and production builds so untrusted EPUB XHTML documents can never execute
 * JavaScript inside Inkarr's origin.
 */
function stripFoliateIframeAllowScripts(): Plugin {
  return {
    name: 'inkarr-strip-foliate-iframe-allow-scripts',
    enforce: 'pre',
    transform(code, id) {
      const cleanId = id.split('?')[0] ?? id;
      if (
        !cleanId.includes('foliate-js') ||
        (!cleanId.endsWith('paginator.js') && !cleanId.endsWith('fixed-layout.js'))
      ) {
        return null;
      }

      const patched = code.replace(ALLOW_SCRIPTS_RE, '$1allow-same-origin$1');
      const codeWithoutLineComments = patched.replace(/\/\/[^\n]*/g, '');
      if (codeWithoutLineComments.includes('allow-scripts')) {
        throw new Error(`Security invariant violated: allow-scripts survived in ${cleanId}`);
      }
      if (patched === code) {
        throw new Error(
          `Security invariant violated: expected foliate-js sandbox directive not found in ${cleanId}`,
        );
      }

      return { code: patched, map: null };
    },
  };
}

export default defineConfig({
  plugins: [stripFoliateIframeAllowScripts(), react()],
  optimizeDeps: {
    // Keep foliate-js out of esbuild pre-bundling so stripFoliateIframeAllowScripts runs in dev mode too.
    exclude: ['foliate-js'],
  },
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
