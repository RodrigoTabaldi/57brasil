import Link from "next/link";
import { ArrowRight, SlidersHorizontal } from "lucide-react";
import { getCatalogBrands, getCatalogCategories, getCatalogMakes, getPartTypeGroups, getPartTypes, getProducts, getProductFacets } from "@/lib/catalog";
import { ProductCard } from "@/components/catalog/ProductCard";
import { PartTypeCard } from "@/components/catalog/PartTypeCard";
import { CatalogRetryButton } from "@/components/catalog/CatalogRetryButton";
import { CatalogFilterForm } from "@/components/catalog/CatalogFilterForm";

type Filters = { q?: string; grupo?: string; categoria?: string; page?: string; cursor?: string; produtosPagina?: string; marca?: string; montadora?: string; vehicleType?: string; vehicleVersion?: string; year?: string };
type Props = { searchParams: Promise<Filters> };

function appendVehicleParams(params: URLSearchParams, filters: Filters) {
  if (filters.vehicleType) params.set("vehicleType", filters.vehicleType);
  if (filters.vehicleVersion) params.set("vehicleVersion", filters.vehicleVersion);
  if (filters.year) params.set("year", filters.year);
}

function pageHref(filters: Filters, page: number, cursor?: string | null) {
  const params = new URLSearchParams();
  if (filters.q) params.set("q", filters.q);
  if (filters.categoria || filters.grupo) params.set(filters.categoria ? "categoria" : "grupo", (filters.categoria || filters.grupo)!);
  if (filters.montadora) params.set("montadora", filters.montadora);
  if (filters.marca) params.set("marca", filters.marca);
  appendVehicleParams(params, filters);
  if (filters.produtosPagina) params.set("produtosPagina", filters.produtosPagina);
  params.set("page", String(page));
  if (cursor) params.set("cursor", cursor);
  return `/produtos?${params}#pecas-catalogadas`;
}

function productsPageHref(filters: Filters, page: number) {
  const params = new URLSearchParams();
  if (filters.q) params.set("q", filters.q);
  if (filters.categoria || filters.grupo) params.set(filters.categoria ? "categoria" : "grupo", (filters.categoria || filters.grupo)!);
  if (filters.montadora) params.set("montadora", filters.montadora);
  if (filters.marca) params.set("marca", filters.marca);
  appendVehicleParams(params, filters);
  if (filters.page) params.set("page", filters.page);
  params.set("produtosPagina", String(page));
  return `/produtos?${params}#available-products-title`;
}

export default async function ProductsPage({ searchParams }: Props) {
  const filters = await searchParams;
  const selectedGroup = filters.categoria || filters.grupo;
  const currentPage = filters.page ?? "1";
  const params = new URLSearchParams({ page: currentPage });
  if (filters.q) params.set("q", filters.q);
  if (selectedGroup) params.set("group", selectedGroup);
  if (filters.marca) params.set("brand", filters.marca);
  if (filters.montadora) params.set("make", filters.montadora);
  if (filters.vehicleType) params.set("vehicleType", filters.vehicleType);
  if (filters.cursor) params.set("cursor", filters.cursor);
  const productParams = new URLSearchParams({ page: filters.produtosPagina ?? "1" });
  if (filters.q) productParams.set("q", filters.q);
  if (selectedGroup) productParams.set("category", selectedGroup);
  if (filters.marca) productParams.set("brand", filters.marca);
  if (filters.vehicleType) productParams.set("vehicleType", filters.vehicleType);
  if (filters.vehicleVersion) productParams.set("vehicleVersion", filters.vehicleVersion);
  if (filters.year) productParams.set("year", filters.year);
  const [typesResult, groupsResult, categoriesResult, catalogBrandsResult, catalogMakesResult, productsResult, facetsResult] = await Promise.allSettled([
    getPartTypes(params),
    getPartTypeGroups(),
    getCatalogCategories(),
    getCatalogBrands(),
    getCatalogMakes(),
    filters.montadora ? Promise.resolve(null) : getProducts(productParams),
    getProductFacets(),
  ]);
  const types = typesResult.status === "fulfilled" ? typesResult.value : null;
  const groups = groupsResult.status === "fulfilled" ? groupsResult.value : null;
  const categories = categoriesResult.status === "fulfilled" ? categoriesResult.value : null;
  const catalogBrands = catalogBrandsResult.status === "fulfilled" ? catalogBrandsResult.value : null;
  const catalogMakes = catalogMakesResult.status === "fulfilled" ? catalogMakesResult.value : null;
  const mergedBrands = new Map<string, { slug: string; name: string; count: number }>();
  if (facetsResult.status === "fulfilled") {
    for (const item of facetsResult.value.brands) mergedBrands.set(item.slug, item);
  }
  if (catalogBrands) {
    for (const item of catalogBrands) {
      const existing = mergedBrands.get(item.slug);
      mergedBrands.set(item.slug, existing ? { ...existing, count: existing.count + item.count } : item);
    }
  }
  const brandOptions = [...mergedBrands.values()].sort((a, b) => a.name.localeCompare(b.name, "pt-BR"));

  return <main id="main-content" className="shell catalog-page">
    <nav className="breadcrumb" aria-label="Navegação estrutural"><Link href="/">Início</Link><span>/</span><span>Catálogo de peças</span></nav>
    <div className="catalog-heading"><div><span className="section-kicker">CATÁLOGO 57 BRASIL</span><h1>{filters.q ? `Resultados para “${filters.q}”` : "Peças catalogadas"}</h1><p>Consulte os produtos publicados e, separadamente, as peças catalogadas para referência. Confirme a disponibilidade antes da compra.</p></div><SlidersHorizontal size={27} aria-hidden="true" /></div>
    <div className="catalog-layout"><aside className="filter-panel"><span className="filter-eyebrow">BUSCA NO CATÁLOGO</span><h2>Encontre sua peça</h2><p className="filter-panel-intro">Combine os campos para refinar os resultados.</p><CatalogFilterForm action="/produtos">
      {filters.vehicleType && <input type="hidden" name="vehicleType" value={filters.vehicleType} />}
      {filters.vehicleVersion && <input type="hidden" name="vehicleVersion" value={filters.vehicleVersion} />}
      {filters.year && <input type="hidden" name="year" value={filters.year} />}
      <label htmlFor="catalog-q">Nome, SKU ou código do fabricante</label><input id="catalog-q" name="q" type="search" defaultValue={filters.q ?? ""} placeholder="Ex.: lanterna traseira Gol…" autoComplete="off" />
      <label htmlFor="catalog-group">Grupo ou tipo de peça</label><select id="catalog-group" name="grupo" defaultValue={selectedGroup ?? ""}><option value="">Todos os grupos</option>{facetsResult.status === "fulfilled" && <optgroup label="Categorias de produtos publicados">{facetsResult.value.categories.map(item => <option key={item.slug} value={item.slug}>{item.name} ({item.count})</option>)}</optgroup>}{groups?.map(item => <optgroup key={item.slug} label={item.name}><option value={item.slug}>Todos: {item.name} ({item.count})</option>{categories?.filter(category => category.groupSlug === item.slug).map(category => <option key={category.slug} value={category.slug}>{category.name} ({category.count})</option>)}</optgroup>)}</select>
      {catalogMakes && catalogMakes.length > 0 && <><label htmlFor="catalog-make">Montadora</label><select id="catalog-make" name="montadora" defaultValue={filters.montadora ?? ""}><option value="">Todas as montadoras</option>{catalogMakes.map(item => <option key={item.slug} value={item.slug}>{item.name} ({item.count})</option>)}</select></>}
      {brandOptions.length > 0 && <><label htmlFor="catalog-brand">Marca da peça</label><select id="catalog-brand" name="marca" defaultValue={filters.marca ?? ""}><option value="">Todas as marcas</option>{brandOptions.map(item => <option key={item.slug} value={item.slug}>{item.name}</option>)}</select></>}
      <p className="filter-panel-note">Montadora é uma classificação do cadastro e não confirma compatibilidade.</p>
      <button className="button" type="submit">Aplicar filtros <ArrowRight size={16} aria-hidden="true" /></button><Link className="clear-filters" href="/produtos">Limpar filtros</Link>
    </CatalogFilterForm>{facetsResult.status === "rejected" && <div className="filter-note"><p role="status">Não foi possível carregar os filtros de produtos.</p><CatalogRetryButton /></div>}{types !== null && (groups === null || categories === null) && <div className="filter-note"><p role="status">{groups === null ? "Não foi possível carregar os grupos." : "Não foi possível carregar os tipos de peça."}</p><CatalogRetryButton /></div>}</aside>
      <div className="catalog-results">{(productsResult.status === "rejected" || (productsResult.value !== null && productsResult.value.items.length > 0)) && <section className="catalog-section" aria-labelledby="available-products-title"><h2 id="available-products-title">Produtos publicados</h2>
        {productsResult.status === "rejected" ? <div><p role="status">Não foi possível carregar os produtos. Tente novamente.</p><CatalogRetryButton /></div> : productsResult.value && <><div className="product-grid">{productsResult.value.items.map(product => <ProductCard key={product.id} product={product} />)}</div><nav className="pagination" aria-label="Páginas dos produtos">{productsResult.value.page > 1 && <Link href={productsPageHref(filters, productsResult.value.page - 1)}>Produtos anteriores</Link>}<span>Página {productsResult.value.page} de {Math.ceil(productsResult.value.total / productsResult.value.pageSize)}</span>{productsResult.value.page * productsResult.value.pageSize < productsResult.value.total && <Link href={productsPageHref(filters, productsResult.value.page + 1)}>Próximos produtos</Link>}</nav></>}
      </section>}<section id="pecas-catalogadas" className="catalog-section" aria-labelledby="parts-title"><h2 id="parts-title">Peças catalogadas para referência</h2><p>Estes cadastros são ilustrativos e não representam produtos publicados à venda.</p>
        {types === null ? <div className="catalog-empty"><p role="status">Não foi possível carregar as peças. Tente novamente.</p><CatalogRetryButton /></div> : types.items.length === 0 ? <div className="catalog-empty"><p role="status">Nenhuma peça encontrada com estes filtros.</p><Link className="inline-link" href="/produtos">Limpar filtros</Link></div> : <>{types.total >= 0 && <p className="catalog-count" role="status">{types.total} {types.total === 1 ? "item cadastrado" : "itens cadastrados"}</p>}<div className="product-grid">{types.items.map(item => <PartTypeCard key={item.id} item={item} />)}</div>{(types.total > types.pageSize || types.nextCursor || types.page > 1) && <nav className="pagination" aria-label="Páginas do catálogo">{types.page > 1 && <Link href={pageHref(filters, types.page - 1)}>Anterior</Link>}<span>{types.total >= 0 ? `Página ${types.page} de ${Math.ceil(types.total / types.pageSize)}` : `Página ${types.page}`}</span>{(types.nextCursor || (types.total >= 0 && types.page * types.pageSize < types.total)) && <Link href={pageHref(filters, types.page + 1, types.nextCursor)}>Próxima</Link>}</nav>}</>}
      </section></div>
    </div>
  </main>;
}
