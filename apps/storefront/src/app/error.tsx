"use client";

import { CatalogRouteError } from "@/components/catalog/CatalogRouteError";

export default function RootError({ reset }: { error: Error & { digest?: string }; reset: () => void }) {
  return <CatalogRouteError itemLabel="esta página" reset={reset} />;
}
