import Link from "next/link";
import type { PartType } from "@/lib/catalog";
import { CatalogImage } from "@/components/catalog/CatalogImage";
import { catalogItemImage } from "@/lib/catalog";

export function PartTypeCard({ item }: { item: PartType }) {
  return <article className="product-card showcase-card part-type-card">
    <Link className="part-type-card-link" href={`/tipos/${item.slug}`}>
      <div className="product-art showcase-art">
        <CatalogImage src={catalogItemImage(item)} alt={`Foto de referência de ${item.name}${item.brand ? ` (${item.brand})` : ""}`} sizes="(max-width: 650px) 50vw, (max-width: 900px) 33vw, 25vw" />
      </div>
      <div className="product-card-body">
        <h3>{item.name}</h3>
      </div>
    </Link>

  </article>;
}
