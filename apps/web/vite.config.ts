import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': 'http://localhost:5080',
      '/health': 'http://localhost:5080',
      '/hubs': {
        target: 'http://localhost:5080',
        ws: true,
      },
    },
  },
  build: {
    target: 'es2022',
    rollupOptions: {
      output: {
        manualChunks(id) {
          if (
            id.includes('/node_modules/three/') ||
            id.includes('/node_modules/@react-three/fiber/') ||
            id.includes('/node_modules/@react-three/drei/')
          ) {
            return 'three';
          }
        },
      },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: './src/test-setup.ts',
    coverage: {
      provider: 'v8',
      reporter: ['text', 'html', 'cobertura'],
      reportsDirectory: './coverage',
      // Pure utility/state logic only: generated API types, React components and the WebGL
      // scene are measured by the Playwright suite instead.
      include: [
        'src/units/**',
        'src/geometry/**',
        'src/editor/**',
        'src/api/http.ts',
        'src/api/client.ts',
        'src/api/problem.ts',
        'src/components/plan/planView.ts',
        'src/features/items/itemDraft.ts',
        'src/lib/**',
      ],
      thresholds: { lines: 80, statements: 80, functions: 80, branches: 70 },
    },
  },
});
