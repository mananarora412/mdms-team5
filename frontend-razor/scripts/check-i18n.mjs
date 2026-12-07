import fs from "node:fs";
import path from "node:path";

const webRoot = path.resolve("frontend-razor/MDMS.Web");
const resxDir = path.join(webRoot, "Resources");

function walk(dir, out = []) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      if (["bin", "obj", "node_modules"].includes(entry.name)) continue;
      walk(full, out);
    } else if (/\.(cs|cshtml)$/.test(entry.name)) {
      out.push(full);
    }
  }
  return out;
}

function parseResx(file) {
  const xml = fs.readFileSync(file, "utf8");
  const map = new Map();
  const re = /<data\s+name="([^"]+)"[^>]*>\s*<value>([\s\S]*?)<\/value>/g;
  let m;
  while ((m = re.exec(xml)) !== null) {
    const val = m[2]
      .replace(/&amp;/g, "&")
      .replace(/&lt;/g, "<")
      .replace(/&gt;/g, ">")
      .replace(/&quot;/g, "\"");
    map.set(m[1], val);
  }
  return map;
}

function placeholders(str) {
  return [...(str.match(/\{\d+(?::[^}]*)?\}/g) || [])].sort().join(",");
}

const en = parseResx(path.join(resxDir, "SharedResource.en.resx"));
const kn = parseResx(path.join(resxDir, "SharedResource.kn.resx"));
const hi = parseResx(path.join(resxDir, "SharedResource.hi.resx"));

const files = walk(webRoot);
const usedKeys = new Set();
const legacyRefs = [];

for (const file of files) {
  const content = fs.readFileSync(file, "utf8");
  const keyRe = /\b(?:L|localizer|Localizer)\["([A-Za-z0-9_]+)"/g;
  let match;
  while ((match = keyRe.exec(content)) !== null) {
    usedKeys.add(match[1]);
  }
  if (/\bMdmsUiText\b/.test(content)) {
    legacyRefs.push(path.relative(webRoot, file));
  }
}

const missingInEn = [...usedKeys].filter((k) => !en.has(k));
const missingInKn = [...en.keys()].filter((k) => !kn.has(k));
const missingInHi = [...en.keys()].filter((k) => !hi.has(k));
const extraInKn = [...kn.keys()].filter((k) => !en.has(k));
const extraInHi = [...hi.keys()].filter((k) => !en.has(k));

const emptyEn = [...en.entries()].filter(([, v]) => !v.trim()).map(([k]) => k);
const emptyKn = [...kn.entries()].filter(([, v]) => !v.trim()).map(([k]) => k);
const emptyHi = [...hi.entries()].filter(([, v]) => !v.trim()).map(([k]) => k);

const placeholderMismatches = [];
for (const [k, ev] of en.entries()) {
  const ep = placeholders(ev);
  if (kn.has(k) && placeholders(kn.get(k)) !== ep) placeholderMismatches.push(`KN:${k}`);
  if (hi.has(k) && placeholders(hi.get(k)) !== ep) placeholderMismatches.push(`HI:${k}`);
}

console.log(
  JSON.stringify(
    {
      counts: { en: en.size, kn: kn.size, hi: hi.size, usedLiteralKeys: usedKeys.size },
      missingInEn,
      missingInKn,
      missingInHi,
      extraInKn,
      extraInHi,
      emptyEn,
      emptyKn,
      emptyHi,
      placeholderMismatches,
      legacyRefs,
    },
    null,
    2
  )
);

const hasErrors =
  missingInEn.length > 0 ||
  missingInKn.length > 0 ||
  missingInHi.length > 0 ||
  extraInKn.length > 0 ||
  extraInHi.length > 0 ||
  emptyEn.length > 0 ||
  emptyKn.length > 0 ||
  emptyHi.length > 0 ||
  placeholderMismatches.length > 0 ||
  legacyRefs.length > 0;

if (hasErrors) {
  process.exit(1);
}
