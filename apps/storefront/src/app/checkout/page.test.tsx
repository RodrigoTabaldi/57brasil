// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import CheckoutPage from "./page";

const user = { id: "user-1", fullName: "Cliente", email: "cliente@example.test", phoneNumber: "11999999999" };
const cart = { items: [{ productId: "p1", name: "Peça", quantity: 2, price: 20, needsReview: false }], subtotal: 40 };
const address = { id: "addr-1", recipient: "Cliente", cpf: null, phone: "11999999999", cep: "01001000", street: "Rua A", number: "12", complement: null, neighborhood: "Centro", city: "São Paulo", state: "SP", isDefault: true };
const ok = (data: unknown) => ({ ok: true, json: async () => data });
afterEach(() => { cleanup(); localStorage.clear(); vi.unstubAllGlobals(); });

function mockFetch(enabled = true, send?: (init?: RequestInit) => unknown) {
  return vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    if (url.endsWith("/account/me")) return ok(user);
    if (url.endsWith("/cart")) return ok(cart);
    if (url.endsWith("/orders/preparation")) return ok({ enabled });
    if (url.endsWith("/account/addresses")) return ok([address]);
    if (url.endsWith("/checkout/quote")) return ok([{ serviceId: "delivery", name: "Entrega", price: 5, deliveryDays: 3 }]);
    if (url.endsWith("/orders") && send) return send(init);
    throw new Error(`Unexpected request: ${url}`);
  });
}
async function review() {
  fireEvent.click(await screen.findByRole("button", { name: "Usar este endereço" }));
  fireEvent.click(await screen.findByLabelText(/Entrega:/));
  fireEvent.click(screen.getByRole("button", { name: "Revisar entrega" }));
}

it("blocks preparation outside the testing environment", async () => {
  const fetcher = mockFetch(false); vi.stubGlobal("fetch", fetcher);
  render(<CheckoutPage />);
  expect(await screen.findByText(/finalização da compra ainda não está disponível/)).toBeTruthy();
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

it("returns to saved addresses when changing the address", async () => {
  vi.stubGlobal("fetch", mockFetch()); render(<CheckoutPage />);
  await review(); fireEvent.click(screen.getByRole("button", { name: "Alterar endereço" }));
  await waitFor(() => expect(screen.getByText(/Rua A, 12/)).toBeTruthy());
});

it("reloads the checkout when authentication changes", async () => {
  let authenticated = false;
  const fetcher = mockFetch(false);
  vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => authenticated ? fetcher(input, init) : { ok: false, status: 401 }));
  render(<CheckoutPage />);
  expect(await screen.findByText(/Não foi possível carregar o checkout/)).toBeTruthy();
  authenticated = true;
  fireEvent(window, new Event("auth-updated"));
  expect(await screen.findByRole("button", { name: "Usar este endereço" })).toBeTruthy();
  expect(screen.queryByText(/Não foi possível carregar o checkout/)).toBeNull();
});

it("revisa endereço, entrega e total sem habilitar compra comercial", async () => {
  const fetcher = mockFetch(false); vi.stubGlobal("fetch", fetcher); render(<CheckoutPage />);
  await review();
  expect(screen.getByText(/Produtos:.*40,00.*Frete:.*5,00.*Total estimado:.*45,00/)).toBeTruthy();
  expect(screen.getByText(/Destinatário: Cliente/)).toBeTruthy();
  expect(screen.queryByRole("button", { name: "Preparar pedido de teste" })).toBeNull();
  expect(fetcher).toHaveBeenCalledWith("/api/v1/checkout/quote", expect.objectContaining({ body: JSON.stringify({ cep: "01001000" }) }));
  expect(fetcher.mock.calls.some(([url]) => String(url).endsWith("/orders"))).toBe(false);
});

it("apresenta falha de cotação e permite nova tentativa", async () => {
  const standard = mockFetch(false);
  vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => String(input).endsWith("/checkout/quote") ? { ok: false } : standard(input, init)));
  render(<CheckoutPage />);
  fireEvent.click(await screen.findByRole("button", { name: "Usar este endereço" }));
  expect(await screen.findByText(/Não foi possível obter o frete/)).toBeTruthy();
  expect(screen.queryByText("3. Revisão")).toBeNull();
  expect(screen.getByRole("button", { name: "Usar este endereço" })).toBeTruthy();
});

it("identifica as modalidades mais econômica e rápida e usa a selecionada no total", async () => {
  const standard = mockFetch(false);
  vi.stubGlobal("fetch", vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => String(input).endsWith("/checkout/quote") ? ok([{ serviceId: "slow", name: "Econômica", price: 5, deliveryDays: 8 }, { serviceId: "fast", name: "Expressa", price: 12, deliveryDays: 2 }]) : standard(input, init)));
  render(<CheckoutPage />);
  fireEvent.click(await screen.findByRole("button", { name: "Usar este endereço" }));
  expect(await screen.findByLabelText(/Econômica:.*Mais econômica/)).toBeTruthy();
  fireEvent.click(screen.getByLabelText(/Expressa:.*Mais rápida/));
  fireEvent.click(screen.getByRole("button", { name: "Revisar entrega" }));
  expect(screen.getByText(/Frete:.*12,00.*Total estimado:.*52,00/)).toBeTruthy();
});

it("invalida a entrega quando o carrinho muda em outra aba", async () => {
  vi.stubGlobal("fetch", mockFetch(false)); render(<CheckoutPage />);
  await review();
  expect(screen.getByText("3. Revisão")).toBeTruthy();
  fireEvent(window, new StorageEvent("storage", { key: "brasil57.cart-change", newValue: "nova-versao" }));
  expect(await screen.findByText("1. Endereço de entrega")).toBeTruthy();
  expect(screen.queryByText("3. Revisão")).toBeNull();
});

it("salva novo endereço antes de consultar o frete", async () => {
  const standard = mockFetch(false);
  const fetcher = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    if (String(input).endsWith("/account/addresses") && init?.method === "POST") return ok(address);
    return standard(input, init);
  });
  vi.stubGlobal("fetch", fetcher); render(<CheckoutPage />);
  fireEvent.click(await screen.findByRole("button", { name: "Adicionar endereço" }));
  for (const [label, value] of [["Nome do destinatário", "Cliente"], ["Telefone", "11999999999"], ["CEP", "01001000"], ["Logradouro", "Rua A"], ["Número", "12"], ["Bairro", "Centro"], ["Cidade", "São Paulo"], ["Estado (UF)", "SP"]]) fireEvent.change(screen.getByLabelText(label), { target: { value } });
  fireEvent.click(screen.getByRole("button", { name: "Salvar endereço" }));
  expect(await screen.findByText("2. Escolha a entrega")).toBeTruthy();
  const saved = fetcher.mock.calls.findIndex(([url, init]) => String(url).endsWith("/account/addresses") && init?.method === "POST");
  const quoted = fetcher.mock.calls.findIndex(([url]) => String(url).endsWith("/checkout/quote"));
  expect(saved).toBeGreaterThanOrEqual(0); expect(quoted).toBeGreaterThan(saved);
  fireEvent.click(screen.getByLabelText(/Entrega:/));
  fireEvent.click(screen.getByRole("button", { name: "Revisar entrega" }));
  fireEvent.click(screen.getByRole("button", { name: "Continuar para pagamento" }));
  expect(screen.getByRole("heading", { name: "4. Pagamento" })).toBeTruthy();
  expect((screen.getByRole("button", { name: "Finalizar pagamento" }) as HTMLButtonElement).disabled).toBe(true);
  expect(fetcher.mock.calls.some(([url]) => String(url).endsWith("/orders"))).toBe(false);
});
