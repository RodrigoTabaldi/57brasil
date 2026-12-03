// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import CheckoutPage from "./page";

const user = { id: "user-1", fullName: "Cliente", email: "cliente@example.test", phoneNumber: "11999999999" };
const cart = { items: [{ productId: "p1", name: "Peça", quantity: 2, price: 20, needsReview: false }], subtotal: 40 };
const ok = (data: unknown) => ({ ok: true, json: async () => data });
afterEach(() => { cleanup(); localStorage.clear(); vi.unstubAllGlobals(); });

function mockFetch(enabled = true, send?: (init?: RequestInit) => unknown) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    if (url.endsWith("/account/me")) return ok(user);
    if (url.endsWith("/cart")) return ok(cart);
    if (url.endsWith("/orders/preparation")) return ok({ enabled });
    if (url.endsWith("/checkout/quote")) return ok([{ serviceId: "delivery", name: "Entrega", price: 5, deliveryDays: 3 }]);
    if (url.endsWith("/orders") && send) return send(init);
    throw new Error(`Unexpected request: ${url}`);
  });
}
async function review() {
  expect(await screen.findByText(/2 × Peça/)).toBeTruthy();
  for (const [label, value] of [["CEP", "01001-000"], ["Rua ou avenida", "Rua A"], ["Número", "12"], ["Bairro", "Centro"], ["Cidade", "São Paulo"], ["UF", "SP"]])
    fireEvent.change(screen.getByLabelText(label), { target: { value } });
  fireEvent.click(screen.getByRole("button", { name: "Revisar entrega" }));
  fireEvent.click(await screen.findByLabelText(/Entrega:/));
}

it("blocks preparation outside the testing environment", async () => {
  const fetcher = mockFetch(false); vi.stubGlobal("fetch", fetcher);
  render(<CheckoutPage />);
  expect(await screen.findByText(/preparação de pedidos ainda não está disponível/)).toBeTruthy();
  expect(screen.queryByRole("button", { name: "Preparar pedido de teste" })).toBeNull();
});

it("reuses the identical request after a lost response and reload", async () => {
  const calls: { key: string | null; body: string }[] = [];
  const fetcher = mockFetch(true, init => {
    calls.push({ key: new Headers(init?.headers).get("Idempotency-Key"), body: String(init?.body) });
    if (calls.length === 1) throw new Error("network");
    return ok({ id: "order-1" });
  });
  vi.stubGlobal("fetch", fetcher);
  const view = render(<CheckoutPage />);
  await review();
  fireEvent.click(screen.getByRole("button", { name: "Preparar pedido de teste" }));
  expect(await screen.findByText(/Não foi possível confirmar o resultado/)).toBeTruthy();
  view.unmount();
  render(<CheckoutPage />);
  fireEvent.click(await screen.findByRole("button", { name: "Retomar tentativa" }));
  expect(await screen.findByText(/Identificador: order-1/)).toBeTruthy();
  expect(calls).toHaveLength(2); expect(calls[1]).toEqual(calls[0]);
  expect(JSON.parse(calls[0].body).reviewedItems).toEqual([{ productId: "p1", quantity: 2, unitPrice: 20 }]);
  expect(localStorage.length).toBe(0);
});

it("preserves address when returning from review", async () => {
  vi.stubGlobal("fetch", mockFetch()); render(<CheckoutPage />);
  await review(); fireEvent.click(screen.getByRole("button", { name: "Alterar endereço" }));
  await waitFor(() => expect((screen.getByLabelText("Rua ou avenida") as HTMLInputElement).value).toBe("Rua A"));
});

it("reloads the checkout when authentication changes", async () => {
  let authenticated = false;
  const fetcher = mockFetch(false);
  vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => authenticated ? fetcher(input, init) : { ok: false, status: 401 }));
  render(<CheckoutPage />);
  expect(await screen.findByText(/Não foi possível carregar o checkout/)).toBeTruthy();
  authenticated = true;
  fireEvent(window, new Event("auth-updated"));
  expect(await screen.findByText(/preparação de pedidos ainda não está disponível/)).toBeTruthy();
  expect(screen.queryByText(/Não foi possível carregar o checkout/)).toBeNull();
});
