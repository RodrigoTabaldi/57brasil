// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { Addresses } from "./Addresses";

afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

it("preenche o endereço pelo CEP e envia os dados para persistência", async () => {
  const fetchMock = vi.fn(async (url: string, options?: RequestInit) => {
    if (url.startsWith("https://viacep.com.br/")) return { ok: true, json: async () => ({ logradouro: "Praça da Sé", bairro: "Sé", localidade: "São Paulo", uf: "SP" }) };
    if (options?.method === "POST") return { ok: true };
    return { ok: true, json: async () => [] };
  });
  vi.stubGlobal("fetch", fetchMock);
  render(<Addresses />);
  fireEvent.click(screen.getByRole("button", { name: "Adicionar endereço" }));
  fireEvent.change(screen.getByLabelText("Nome do destinatário"), { target: { value: "Cliente Teste" } });
  fireEvent.change(screen.getByLabelText("Telefone"), { target: { value: "11999999999" } });
  fireEvent.change(screen.getByLabelText("CEP"), { target: { value: "01001000" } });
  fireEvent.blur(screen.getByLabelText("CEP"));
  await waitFor(() => expect((screen.getByLabelText("Logradouro") as HTMLInputElement).value).toBe("Praça da Sé"));
  fireEvent.change(screen.getByLabelText("Número"), { target: { value: "1" } });
  fireEvent.click(screen.getByRole("button", { name: "Salvar endereço" }));
  await waitFor(() => expect(fetchMock).toHaveBeenCalledWith("/api/v1/account/addresses", expect.objectContaining({ method: "POST", body: expect.stringContaining("Praça da Sé") })));
});
