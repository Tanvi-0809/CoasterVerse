import { defineConfig } from 'vite';

export default defineConfig({
    build: { rollupOptions: { input: { workshop: 'index.html', probe: 'probe.html' } } }
});
