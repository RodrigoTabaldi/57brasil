// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { AddToCart } from "./AddToCart";
const navigation = vi.hoisted(() => ({ push: vi.fn() }));
vi.mock("next/navigation", () => ({ useRouter: () => ({ push: navigation.push }) }));

afterEach(() => { cleanup(); vi.unstubAllGlobals(); navigation.push.mockClear(); });

it("opens authentication for a visitor and adds the pending product once after registration", async () => {
  let authenticated = false;
  const calls: Array<{url:string;body?:{productId:string;quantity:number};key?:string}> = [];
  vi.stubGlobal("fetch", vi.fn(async (input: string, init?: RequestInit) => {
    const url = String(input);
    calls.push({ url, body: init?.body ? JSON.parse(String(init.body)) : undefined, key: new Headers(init?.headers).get("Idempotency-Key") ?? undefined });
    if (url.endsWith("/me")) return { ok: authenticated, status: authenticated ? 200 : 401, json: async () => ({ fullName: "Cliente" }) };
    if (url.endsWith("/register")) { authenticated = true; return { ok: true, status: 200, json: async () => ({ fullName: "Cliente" }) }; }
    if (url.endsWith("/cart/items")) return { ok: true, status: 204 };
    throw new Error(url);
  }));
  render(<AddToCart productId="product-1" />);
  fireEvent.click(screen.getByRole("button", { name: "Adicionar ao carrinho" }));
  await screen.findByRole("dialog");
  expect(calls.filter(call => call.url.endsWith("/cart/items"))).toHaveLength(0);
  fireEvent.click(screen.getByRole("button", { name: "Criar conta" }));
  fireEvent.change(screen.getByLabelText("Nome completo"), { target: { value: "Cliente Teste" } });
  fireEvent.change(screen.getByLabelText("Celular"), { target: { value: "11999999999" } });
  fireEvent.change(screen.getByLabelText("E-mail"), { target: { value: "cliente@example.test" } });
  fireEvent.change(screen.getByLabelText("Senha", { exact: true }), { target: { value: "StrongPassword1!" } });
  fireEvent.change(screen.getByLabelText("Confirmar senha"), { target: { value: "StrongPassword1!" } });
  fireEvent.click(screen.getByRole("button", { name: "Criar conta" }));
  await waitFor(() => expect(calls.filter(call => call.url.endsWith("/cart/items"))).toHaveLength(1));
  const add = calls.find(call => call.url.endsWith("/cart/items"))!;
  expect(add.body).toEqual({ productId: "product-1", quantity: 1 });
  expect(add.key).toMatch(/^[0-9a-f-]{36}$/);
});

it("keeps the selected quantity through login and submits it once", async () => {
  let authenticated = false;
  const posted: number[] = [];
  vi.stubGlobal("fetch", vi.fn(async (input: string, init?: RequestInit) => {
    const url = String(input);
    if (url.endsWith("/me")) return { ok: authenticated, status: authenticated ? 200 : 401 };
    if (url.endsWith("/login")) { authenticated = true; return { ok: true, status: 200 }; }
    if (url.endsWith("/cart/items")) { posted.push(JSON.parse(String(init?.body)).quantity); return { ok: true, status: 204 }; }
    throw new Error(url);
  }));
  render(<AddToCart productId="product-3" price={10} />);
  fireEvent.change(screen.getByLabelText("Quantidade"), { target: { value: "3" } });
  expect(screen.getByText(/30,00/)).toBeTruthy();
  fireEvent.click(screen.getByRole("button", { name: "Adicionar ao carrinho" }));
  await screen.findByRole("dialog");
  fireEvent.change(screen.getByLabelText("E-mail"), { target: { value: "cliente@example.test" } });
  fireEvent.change(screen.getByLabelText("Senha", { exact: true }), { target: { value: "password" } });
  fireEvent.click(screen.getByRole("button", { name: /^Entrar$/ }));
  await waitFor(() => expect(posted).toEqual([3]));
});

it("cancels authentication without adding the product", async () => {
  const fetchMock = vi.fn(async () => ({ ok: false, status: 401 }));
  vi.stubGlobal("fetch", fetchMock);
  render(<AddToCart productId="product-2" />);
  fireEvent.click(screen.getByRole("button", { name: "Adicionar ao carrinho" }));
  await screen.findByRole("dialog");
  fireEvent.click(screen.getByRole("button", { name: "Fechar" }));
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(fetchMock).toHaveBeenCalledTimes(1);
});

it("adds one published product from the catalog without starting checkout", async () => {
  const fetchMock = vi.fn(async (input: string) => String(input).endsWith("/me") ? { ok: true, status: 200, json: async () => ({ fullName: "Cliente" }) } : { ok: true, status: 204 });
  vi.stubGlobal("fetch", fetchMock);
  render(<AddToCart productId="published-product" cartOnly />);
  fireEvent.click(screen.getByRole("button", { name: "Adicionar ao carrinho" }));
  await screen.findByText("Produto adicionado ao carrinho.");
  expect(fetchMock).toHaveBeenCalledWith("/api/v1/cart/items", expect.objectContaining({ method: "POST", body: JSON.stringify({ productId: "published-product", quantity: 1 }) }));
  expect(screen.queryByRole("button", { name: "COMPRAR" })).toBeNull();
});

it("ao comprar adiciona o item antes de abrir endereço e entrega", async () => {
  const fetchMock = vi.fn(async (input: string) => String(input).endsWith("/me") ? { ok: true, status: 200, json: async () => ({ fullName: "Cliente" }) } : { ok: true, status: 204 });
  vi.stubGlobal("fetch", fetchMock);
  render(<AddToCart productId="product-5" price={10} slug="peca" />);
  fireEvent.click(screen.getByRole("button", { name: "COMPRAR" }));
  await waitFor(() => expect(navigation.push).toHaveBeenCalledWith("/checkout"));
  expect(fetchMock).toHaveBeenCalledWith("/api/v1/cart/items", expect.objectContaining({ method: "POST", body: JSON.stringify({ productId: "product-5", quantity: 1 }) }));
});

it.each(["CEP", "quantidade"])("descarta cotação pendente quando %s muda", async changed => {
  let resolveResponse!: (value: { ok: boolean; json: () => Promise<unknown> }) => void;
  vi.stubGlobal("fetch", vi.fn(() => new Promise(resolve => { resolveResponse = resolve; })));
  render(<AddToCart productId="product-4" slug="peca" />);
  fireEvent.change(screen.getByLabelText("Calcule o frete e prazo de entrega"), { target: { value: "01001000" } });
  fireEvent.click(screen.getByRole("button", { name: "Calcular" }));
  if (changed === "CEP") fireEvent.change(screen.getByLabelText("Calcule o frete e prazo de entrega"), { target: { value: "20040002" } });
  else fireEvent.change(screen.getByLabelText("Quantidade"), { target: { value: "2" } });
  await act(async () => resolveResponse({ ok: true, json: async () => [{ serviceId: "1", name: "Entrega antiga", price: 10, deliveryDays: 3 }] }));
  expect(screen.queryByText(/Entrega antiga/)).toBeNull();
  expect(screen.getByRole("button", { name: "Calcular" })).toBeTruthy();
});
