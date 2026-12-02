// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import AdminPage from "./page";

afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

it("shows a pending order with the buyer and saved address", async () => {
  const empty = { items: [], total: 0, page: 1, pageSize: 25 };
  const order = { id: "pedido-1", status: "pending", buyerEmail: "cliente@example.test", buyerAccountId: "conta-1", buyerName: "Cliente Histórico", buyerPhone: "11999999999", shippingStreet: "Rua A", shippingNumber: "12", shippingComplement: "Apto 2", shippingNeighborhood: "Centro", shippingCity: "São Paulo", shippingState: "SP", shippingCep: "01001000", itemsTotal: 20, shippingTotal: 5, createdAt: "2026-01-01T12:00:00Z", paidAt: null, items: [{ sku: "SKU-1", name: "Peça", quantity: 1, unitPrice: 20 }] };
  vi.stubGlobal("fetch", vi.fn(async (url: string) => ({ ok: true, json: async () => {
    if (url.includes("/orders?")) return { ...empty, items: [order], total: 1 };
    if (url.includes("/dashboard")) return { products: 0, publishedProducts: 0, lowStock: 0 };
    if (url.includes("/overview")) return { accounts: 0, orders: 1, pendingOrders: 1, visitsToday: 0, visitsSevenDays: 0 };
    if (url.endsWith("/categories") || url.endsWith("/brands")) return [];
    return empty;
  } })));
  render(<AdminPage />);
  expect(await screen.findByText(/Cliente Histórico/)).toBeTruthy();
  expect(screen.getByText(/Rua A, 12, Apto 2/)).toBeTruthy();
  expect(screen.getByText(/Aguardando pagamento.*cliente@example.test/)).toBeTruthy();
});
