import { cache } from "react";

export type ProductSummary = { id: string; name: string; slug: string; sku: string; price: number; brand: string; category: string; imageUrl: string | null };
export type ProductDetail = ProductSummary & { manufacturerCode: string | null; shortDescription: string | null; description: string | null; brandSlug: string; categorySlug: string; weightKg: number | null; heightCm: number | null; widthCm: number | null; lengthCm: number | null; images: { id: string; url: string; altText: string }[] };
export type ProductPage = { items: ProductSummary[]; total: number; page: number; pageSize: number };
export type ProductFacets = { categories: { slug: string; name: string; count: number }[]; brands: { slug: string; name: string; count: number }[] };
export type PartType = { id: string; name: string; slug: string; group: string; groupSlug: string; imageUrl: string | null; sku?: string; manufacturerCode?: string; brand?: string; vehicleMake?: string | null; vehicleMakeSlug?: string | null; description?: string; shortDescription?: string };
export type PartTypePage = { items: PartType[]; total: number; page: number; pageSize: number; vehicleTypeApplied?: string | null; nextCursor?: string | null };
export type PartTypeGroup = { name: string; slug: string; count: number };
export type CatalogCategory = PartTypeGroup & { groupSlug: string };
export function catalogItemImage(item: PartType): string | null {
  return item.groupSlug === "oleos-e-lubrificantes" && item.imageUrl === "/catalog-oil.svg"
    ? "/demo-parts/motor-oil-white.png"
    : item.imageUrl;
}
const baseUrl = process.env.API_INTERNAL_URL ?? "http://127.0.0.1:5250";
const API_TIMEOUT_MS = 5_000;
const TAXONOMY_TTL_MS = process.env.NODE_ENV === "test" ? 0 : 15_000;
const FACETS_TTL_MS = process.env.NODE_ENV === "test" ? 0 : 15_000;
type CacheEntry<T> = { value: T; expiresAt: number };
type CacheSlot<T> = { cache: CacheEntry<T> | null; inFlight: Promise<T> | null };

function fetchApi(path: string, init?: RequestInit): Promise<Response> {
  return fetch(`${baseUrl}${path}`, {
    cache: "no-store",
    signal: AbortSignal.timeout(API_TIMEOUT_MS),
    ...init,
  });
}

function createSlot<T>(): CacheSlot<T> {
  return { cache: null, inFlight: null };
}

async function loadCached<T>(slot: CacheSlot<T>, ttlMs: number, loader: () => Promise<T>): Promise<T> {
  const now = Date.now();
  if (ttlMs > 0 && slot.cache && slot.cache.expiresAt > now) return slot.cache.value;
  if (!slot.inFlight) {
    slot.inFlight = loader()
      .then(data => {
        if (ttlMs > 0) slot.cache = { value: data, expiresAt: Date.now() + ttlMs };
        return data;
      })
      .finally(() => { slot.inFlight = null; });
  }
  return slot.inFlight;
}

const groupsSlot = createSlot<PartTypeGroup[]>();
const categoriesSlot = createSlot<CatalogCategory[]>();
const brandsSlot = createSlot<PartTypeGroup[]>();
const makesSlot = createSlot<PartTypeGroup[]>();
const facetsSlot = createSlot<ProductFacets>();

export async function getPartTypes(params: URLSearchParams): Promise<PartTypePage> {
  const response = await fetchApi(`/api/v1/catalog-items?${params}`);
  if (!response.ok) throw new Error("Não foi possível carregar os tipos de peças.");
  const result = await response.json() as PartTypePage;
  const vehicleType = params.get("vehicleType");
  if (vehicleType && result.vehicleTypeApplied !== vehicleType) throw new Error("O filtro de veículo não está disponível nesta versão da API.");
  return result;
}
export function getPartTypeGroups(): Promise<PartTypeGroup[]> {
  return loadCached(groupsSlot, TAXONOMY_TTL_MS, async () => {
    const response = await fetchApi("/api/v1/catalog-items/groups");
    if (!response.ok) throw new Error("Não foi possível carregar os grupos de peças.");
    return response.json() as Promise<PartTypeGroup[]>;
  });
}
export function getCatalogCategories(): Promise<CatalogCategory[]> {
  return loadCached(categoriesSlot, TAXONOMY_TTL_MS, async () => {
    const response = await fetchApi("/api/v1/catalog-items/categories");
    if (!response.ok) throw new Error("Não foi possível carregar as categorias de peças.");
    return response.json() as Promise<CatalogCategory[]>;
  });
}
export function getCatalogBrands(): Promise<PartTypeGroup[]> {
  return loadCached(brandsSlot, TAXONOMY_TTL_MS, async () => {
    const response = await fetchApi("/api/v1/catalog-items/brands");
    if (!response.ok) throw new Error("Não foi possível carregar os fabricantes.");
    return response.json() as Promise<PartTypeGroup[]>;
  });
}
export function getCatalogMakes(): Promise<PartTypeGroup[]> {
  return loadCached(makesSlot, TAXONOMY_TTL_MS, async () => {
    const response = await fetchApi("/api/v1/catalog-items/makes");
    if (!response.ok) throw new Error("Não foi possível carregar as montadoras.");
    return response.json() as Promise<PartTypeGroup[]>;
  });
}
export const getPartType = cache(async (slug: string): Promise<PartType | null> => {
  const response = await fetchApi(`/api/v1/catalog-items/${encodeURIComponent(slug)}`);
  if (response.status === 404) return null;
  if (!response.ok) throw new Error("Não foi possível carregar o tipo de peça.");
  return response.json() as Promise<PartType>;
});
export async function getProducts(params: URLSearchParams): Promise<ProductPage> {
  const response = await fetchApi(`/api/v1/products?${params}`);
  if (!response.ok) throw new Error("Não foi possível carregar o catálogo.");
  return response.json() as Promise<ProductPage>;
}
export async function getProductFacets(params = new URLSearchParams()): Promise<ProductFacets> {
  if (params.size === 0 && FACETS_TTL_MS > 0) {
    return loadCached(facetsSlot, FACETS_TTL_MS, async () => {
      const response = await fetchApi("/api/v1/products/facets");
      if (!response.ok) throw new Error("Não foi possível carregar os filtros.");
      return response.json() as Promise<ProductFacets>;
    });
  }
  const response = await fetchApi(`/api/v1/products/facets?${params}`);
  if (!response.ok) throw new Error("Não foi possível carregar os filtros.");
  return response.json() as Promise<ProductFacets>;
}
export const getProduct = cache(async (slug: string): Promise<ProductDetail | null> => {
  const response = await fetchApi(`/api/v1/products/${encodeURIComponent(slug)}`);
  if (response.status === 404) return null;
  if (!response.ok) throw new Error("Não foi possível carregar o produto.");
  return response.json() as Promise<ProductDetail>;
});
export function formatPrice(value: number): string { return new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" }).format(value); }
export type Application = {make:string;model:string;version:string;startYear:number;endYear:number;restriction:string|null};
export async function getApplications(slug:string):Promise<Application[]>{const response=await fetchApi(`/api/v1/products/${encodeURIComponent(slug)}/applications`);if(!response.ok)throw new Error("Não foi possível carregar as aplicações.");return response.json() as Promise<Application[]>}
