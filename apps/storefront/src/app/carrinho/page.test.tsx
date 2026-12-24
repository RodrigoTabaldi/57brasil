// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import CartPage from "./page";
afterEach(() => { cleanup(); vi.unstubAllGlobals(); });
it("requires confirmation of the current server price", async () => {
  const item = { id: "item", productId: "p", name: "Peça", slug: "peca", quantity: 2, price: 30, needsReview: true, productUnavailable: false };
  const fetcher = vi.fn(async (_url: string, init?: RequestInit) => init?.method === "PATCH" ? { ok: true } : { ok: true, json: async () => ({ items: [item], subtotal: 60 }) });
  vi.stubGlobal("fetch", fetcher); render(<CartPage />);
  expect(await screen.findByText(/O preço precisa ser revisado/)).toBeTruthy();
  expect(screen.queryByText("Continuar para endereço")).toBeNull();
  fireEvent.click(screen.getByRole("button", { name: "Confirmar preço" }));
  await waitFor(() => expect(fetcher).toHaveBeenCalledWith("/api/v1/cart/items/item", expect.objectContaining({ method: "PATCH", body: JSON.stringify({ quantity: 2, reviewedUnitPrice: 30 }) })));
});
it("clears stale data when the session expires during an update", async () => {
  const fetcher = vi.fn(async (_url: string, init?: RequestInit) => init?.method === "PATCH" ? { ok: false, status: 401 } : { ok: true, json: async () => ({ items: [{ id: "item", name: "Peça", slug: "peca", quantity: 1, price: 10, needsReview: false, productUnavailable: false }], subtotal: 10 }) });
  vi.stubGlobal("fetch", fetcher); render(<CartPage />);
  fireEvent.change(await screen.findByLabelText("Quantidade"), { target: { value: "2" } });
  expect((await screen.findByRole("alert")).textContent).toMatch(/sessão expirou/i);
  expect(screen.queryByText("Peça")).toBeNull();
});

it("mantém peça sem preço no carrinho para consulta e bloqueia frete e finalização", async () => {
  const item = { id: "item", productId: "p", name: "Peça sob consulta", slug: "peca", quantity: 1, price: null, needsReview: true, productUnavailable: false, isConsultation: true };
  const fetcher = vi.fn(async (_url: string, init?: RequestInit) => init?.method === "PATCH" ? { ok: true } : { ok: true, json: async () => ({ items: [item], subtotal: 0 }) });
  vi.stubGlobal("fetch", fetcher); render(<CartPage />);
  expect(await screen.findByText("Preço sob consulta")).toBeTruthy();
  expect(screen.getByText("Total sob consulta")).toBeTruthy();
  expect(screen.queryByText(/R\$\s*0,00/)).toBeNull();
  expect((screen.getByRole("button", { name: "Calcular frete" }) as HTMLButtonElement).disabled).toBe(true);
  expect(screen.queryByText("Continuar para endereço")).toBeNull();
  fireEvent.change(screen.getByLabelText("Quantidade"), { target: { value: "2" } });
  await waitFor(() => expect(fetcher).toHaveBeenCalledWith("/api/v1/cart/items/item", expect.objectContaining({ method: "PATCH", body: JSON.stringify({ quantity: 2 }) })));
});
