import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Truck } from "lucide-react";
import { CatalogImage } from "@/components/catalog/CatalogImage";
import { PartDetailTabs } from "@/components/catalog/PartDetailTabs";
import { ProductPurchaseRequest } from "@/components/catalog/ProductPurchaseRequest";
import { catalogItemImage, getPartType } from "@/lib/catalog";

type Props = { params: Promise<{ slug: string }> };

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const item = await getPartType((await params).slug);
  return { title: item ? `${item.name} | Catálogo 57 Brasil` : "Peça não encontrada" };
}

export default async function PartTypeDetail({ params }: Props) {
  const item = await getPartType((await params).slug);
  if (!item) notFound();

  const makeHref = item.vehicleMakeSlug ? `/produtos?montadora=${encodeURIComponent(item.vehicleMakeSlug)}` : null;

  return <main id="main-content" className="shell catalog-page part-type-detail-page">
    <nav className="breadcrumb" aria-label="Navegação estrutural">
      <Link href="/">Início</Link>
      <span>/</span>
      <Link href="/produtos">Catálogo</Link>
      <span>/</span>
      <Link href={`/produtos?grupo=${encodeURIComponent(item.groupSlug)}`}>{item.group}</Link>
      <span>/</span>
      <span>{item.name}</span>
    </nav>

    <article className="part-type-detail">
      <div className="part-type-detail-image">
        <CatalogImage src={catalogItemImage(item)} alt={item.name} sizes="(max-width: 800px) 100vw, 50vw" priority />
      </div>

      <div className="part-type-detail-info">
        <h1>{item.name}</h1>

        <dl className="part-type-meta">
          {item.vehicleMake && (
            <div>
              <dt>Linha / Montadora:</dt>
              <dd>{makeHref ? <Link href={makeHref}>{item.vehicleMake}</Link> : item.vehicleMake}</dd>
            </div>
          )}
          <div>
            <dt>Disponibilidade:</dt>
            <dd><strong>Sob consulta</strong></dd>
          </div>
          {item.manufacturerCode && (
            <div>
              <dt>Código de referência:</dt>
              <dd><strong>{item.manufacturerCode}</strong></dd>
            </div>
          )}
          {item.sku && (
            <div>
              <dt>SKU:</dt>
              <dd>{item.sku}</dd>
            </div>
          )}
        </dl>

        <div className="part-type-price-block">
          <strong className="part-type-price">Sob consulta</strong>
          <p>Preço, pagamento e disponibilidade confirmados pela equipe antes da cobrança.</p>
        </div>

        <ProductPurchaseRequest
          productId={item.id}
          buttonLabel="COMPRAR"
          buttonClassName="button part-buy-cta"
          showCartButton
        />

        <p className="part-type-shipping-note">
          <Truck size={18} aria-hidden="true" />
          <span>Frete calculado após confirmação da peça e endereço de entrega.</span>
        </p>
      </div>
    </article>

    <PartDetailTabs
      name={item.name}
      group={item.group}
      sku={item.sku}
      manufacturerCode={item.manufacturerCode}
      vehicleMake={item.vehicleMake}
      description={item.description}
    />
  </main>;
}
