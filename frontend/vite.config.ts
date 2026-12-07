/// <reference types="vitest" />
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  server: { port: 5173, strictPort: true },
  // Playwright specs in e2e/ run with `npm run e2e`, not with Vitest.
  test: { environment: 'node', include: ['src/**/*.test.{ts,tsx}'] },
});
