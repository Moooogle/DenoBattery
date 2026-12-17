import { build } from 'esbuild';
import { copyFile } from 'node:fs/promises';

await build({
  entryPoints: ['main.jsx'],
  outfile: 'dist/motion.js',
  bundle: true,
  minify: true,
  jsx: 'automatic',
  target: 'es2020',
  legalComments: 'inline',
  define: { 'process.env.NODE_ENV': '"production"' },
  banner: { js: '/* Deno · Rive WebGL2 runtime · Rive. */' }
});
await copyFile('node_modules/@rive-app/webgl2-advanced/rive.wasm', 'dist/rive.wasm');
