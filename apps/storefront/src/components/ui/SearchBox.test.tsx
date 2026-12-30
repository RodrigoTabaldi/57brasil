// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { SearchBox } from "./SearchBox";

vi.mock("next/navigation", () => ({ useRouter: () => ({ push: vi.fn() }) }));
afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

it("clears old suggestions immediately when the query changes", async () => {
  const fetchMock = vi.fn(async () => ({ ok: true, json: async () => ({ items: [{ id: "1", name: "Filtro antigo", slug: "filtro", group: "Motor" }] }) }));
  vi.stubGlobal("fetch", fetchMock);
  render(<SearchBox />);
  const input = screen.getByRole("combobox");
  fireEvent.change(input, { target: { value: "filtro" } });
  await waitFor(() => expect(screen.getByText("Filtro antigo")).toBeTruthy());
  expect(fetchMock).toHaveBeenCalledWith("/api/v1/catalog-items?q=filtro", expect.objectContaining({ signal: expect.any(AbortSignal) }));
  fireEvent.keyDown(input, { key: "ArrowDown" });
  fireEvent.change(input, { target: { value: "vela" } });
  expect(screen.queryByText("Filtro antigo")).toBeNull();
  expect(input.getAttribute("aria-activedescendant")).toBeNull();
});
