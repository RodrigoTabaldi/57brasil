import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const sharp = require("../apps/storefront/node_modules/sharp");

const ROOT = path.resolve(import.meta.dirname, "..");
const CATALOG_PATH = path.join(ROOT, "backend", "src", "Brasil57.Api", "catalog-products.json");
const PUBLIC_DIR = path.join(ROOT, "apps", "storefront", "public");
const OUT_DIR = path.join(PUBLIC_DIR, "products", "v3");
const OUT_URL_PREFIX = "/products/v3";
const LOGO_PATH = path.join(PUBLIC_DIR, "logo-57brasil-4k.png");

const CANVAS = 1920;
const PHOTO_BOX_W = 1760;
const PHOTO_BOX_H = 1520;
const PHOTO_TOP = 290;
const LOGO_WIDTH = 520;
const FALLBACK_SOURCE = "/products/lanterna-traseira-padrao.svg";

const NEEDS_PHOTO_UPGRADE = {};

function slugify(value) {
  return String(value ?? "")
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "") || "universal";
}

function escapeXml(value) {
  return String(value)
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&apos;");
}

function renderMakeEmblem(slug) {
  switch (slug) {
    case "chevrolet":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#1E293B" />
        <polygon points="88,136 126,136 130,118 170,118 174,136 212,136 204,160 170,160 166,178 134,178 130,160 96,160"
                 fill="#EAB308" stroke="#FEF08A" stroke-width="4" stroke-linejoin="round" />`;
    case "volkswagen":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#001E50" />
        <circle cx="150" cy="146" r="58" fill="none" stroke="#FFFFFF" stroke-width="10" />
        <polyline points="116,104 150,152 184,104" fill="none" stroke="#FFFFFF" stroke-width="10" stroke-linecap="round" stroke-linejoin="round" />
        <polyline points="106,138 134,190 150,160 166,190 194,138" fill="none" stroke="#FFFFFF" stroke-width="10" stroke-linecap="round" stroke-linejoin="round" />`;
    case "fiat":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#9B111E" />
        <rect x="92" y="102" width="16" height="88" rx="4" fill="#FFFFFF" transform="skewX(-12) translate(32,0)" />
        <rect x="122" y="102" width="16" height="88" rx="4" fill="#FFFFFF" transform="skewX(-12) translate(32,0)" />
        <rect x="152" y="102" width="16" height="88" rx="4" fill="#FFFFFF" transform="skewX(-12) translate(32,0)" />
        <rect x="182" y="102" width="16" height="88" rx="4" fill="#FFFFFF" transform="skewX(-12) translate(32,0)" />`;
    case "ford":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#F8FAFC" />
        <ellipse cx="150" cy="146" rx="68" ry="38" fill="#003478" stroke="#CBD5E1" stroke-width="4" />
        <text x="150" y="160" text-anchor="middle" font-family="Georgia, serif" font-style="italic" font-size="40" font-weight="700" fill="#FFFFFF">Ford</text>`;
    case "toyota":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#FFFFFF" stroke="#E2E8F0" stroke-width="3" />
        <ellipse cx="150" cy="146" rx="62" ry="42" fill="none" stroke="#EB0A1E" stroke-width="9" />
        <ellipse cx="150" cy="136" rx="42" ry="18" fill="none" stroke="#EB0A1E" stroke-width="8" />
        <ellipse cx="150" cy="146" rx="18" ry="39" fill="none" stroke="#EB0A1E" stroke-width="8" />`;
    case "renault":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#111827" />
        <polygon points="150,90 198,146 150,202 102,146" fill="none" stroke="#FACC15" stroke-width="11" stroke-linejoin="round" />
        <polygon points="150,114 176,146 150,178 124,146" fill="none" stroke="#FFFFFF" stroke-width="7" stroke-linejoin="round" />`;
    case "honda":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#CC0000" />
        <rect x="92" y="92" width="116" height="108" rx="22" fill="none" stroke="#FFFFFF" stroke-width="9" />
        <path d="M118,108 L130,184 M182,108 L170,184 M123,146 L177,146" stroke="#FFFFFF" stroke-width="12" stroke-linecap="round" />`;
    case "hyundai":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#002C5F" />
        <ellipse cx="150" cy="146" rx="62" ry="36" fill="none" stroke="#FFFFFF" stroke-width="8" />
        <path d="M126,118 L112,174 M188,118 L174,174 M120,148 L180,144" stroke="#FFFFFF" stroke-width="11" stroke-linecap="round" />`;
    case "mitsubishi":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#FFFFFF" stroke="#E2E8F0" stroke-width="3" />
        <polygon points="150,86 168,122 150,154 132,122" fill="#ED0000" />
        <polygon points="150,154 132,188 94,188 112,154" fill="#ED0000" />
        <polygon points="150,154 168,188 206,188 188,154" fill="#ED0000" />`;
    case "nissan":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#1F2937" />
        <circle cx="150" cy="146" r="52" fill="none" stroke="#FFFFFF" stroke-width="9" />
        <rect x="86" y="128" width="128" height="36" rx="6" fill="#1F2937" stroke="#FFFFFF" stroke-width="6" />
        <text x="150" y="156" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif" font-size="25" font-weight="900" letter-spacing="0.06em" fill="#FFFFFF">NISSAN</text>`;
    case "peugeot":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#0F172A" />
        <path d="M104,90 L196,90 L196,148 Q196,188 150,204 Q104,188 104,148 Z" fill="none" stroke="#FFFFFF" stroke-width="8" stroke-linejoin="round" />
        <text x="150" y="160" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif" font-size="42" font-weight="900" fill="#FFFFFF">P</text>`;
    case "citroen":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#991B1B" />
        <polyline points="108,140 150,104 192,140" fill="none" stroke="#FFFFFF" stroke-width="14" stroke-linecap="round" stroke-linejoin="round" />
        <polyline points="108,176 150,140 192,176" fill="none" stroke="#FFFFFF" stroke-width="14" stroke-linecap="round" stroke-linejoin="round" />`;
    case "jeep":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#14532D" />
        <text x="150" y="160" text-anchor="middle" font-family="Segoe UI, Arial, sans-serif" font-size="42" font-weight="900" fill="#FFFFFF">Jeep</text>`;
    case "mercedes-benz":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#111827" />
        <circle cx="150" cy="146" r="54" fill="none" stroke="#E2E8F0" stroke-width="8" />
        <path d="M150,94 L150,146 L104,174 M150,146 L196,174" stroke="#E2E8F0" stroke-width="8" stroke-linecap="round" stroke-linejoin="round" />`;
    case "volvo":
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#003057" />
        <circle cx="144" cy="152" r="44" fill="none" stroke="#FFFFFF" stroke-width="9" />
        <path d="M175,121 L202,94 M180,94 L202,94 L202,116" fill="none" stroke="#FFFFFF" stroke-width="9" stroke-linecap="round" stroke-linejoin="round" />`;
    default:
      return `
        <rect x="70" y="66" width="160" height="160" rx="24" fill="#334155" />
        <circle cx="150" cy="146" r="46" fill="none" stroke="#E2E8F0" stroke-width="8" />
        <path d="M150,100 L150,192 M104,146 L196,146" stroke="#38BDF8" stroke-width="7" stroke-linecap="round" />`;
  }
}

function buildOverlaySvg(makeLabel) {
  const safeMake = escapeXml(makeLabel);
  const slug = slugify(makeLabel);
  const upperMake = safeMake.toUpperCase();
  const estWidth = Math.max(680, Math.min(1060, Math.round(upperMake.length * 46 + 290)));

  return Buffer.from(`<?xml version="1.0" encoding="UTF-8"?>
<svg width="${CANVAS}" height="${CANVAS}" viewBox="0 0 ${CANVAS} ${CANVAS}" xmlns="http://www.w3.org/2000/svg">
  <!-- Automaker logo + name badge (top-left, prominent Full HD) -->
  <rect x="52" y="48" width="${estWidth}" height="196" rx="34" fill="#FFFFFF" stroke="#CBD5E1" stroke-width="4" />
  ${renderMakeEmblem(slug)}
  <text x="260" y="146"
        font-family="Segoe UI, Arial, Helvetica, sans-serif" font-size="68" font-weight="900"
        letter-spacing="0.02em" fill="#0F172A">${upperMake}</text>
  <text x="260" y="200"
        font-family="Segoe UI, Arial, Helvetica, sans-serif" font-size="28" font-weight="700"
        letter-spacing="0.08em" fill="#64748B">LINHA AUTOMOTIVA</text>
</svg>`);
}

function resolveRawSource(imageUrl) {
  if (!imageUrl) return FALLBACK_SOURCE;
  const match = imageUrl.match(/^\/products\/(?:std|v2|v3)\/(.+)--[^/]+\.webp$/i);
  if (!match) return imageUrl;
  const stem = match[1];
  for (const ext of [".jpg", ".jpeg", ".webp", ".png", ".svg"]) {
    const candidate = `/products/${stem}${ext}`;
    if (fs.existsSync(path.join(PUBLIC_DIR, candidate.slice(1)))) return candidate;
  }
  return FALLBACK_SOURCE;
}

async function main() {
  fs.mkdirSync(OUT_DIR, { recursive: true });
  for (const f of fs.readdirSync(OUT_DIR)) {
    fs.unlinkSync(path.join(OUT_DIR, f));
  }
  const catalog = JSON.parse(fs.readFileSync(CATALOG_PATH, "utf8"));

  const logoRaw = await sharp(LOGO_PATH)
    .resize({ width: LOGO_WIDTH, withoutEnlargement: true })
    .ensureAlpha()
    .png()
    .toBuffer();
  const logoMeta = await sharp(logoRaw).metadata();

  // Deduplicate by (rawSource, vehicleMake)
  const jobs = new Map();
  for (const item of catalog) {
    const rawSource = resolveRawSource(item.imageUrl);
    const make = (item.vehicleMake || "Universal").trim();
    const baseName = path.basename(rawSource, path.extname(rawSource));
    const makeSlug = slugify(make);
    const outFile = `${baseName}--${makeSlug}.webp`;
    const key = `${rawSource}||${make}`;
    if (!jobs.has(key)) {
      jobs.set(key, { rawSource, make, outFile, count: 0 });
    }
    jobs.get(key).count++;
    item.imageUrl = `${OUT_URL_PREFIX}/${outFile}`;
  }

  const photoCache = new Map();
  const rawSources = [...new Set([...jobs.values()].map(j => j.rawSource))];
  console.log(`Preparing ${rawSources.length} unique source photos for ${jobs.size} Full HD (1920x1920) automaker variants (${catalog.length} products)...`);

  for (const rawSource of rawSources) {
    const absPath = path.join(PUBLIC_DIR, rawSource.replace(/^\//, ""));
    if (!fs.existsSync(absPath)) throw new Error(`Missing source image: ${absPath}`);
    const meta = await sharp(absPath).metadata();
    let trimmed;
    try {
      trimmed = await sharp(absPath)
        .flatten({ background: "#ffffff" })
        .trim({ background: "#ffffff", threshold: 16 })
        .toBuffer();
    } catch {
      trimmed = await sharp(absPath).flatten({ background: "#ffffff" }).toBuffer();
    }

    const resized = await sharp(trimmed)
      .resize({
        width: PHOTO_BOX_W,
        height: PHOTO_BOX_H,
        fit: "contain",
        background: "#ffffff",
        kernel: sharp.kernel.lanczos3,
      })
      .modulate({ saturation: 1.05 })
      .sharpen({ sigma: 0.9, m1: 1.2, m2: 0.6 })
      .toBuffer();

    const resizedMeta = await sharp(resized).metadata();
    photoCache.set(rawSource, {
      buffer: resized,
      sourceWidth: meta.width ?? 0,
      sourceHeight: meta.height ?? 0,
      width: resizedMeta.width ?? PHOTO_BOX_W,
      height: resizedMeta.height ?? PHOTO_BOX_H,
    });
  }

  const report = [];
  let done = 0;
  for (const job of jobs.values()) {
    const photo = photoCache.get(job.rawSource);
    const outPath = path.join(OUT_DIR, job.outFile);
    const overlay = buildOverlaySvg(job.make);
    const photoLeft = Math.round((CANVAS - photo.width) / 2);
    const photoTop = PHOTO_TOP + Math.round((PHOTO_BOX_H - photo.height) / 2);
    const logoLeft = CANVAS - LOGO_WIDTH - 52;
    const logoTop = Math.round(48 + (196 - (logoMeta.height ?? 178)) / 2);

    await sharp({
      create: {
        width: CANVAS,
        height: CANVAS,
        channels: 3,
        background: { r: 255, g: 255, b: 255 },
      },
    })
      .composite([
        { input: photo.buffer, left: photoLeft, top: photoTop },
        { input: overlay, left: 0, top: 0 },
        { input: logoRaw, left: logoLeft, top: logoTop },
      ])
      .webp({ quality: 90, effort: 4 })
      .toFile(outPath);

    const stat = fs.statSync(outPath);
    report.push({
      file: `${OUT_URL_PREFIX}/${job.outFile}`,
      source: job.rawSource,
      vehicleMake: job.make,
      products: job.count,
      sourceSize: `${photo.sourceWidth}x${photo.sourceHeight}`,
      outputSize: `${CANVAS}x${CANVAS}`,
      bytes: stat.size,
      flag: NEEDS_PHOTO_UPGRADE[job.rawSource] ?? null,
    });
    done++;
    if (done % 25 === 0 || done === jobs.size) {
      console.log(`  [${done}/${jobs.size}] standardized`);
    }
  }

  fs.writeFileSync(CATALOG_PATH, `${JSON.stringify(catalog, null, 2)}\n`, "utf8");
  const totalBytes = report.reduce((sum, r) => sum + r.bytes, 0);
  const reportPath = path.join(ROOT, "scripts", "image-audit-report.json");
  fs.writeFileSync(reportPath, `${JSON.stringify({ generatedAt: new Date().toISOString(), totalProducts: catalog.length, totalVariants: report.length, totalBytes, needsUpgrade: NEEDS_PHOTO_UPGRADE, items: report }, null, 2)}\n`, "utf8");

  console.log(`\nDone!`);
  console.log(`  Products updated: ${catalog.length}`);
  console.log(`  Unique Full HD (1920x1920) automaker images: ${report.length}`);
  console.log(`  Total output size: ${(totalBytes / 1024 / 1024).toFixed(2)} MB`);
  console.log(`  Audit report: scripts/image-audit-report.json`);
}

main().catch(err => {
  console.error(err);
  process.exit(1);
});
