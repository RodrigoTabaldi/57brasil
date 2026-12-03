// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { AdminOrders } from "./AdminOrders";
afterEach(() => { cleanup(); vi.unstubAllGlobals(); });
it("mostra os dados históricos e envia busca e filtros", async () => {
 const order = { id:"pedido-1", status:"pending", buyerEmail:"cliente@example.test", buyerAccountId:"conta-1", buyerName:"Nome antigo", buyerPhone:"1234567890", shippingAddress:"Rua antiga", shippingStreet:null, itemsTotal:20, shippingTotal:5, createdAt:"2026-12-01T12:00:00Z", items:[{sku:"SKU",name:"Peça histórica",quantity:2,unitPrice:10}] };
 const fetchMock=vi.fn(async (_input: RequestInfo | URL) => ({ok:true,json:async () => ({items:[order],total:26,page:1,pageSize:25})})); vi.stubGlobal("fetch",fetchMock);
 render(<AdminOrders />); fireEvent.click(await screen.findByText("pedido-1")); expect(screen.getByText(/Nome antigo/)).toBeTruthy(); expect(screen.getByText(/Rua antiga/)).toBeTruthy(); expect(screen.getByText(/Peça histórica/)).toBeTruthy();
 fireEvent.change(screen.getByLabelText("Buscar por ID, conta, nome, e-mail ou telefone"),{target:{value:"Nome antigo"}}); fireEvent.click(screen.getByRole("button",{name:"Buscar"})); await waitFor(() => expect(String(fetchMock.mock.calls.at(-1)?.[0])).toContain("q=Nome+antigo"));
 fireEvent.change(screen.getByLabelText("Situação do pedido"),{target:{value:"paid"}}); await waitFor(() => expect(String(fetchMock.mock.calls.at(-1)?.[0])).toContain("status=paid"));
 fireEvent.click(await screen.findByRole("button",{name:"Próxima"})); await waitFor(() => expect(String(fetchMock.mock.calls.at(-1)?.[0])).toContain("page=2"));
});
it("mostra erro e permite tentar novamente", async () => { vi.stubGlobal("fetch",vi.fn(async () => ({ok:false}))); render(<AdminOrders />); expect(await screen.findByRole("alert")).toBeTruthy(); expect(screen.getByRole("button",{name:"Tentar novamente"})).toBeTruthy(); });

