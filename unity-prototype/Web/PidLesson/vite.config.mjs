import { defineConfig } from 'vite';
import { fileURLToPath } from 'node:url';

export default defineConfig({
  base: './',
  build: {
    outDir: fileURLToPath(new URL('../../Assets/StreamingAssets/PidLesson/', import.meta.url)),
    emptyOutDir: false,
    sourcemap: false,
    rollupOptions: { output: {
      entryFileNames: 'assets/pid-panel.js',
      chunkFileNames: 'assets/[name].js',
      assetFileNames: 'assets/[name][extname]',
    } },
  },
  worker: { format: 'es', rollupOptions: { output: { entryFileNames: 'assets/editor.worker.js' } } },
});
