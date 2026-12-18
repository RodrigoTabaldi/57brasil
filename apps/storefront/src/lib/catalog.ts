export type ProductSummary = { id: string; name: string; slug: string; sku: string; price: number; brand: string; category: string; imageUrl: string | null };
export type ProductDetail = ProductSummary & { manufacturerCode: string | null; shortDescription: string | null; description: string | null; brandSlug: string; categorySlug: string; weightKg: number | null; heightCm: number | null; widthCm: number | null; lengthCm: number | null; images: { id: string; url: string; altText: string }[] };
export type ProductPage = { items: ProductSummary[]; total: number; page: number; pageSize: number };
export type ProductFacets = { categories: { slug: string; name: string; count: number }[]; brands: { slug: string; name: string; count: number }[] };
export type PartType = { id: string; name: string; slug: string; group: string; groupSlug: string; imageUrl: string | null; sku?: string; manufacturerCode?: string; brand?: string; vehicleMake?: string | null; vehicleMakeSlug?: string | null; description?: string; shortDescription?: string };
export type PartTypePage = { items: PartType[]; total: number; page: number; pageSize: number; vehicleTypeApplied?: string | null };
export type PartTypeGroup = { name: string; slug: string; count: number };
export type CatalogCategory = PartTypeGroup & { groupSlug: string };
export function catalogItemImage(item: PartType): string | null {
  return item.groupSlug === "oleos-e-lubrificantes" && item.imageUrl === "/catalog-oil.svg"
    ? "/demo-parts/motor-oil-white.png"
    : item.imageUrl;
}
const baseUrl = process.env.API_INTERNAL_URL ?? "http://127.0.0.1:5250";
const TAXONOMY_TTL_MS = process.env.NODE_ENV === "test" ? 0 : 60_000;
const FACETS_TTL_MS = process.env.NODE_ENV === "test" ? 0 : 15_000;
type CacheEntry<T> = { value: T; expiresAt: number };
let groupsCache: CacheEntry<PartTypeGroup[]> | null = null;
let groupsInFlight: Promise<PartTypeGroup[]> | null = null;
let categoriesCache: CacheEntry<CatalogCategory[]> | null = null;
let categoriesInFlight: Promise<CatalogCategory[]> | null = null;
let brandsCache: CacheEntry<PartTypeGroup[]> | null = null;
let brandsInFlight: Promise<PartTypeGroup[]> | null = null;
let makesCache: CacheEntry<PartTypeGroup[]> | null = null;
let makesInFlight: Promise<PartTypeGroup[]> | null = null;
let facetsCache: CacheEntry<ProductFacets> | null = null;
let facetsInFlight: Promise<ProductFacets> | null = null;

export async function getPartTypes(params: URLSearchParams): Promise<PartTypePage> {
  const response = await fetch(`${baseUrl}/api/v1/catalog-items?${params}`, { cache: "no-store" });
  if (!response.ok) throw new Error("Não foi possível carregar os tipos de peças.");
  const result = await response.json() as PartTypePage;
  const vehicleType = params.get("vehicleType");
  if (vehicleType && result.vehicleTypeApplied !== vehicleType) throw new Error("O filtro de veículo não está disponível nesta versão da API.");
  return result;
}
export async function getPartTypeGroups(): Promise<PartTypeGroup[]> {
  const now = Date.now();
  if (groupsCache && groupsCache.expiresAt > now) return groupsCache.value;
  if (!groupsInFlight) {
    groupsInFlight = fetch(`${baseUrl}/api/v1/catalog-items/groups`, { cache: "no-store" })
      .then(async response => {
        if (!response.ok) throw new Error("Não foi possível carregar os grupos de peças.");
        const data = await response.json() as PartTypeGroup[];
        groupsCache = { value: data, expiresAt: Date.now() + TAXONOMY_TTL_MS };
        return data;
      })
      .finally(() => { groupsInFlight = null; });
  }
  return groupsInFlight;
}
export async function getCatalogCategories(): Promise<CatalogCategory[]> {
  const now = Date.now();
  if (categoriesCache && categoriesCache.expiresAt > now) return categoriesCache.value;
  if (!categoriesInFlight) {
    categoriesInFlight = fetch(`${baseUrl}/api/v1/catalog-items/categories`, { cache: "no-store" })
      .then(async response => {
        if (!response.ok) throw new Error("Não foi possível carregar as categorias de peças.");
        const data = await response.json() as CatalogCategory[];
        categoriesCache = { value: data, expiresAt: Date.now() + TAXONOMY_TTL_MS };
        return data;
      })
      .finally(() => { categoriesInFlight = null; });
  }
  return categoriesInFlight;
}
export async function getCatalogBrands(): Promise<PartTypeGroup[]> {
  const now = Date.now();
  if (brandsCache && brandsCache.expiresAt > now) return brandsCache.value;
  if (!brandsInFlight) {
    brandsInFlight = fetch(`${baseUrl}/api/v1/catalog-items/brands`, { cache: "no-store" })
      .then(async response => {
        if (!response.ok) throw new Error("Não foi possível carregar os fabricantes.");
        const data = await response.json() as PartTypeGroup[];
        brandsCache = { value: data, expiresAt: Date.now() + TAXONOMY_TTL_MS };
        return data;
      })
      .finally(() => { brandsInFlight = null; });
  }
  return brandsInFlight;
}
export async function getCatalogMakes(): Promise<PartTypeGroup[]> {
  const now = Date.now();
  if (makesCache && makesCache.expiresAt > now) return makesCache.value;
  if (!makesInFlight) {
    makesInFlight = fetch(`${baseUrl}/api/v1/catalog-items/makes`, { cache: "no-store" })
      .then(async response => {
        if (!response.ok) throw new Error("Não foi possível carregar as montadoras.");
        const data = await response.json() as PartTypeGroup[];
        makesCache = { value: data, expiresAt: Date.now() + TAXONOMY_TTL_MS };
        return data;
      })
      .finally(() => { makesInFlight = null; });
  }
  return makesInFlight;
}
export async function getPartType(slug: string): Promise<PartType | null> {
  const response = await fetch(`${baseUrl}/api/v1/catalog-items/${encodeURIComponent(slug)}`, { cache: "no-store" });
  if (response.status === 404) return null;
  if (!response.ok) throw new Error("Não foi possível carregar o tipo de peça.");
  return response.json() as Promise<PartType>;
}
export async function getProducts(params: URLSearchParams): Promise<ProductPage> {
  const response = await fetch(`${baseUrl}/api/v1/products?${params}`, { cache: "no-store" });
  if (!response.ok) throw new Error("Não foi possível carregar o catálogo.");
  return response.json() as Promise<ProductPage>;
}
export async function getProductFacets(params = new URLSearchParams()): Promise<ProductFacets> {
  if (params.size === 0 && FACETS_TTL_MS > 0) {
    const now = Date.now();
    if (facetsCache && facetsCache.expiresAt > now) return facetsCache.value;
    if (!facetsInFlight) {
      facetsInFlight = fetch(`${baseUrl}/api/v1/products/facets`, { cache: "no-store" })
        .then(async response => {
          if (!response.ok) throw new Error("Não foi possível carregar os filtros.");
          const data = await response.json() as ProductFacets;
          facetsCache = { value: data, expiresAt: Date.now() + FACETS_TTL_MS };
          return data;
        })
        .finally(() => { facetsInFlight = null; });
    }
    return facetsInFlight;
  }
  const response = await fetch(`${baseUrl}/api/v1/products/facets?${params}`, { cache: "no-store" });
  if (!response.ok) throw new Error("Não foi possível carregar os filtros.");
  return response.json() as Promise<ProductFacets>;
}
export async function getProduct(slug: string): Promise<ProductDetail | null> {
  const response = await fetch(`${baseUrl}/api/v1/products/${encodeURIComponent(slug)}`, { cache: "no-store" });
  if (response.status === 404) return null;
  if (!response.ok) throw new Error("Não foi possível carregar o produto.");
  return response.json() as Promise<ProductDetail>;
}
export function formatPrice(value: number): string { return new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" }).format(value); }
export type Application = {make:string;model:string;version:string;startYear:number;endYear:number;restriction:string|null};
export async function getApplications(slug:string):Promise<Application[]>{const response=await fetch(`${baseUrl}/api/v1/products/${encodeURIComponent(slug)}/applications`,{cache:"no-store"});if(!response.ok)throw new Error("Não foi possível carregar as aplicações.");return response.json() as Promise<Application[]>}
