// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import AccountPage from "./page";
afterEach(() => { cleanup(); vi.unstubAllGlobals(); });
it("informa falha de rede ao carregar a conta", async () => {
  vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("network")));
  render(<AccountPage />);
  expect(await screen.findByText(/Não foi possível conectar/)).toBeTruthy();
});
it("solicita novo login quando a sessão expira ao salvar", async () => {
  vi.stubGlobal("fetch", vi.fn().mockResolvedValueOnce({ok: true, json: async () => ({fullName: "Cliente", email: "cliente@example.test", phoneNumber: "11999999999", cpf: null})}).mockResolvedValueOnce({ok: false, status: 401}));
  render(<AccountPage />);
  fireEvent.click(await screen.findByRole("button", {name: "Salvar dados"}));
  expect(await screen.findByText(/Sua sessão expirou/)).toBeTruthy();
  expect(screen.getByRole("button", {name: "Entrar ou criar conta"})).toBeTruthy();
});
