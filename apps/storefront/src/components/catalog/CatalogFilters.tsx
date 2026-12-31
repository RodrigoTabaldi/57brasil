import Link from "next/link";
import { Circle, Cog, Disc3, Filter, Grid2X2, Lightbulb, Search, Settings2, Zap, type LucideIcon } from "lucide-react";
import type { ProductFacets } from "@/lib/catalog";
import { CatalogFilterForm } from "@/components/catalog/CatalogFilterForm";

const popularPartTypes = [
  { slug: "iluminacao", name: "Lanterna e iluminação", icon: Lightbulb },
  { slug: "freios", name: "Freios", icon: Disc3 },
  { slug: "filtros", name: "Filtros", icon: Filter },
  { slug: "suspensao-e-direcao", name: "Suspensão e direção", icon: Settings2 },
  { slug: "motor", name: "Motor", icon: Cog },
  { slug: "sistema-eletrico", name: "Sistema elétrico", icon: Zap },
  { slug: "pneus-e-rodas", name: "Pneus e rodas", icon: Circle },
] as const;
const featuredCategories = [{ slug: "freios", name: "Freios" }, { slug: "filtros", name: "Filtros" }, { slug: "suspensao-e-direcao", name: "Suspensão e Direção" }, { slug: "motor", name: "Motor" }, { slug: "pneus-e-rodas", name: "Pneus e Rodas" }];
const categoryIcons: Record<string, LucideIcon> = { iluminacao: Lightbulb, freios: Disc3, filtros: Filter, "suspensao-e-direcao": Settings2, motor: Cog, "sistema-eletrico": Zap, "pneus-e-rodas": Circle };
type Props = {
  facets: ProductFacets;
  query?: string;
  category?: string;
  brand?: string;
  vehicleType?: string;
  count?: number;
  catalogItems?: boolean;
  make?: string;
  makes?: { slug: string; name: string; count: number }[];
};

export function CatalogFilters({ facets, query, category, brand, vehicleType, count, catalogItems = false, make, makes = [] }: Props) {
  const categories = facets.categories;
  const brands = facets.brands.filter(item => item.slug !== "marca-a-confirmar");
  const featured = catalogItems
    ? categories.slice(0, 5).map(item => ({ ...item, count: item.count as number | undefined }))
    : featuredCategories.map(item => ({ ...item, count: categories.find(category => category.slug === item.slug)?.count }));
  const selected = categories.find(item => item.slug === category);
  if (selected && !featured.some(item => item.slug === selected.slug)) featured.push(selected);
  const popularOptions = catalogItems
    ? categories.map(item => ({ ...item, icon: popularPartTypes.find(option => option.slug === item.slug)?.icon ?? Cog }))
    : [];
  const categoryOptions = catalogItems
    ? [
        ...popularOptions.map(({ slug, name }) => ({ slug, name })),
        ...categories.filter(item => !popularOptions.some(p => p.slug === item.slug)).map(({ slug, name }) => ({ slug, name })),
      ]
    : [...featured, ...categories.filter(item => !featured.some(featuredItem => featuredItem.slug === item.slug))];
  function categoryHref(slug?: string) {
    const params = new URLSearchParams();
    if (query) params.set("q", query);
    if (slug) params.set("categoria", slug);
    if (brand) params.set("marca", brand);
    if (make) params.set("montadora", make);
    if (vehicleType) params.set("tipo", vehicleType);
    return `/${params.size ? `?${params}` : ""}#catalogo`;
  }
  return <div className="catalog-filter-area">
    <div className="catalog-search-panel">
      <div className="filter-intro"><div><span className="filter-eyebrow">ENCONTRE SUA PEÇA</span><h3>Por onde quer começar?</h3><p>Escolha um caminho e refine sua busca abaixo.</p></div></div>
      {!catalogItems && (
        <section className="catalog-filter-section" aria-labelledby="home-categories-title">
          <div className="catalog-filter-section-heading"><h4 id="home-categories-title">Peças em destaque</h4></div>
          <nav className="catalog-group-filters" aria-label="Filtrar produtos por categoria">
            <Link href={categoryHref()} aria-current={!category ? "page" : undefined}><Grid2X2 size={19} aria-hidden="true" /><span>Todas as peças</span></Link>
            {featured.map(item => { const Icon = categoryIcons[item.slug] ?? Cog; return <Link href={categoryHref(item.slug)} aria-current={category === item.slug ? "page" : undefined} key={item.slug}><Icon size={19} aria-hidden="true" /><span>{item.name}</span>{item.count != null && <small>{item.count}</small>}</Link>; })}
          </nav>
        </section>
      )}
      <section className="catalog-filter-section" aria-label="Refinar produtos">
        <CatalogFilterForm className="catalog-filter-form catalog-filter-form-real" action="/" hash="#catalogo">
          {vehicleType && <input type="hidden" name="tipo" value={vehicleType} />}
          <label className="catalog-search-field"><span>Nome ou código</span><span className="catalog-field-control"><Search size={19} aria-hidden="true" /><input key={query ?? ""} name="q" type="search" defaultValue={query ?? ""} placeholder="Ex.: lanterna gol g5…" autoComplete="off" /></span></label>
          <label className="catalog-price-field"><span>Tipo de peça</span><select key={category ?? ""} name="categoria" defaultValue={category ?? ""}><option value="">Todas as peças</option>{categoryOptions.map(item => <option key={item.slug} value={item.slug}>{item.name}</option>)}</select></label>
          {catalogItems ? (
            <label className="catalog-price-field"><span>Montadora</span><select key={make ?? ""} name="montadora" defaultValue={make ?? ""} disabled={makes.length === 0}><option value="">Todas as montadoras</option>{makes.map(item => <option key={item.slug} value={item.slug}>{item.name}</option>)}</select></label>
          ) : (
            <label className="catalog-price-field"><span>Marca da peça</span><select key={brand ?? ""} name="marca" defaultValue={brand ?? ""} disabled={brands.length === 0}><option value="">{brands.length ? "Todas as marcas" : "Marcas não cadastradas"}</option>{brands.map(item => <option key={item.slug} value={item.slug}>{item.name}</option>)}</select></label>
          )}
          {catalogItems && <label className="catalog-price-field"><span>Marca da peça</span><select key={brand ?? ""} name="marca" defaultValue={brand ?? ""} disabled={brands.length === 0}><option value="">Todas as marcas</option>{brands.map(item => <option key={item.slug} value={item.slug}>{item.name}</option>)}</select></label>}
          <button type="submit">Ver resultados</button>
        </CatalogFilterForm>
      </section>
    </div>
    <div className="catalog-filter-footer">{count != null && <p className="catalog-filter-count" role="status">{count} {count === 1 ? "item encontrado" : "itens encontrados"}</p>}{(query || category || brand || make || vehicleType) && <Link href="/#catalogo">Limpar filtros</Link>}</div>
  </div>;
}
