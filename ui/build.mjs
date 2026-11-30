// Construit l'interface dans src/Driftless/wwwroot (embarquée ensuite dans l'exe).
import * as esbuild from 'esbuild';
import { cpSync, mkdirSync, readdirSync, rmSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const here = path.dirname(fileURLToPath(import.meta.url));
const out = path.resolve(here, '../src/Driftless/wwwroot');
const watch = process.argv.includes('--watch');

mkdirSync(out, { recursive: true });
for (const f of readdirSync(out)) rmSync(path.join(out, f), { recursive: true, force: true });
cpSync(path.join(here, 'public'), out, { recursive: true });

const ctx = await esbuild.context({
  entryPoints: [path.join(here, 'src/app.js')],
  bundle: true,
  minify: !watch,
  format: 'iife',
  target: 'chrome120',
  outfile: path.join(out, 'app.js'),
  loader: { '.svg': 'text' },
  logLevel: 'info',
});

if (watch) await ctx.watch();
else { await ctx.rebuild(); await ctx.dispose(); }
