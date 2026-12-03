// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { ProductEditor, type AdminProductRecord } from "./ProductEditor";

afterEach(() => { cleanup(); vi.unstubAllGlobals(); });



it("clears image fields after attaching an image", async () => {
  const fetchMock = vi.fn(async () => ({ ok: true }));
  vi.stubGlobal("fetch", fetchMock);
  const product: AdminProductRecord = { id: "p1", name: "Item", slug: "item", sku: "SKU", price: 10, published: false, inactive: false, brandId: "b1", categoryId: "c1", manufacturerCode: null, shortDescription: null, description: null, priceSourceReference: null, stockSourceReference: null, compatibilitySourceReference: null, vehicleFamilies: [], supplierConfirmedAt: null, applicationNotes: null, weightKg: null, heightCm: null, widthCm: null, lengthCm: null, available: 0, imageUrl: null, images: [] };
  render(<ProductEditor product={product} brands={[{ id: "b1", name: "Marca" }]} categories={[{ id: "c1", name: "Categoria" }]} onSaved={async () => {}} />);
  fireEvent.click(screen.getByText("Editar dados do produto"));
  const url = screen.getByLabelText("Adicionar imagem (URL HTTPS)") as HTMLInputElement;
  const alt = screen.getByLabelText("Texto alternativo da imagem") as HTMLInputElement;
  fireEvent.change(url, { target: { value: "https://example.test/image.jpg" } });
  fireEvent.change(alt, { target: { value: "Imagem" } });
  fireEvent.submit(url.closest("form")!);
  await waitFor(() => expect(url.value).toBe(""));
  expect(alt.value).toBe("");
  expect(fetchMock).toHaveBeenCalledTimes(2);
});
