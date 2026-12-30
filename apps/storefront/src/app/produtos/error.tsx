"use client";

import { CatalogRouteError } from "@/components/catalog/CatalogRouteError";

export default function ProductsError({ reset }: { error: Error & { digest?: string }; reset: () => void }) {
  return <CatalogRouteError itemLabel="o catálogo de produtos" reset={reset} />;
}
