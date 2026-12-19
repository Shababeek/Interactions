#!/usr/bin/env node
// Checks relative links and heading anchors in Readme.md and Documentation~/**/*.md.
// Usage (from the package root):  node Documentation~/validate-links.mjs
// Exits with code 1 when a link is broken. Needs Node.js only.
import { readFileSync, readdirSync, existsSync, statSync } from 'node:fs';
import { dirname, join, resolve, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const docsDir = dirname(fileURLToPath(import.meta.url));
const packageRoot = resolve(docsDir, '..');

function markdownFiles(dir) {
  const out = [];
  for (const name of readdirSync(dir)) {
    const full = join(dir, name);
    if (statSync(full).isDirectory()) out.push(...markdownFiles(full));
    else if (name.toLowerCase().endsWith('.md')) out.push(full);
  }
  return out;
}

// GitHub-style heading slug: lower case, drop punctuation, spaces become hyphens.
function slug(heading) {
  return heading
    .trim()
    .replace(/\[([^\]]*)\]\([^)]*\)/g, '$1')
    .replace(/`/g, '')
    .toLowerCase()
    .replace(/[^\p{L}\p{N}_\- ]/gu, '')
    .replace(/ /g, '-');
}

function linesOutsideCode(file) {
  const result = [];
  let inCode = false;
  readFileSync(file, 'utf8').split('\n').forEach((line, index) => {
    if (line.trim().startsWith('```')) { inCode = !inCode; return; }
    if (!inCode) result.push({ line, number: index + 1 });
  });
  return result;
}

const anchorCache = new Map();
function anchorsOf(file) {
  if (anchorCache.has(file)) return anchorCache.get(file);
  const anchors = new Set();
  const seen = new Map();
  for (const { line } of linesOutsideCode(file)) {
    const heading = /^#{1,6}\s+(.*?)\s*#*\s*$/.exec(line);
    if (heading) {
      const base = slug(heading[1]);
      const count = seen.get(base) ?? 0;
      seen.set(base, count + 1);
      anchors.add(count === 0 ? base : `${base}-${count}`);
    }
    for (const explicit of line.matchAll(/<a\s+(?:name|id)="([^"]+)"/g)) anchors.add(explicit[1]);
  }
  anchorCache.set(file, anchors);
  return anchors;
}

const files = [...markdownFiles(docsDir)];
const readme = join(packageRoot, 'Readme.md');
if (existsSync(readme)) files.push(readme);

let checked = 0;
const broken = [];
for (const file of files) {
  for (const { line, number } of linesOutsideCode(file)) {
    const text = line.replace(/`[^`]*`/g, '');
    for (const match of text.matchAll(/!?\[[^\]]*\]\(([^)\s]+)(?:\s+"[^"]*")?\)/g)) {
      const target = match[1];
      if (/^(https?:|mailto:)/i.test(target)) continue;
      checked++;
      const hash = target.indexOf('#');
      const pathPart = decodeURIComponent(hash === -1 ? target : target.slice(0, hash));
      const fragment = hash === -1 ? '' : decodeURIComponent(target.slice(hash + 1));
      const resolved = pathPart ? resolve(dirname(file), pathPart) : file;
      const where = `${relative(packageRoot, file)}:${number}`;
      if (!existsSync(resolved)) { broken.push(`MISSING  ${where} -> ${target}`); continue; }
      if (fragment && resolved.toLowerCase().endsWith('.md') && !anchorsOf(resolved).has(fragment.toLowerCase())) {
        broken.push(`ANCHOR   ${where} -> ${target}`);
      }
    }
  }
}

for (const entry of broken) console.log(entry);
console.log(`${checked} relative links checked in ${files.length} files, ${broken.length} broken.`);
process.exit(broken.length ? 1 : 0);
