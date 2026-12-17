// Build a standalone English Skill from an explicit list of public files.
import {copyFileSync, mkdirSync, writeFileSync, lstatSync, readdirSync} from 'node:fs';
import {join, resolve, dirname} from 'node:path';
import {fileURLToPath} from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const source = join(root, 'skills/group-study-digest');
const out = resolve('dist/group-study-digest-en');
const files = new Map([
  ['LICENSE', join(root, 'LICENSE')],
  ['SKILL.md', join(source, 'SKILL.en.md')],
  ['agents/openai.yaml', join(source, 'agents/openai.en.yaml')],
  ['references/input.en.md', join(source, 'references/input.en.md')],
  ['scripts/defaults.json', null],
]);
for (const name of ['batch.mjs', 'brief.py', 'daily.mjs', 'store.mjs', 'window.mjs']) {
  files.set('scripts/'+name, join(source, 'scripts', name));
}

// Refresh a clean build, but never mix in a local.json, logs or linked files.
const dirs = ['', 'agents', 'references', 'scripts'];
for (const dir of [dirname(out), ...dirs.map(d => join(out, d))]) {
  mkdirSync(dir, {recursive: true});
  if (!lstatSync(dir).isDirectory()) throw Error('Expected a regular directory: '+dir);
}
for (const dir of dirs) {
  for (const file of readdirSync(join(out, dir), {withFileTypes: true})) {
    const path = dir ? dir+'/'+file.name : file.name;
    if (file.isDirectory() && dirs.includes(path)) continue;
    if (!file.isFile() || !files.has(path) || lstatSync(join(out, path)).nlink !== 1)
      throw Error('Move unexpected files out of the build directory before packaging: '+path);
  }
}
for (const [path, from] of files) {
  if (from) copyFileSync(from, join(out, path));
  else writeFileSync(join(out, path), '{"language":"en"}\n');
}
console.log(out);
