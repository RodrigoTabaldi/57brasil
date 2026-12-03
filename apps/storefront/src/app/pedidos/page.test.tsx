// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import OrdersPage from "./page";

afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

it("lists the account orders and loads the saved details", async () => {
  const summary = { id: "order-1", status: 0, createdAt: "2026-12-01T12:00:00Z", itemsTotal: 40 };
  const detail = { ...summary, buyerName: "Cliente original", buyerEmail: "cliente@example.test", buyerPhone: "11999999999", shippingCep: "01001000", shippingStreet: "Rua original", shippingNumber: "12", shippingComplement: null, shippingNeighborhood: "Centro", shippingCity: "São Paulo", shippingState: "SP", shippingServiceName: "Entrega", shippingTotal: 5, items: [{ sku: "SKU-1", name: "Peça original", quantity: 2, unitPrice: 20 }] };
  vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL) => ({ ok: true, json: async () => String(input).includes("order-1") ? detail : [summary] })));
  render(<OrdersPage />);
  fireEvent.click(await screen.findByRole("button", { name: "Ver detalhes" }));
  expect(await screen.findByText(/Cliente original/)).toBeTruthy();
  expect(screen.getByText(/Rua original/)).toBeTruthy();
  expect(screen.getByText(/Peça original/)).toBeTruthy();
  expect(screen.getByText(/Estado: Pendente/)).toBeTruthy();
});

it("clears the previous account history when authentication changes", async () => {
  let signedIn = true;
  vi.stubGlobal("fetch", vi.fn(async () => signedIn ? { ok: true, json: async () => [{ id: "private-order", status: 0, createdAt: "2026-12-01T12:00:00Z", itemsTotal: 1 }] } : { ok: false }));
  render(<OrdersPage />);
  expect(await screen.findByText(/private-order/)).toBeTruthy();
  signedIn = false; fireEvent(window, new Event("auth-updated"));
  expect(await screen.findByText(/Não foi possível carregar seus pedidos/)).toBeTruthy();
  expect(screen.queryByText(/private-order/)).toBeNull();
});
