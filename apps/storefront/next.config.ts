import type { NextConfig } from "next";

const cdnAssetPrefix = process.env.CDN_ASSET_PREFIX?.trim().replace(/\/+$/, "");

const nextConfig: NextConfig = {
  output: "standalone",
  images: { formats: ["image/avif", "image/webp"] },
  ...(cdnAssetPrefix ? { assetPrefix: cdnAssetPrefix } : {}),
};

export default nextConfig;
