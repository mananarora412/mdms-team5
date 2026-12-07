import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const reactRoot = path.resolve(__dirname, "..");
const srcRoot = path.join(reactRoot, "src");

const { enTranslations } = await import("../src/shared/i18n/locales/en.ts");
const { knTranslations } = await import("../src/shared/i18n/locales/kn.ts");
const { hiTranslations } = await import("../src/shared/i18n/locales/hi.ts");

function flattenKeys(obj, prefix = "", out = new Map()) {
  for (const [k, v] of Object.entries(obj)) {
    const key = prefix ? `${prefix}.${k}` : k;
    if (v && typeof v === "object" && !Array.isArray(v)) {
      flattenKeys(v, key, out);
    } else {
      out.set(key, String(v ?? ""));
    }
  }
  return out;
}

function placeholders(str) {
  return [...(str.match(/\{\{[^}]+\}\}/g) || [])].sort().join(",");
}

function walk(dir, out = []) {
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      walk(full, out);
    } else if (/\.(ts|tsx)$/.test(entry.name)) {
      out.push(full);
    }
  }
  return out;
}

const en = flattenKeys(enTranslations);
const kn = flattenKeys(knTranslations);
const hi = flattenKeys(hiTranslations);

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

const files = walk(srcRoot);
const unresolvedLiteralKeys = [];
const legacyPhraseRefs = [];

function keyExists(key) {
  return en.has(key) || en.has(`${key}_one`) || en.has(`${key}_other`);
}

for (const file of files) {
  const content = fs.readFileSync(file, "utf8");
  const rel = path.relative(reactRoot, file);
  if (/\bphrases\.ts\b|from\s+["'][^"']*phrases["']|\btranslateNode\b/.test(content)) {
    legacyPhraseRefs.push(rel);
  }
  const tRe = /\bt\(\s*["']([a-zA-Z0-9_.-]+)["']/g;
  let m;
  while ((m = tRe.exec(content)) !== null) {
    if (!keyExists(m[1])) {
      unresolvedLiteralKeys.push(`${rel}:${m[1]}`);
    }
  }
}

console.log(
  JSON.stringify(
    {
      counts: { en: en.size, kn: kn.size, hi: hi.size },
      missingInKn,
      missingInHi,
      extraInKn,
      extraInHi,
      emptyEn,
      emptyKn,
      emptyHi,
      placeholderMismatches,
      unresolvedLiteralKeys,
      legacyPhraseRefs,
    },
    null,
    2
  )
);

const hasErrors =
  missingInKn.length > 0 ||
  missingInHi.length > 0 ||
  extraInKn.length > 0 ||
  extraInHi.length > 0 ||
  emptyEn.length > 0 ||
  emptyKn.length > 0 ||
  emptyHi.length > 0 ||
  placeholderMismatches.length > 0 ||
  unresolvedLiteralKeys.length > 0 ||
  legacyPhraseRefs.length > 0;

if (hasErrors) {
  process.exit(1);
}
