// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { ProductEditor, type AdminProductRecord } from "./ProductEditor";

afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

it("sends the stock adjustment with its reason and evidence", async () => {
  const fetchMock = vi.fn(async () => ({ ok: true }));
  vi.stubGlobal("fetch", fetchMock);
  const product: AdminProductRecord = { id: "p1", name: "Peça", slug: "peca", sku: "SKU", price: 10, published: false, inactive: false, brandId: "b1", categoryId: "c1", manufacturerCode: null, shortDescription: null, description: null, priceSourceReference: null, stockSourceReference: null, compatibilitySourceReference: null, vehicleFamilies: [], supplierConfirmedAt: null, applicationNotes: null, weightKg: null, heightCm: null, widthCm: null, lengthCm: null, available: 3, imageUrl: null, images: [] };
  render(<ProductEditor product={product} brands={[{ id: "b1", name: "Marca" }]} categories={[{ id: "c1", name: "Categoria" }]} onSaved={async () => {}} />);
  fireEvent.click(screen.getByText("Editar dados do produto"));
  fireEvent.change(screen.getByLabelText("Alteração de quantidade"), { target: { value: "2" } });
  fireEvent.change(screen.getByLabelText("Justificativa"), { target: { value: "Recebimento" } });
  fireEvent.change(screen.getByLabelText("Fonte do estoque"), { target: { value: "Nota fiscal 123" } });
  fireEvent.click(screen.getByRole("button", { name: "Registrar ajuste" }));
  await waitFor(() => expect(fetchMock).toHaveBeenCalledOnce());
  const [url, options] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
  expect(url).toBe("/api/v1/admin/inventory/p1/adjustments");
  expect(JSON.parse(String(options.body))).toEqual({ delta: 2, reason: "Recebimento", sourceReference: "Nota fiscal 123" });
});
