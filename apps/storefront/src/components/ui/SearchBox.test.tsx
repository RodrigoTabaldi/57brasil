// @vitest-environment jsdom
import { afterEach, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { SearchBox } from "./SearchBox";

vi.mock("next/navigation", () => ({ useRouter: () => ({ push: vi.fn() }) }));
afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

it("clears old suggestions immediately when the query changes", async () => {
  vi.stubGlobal("fetch", vi.fn(async () => ({ ok: true, json: async () => ({ items: [{ id: "1", name: "Filtro antigo", slug: "filtro", group: "Motor" }] }) })));
  render(<SearchBox />);
  const input = screen.getByRole("combobox");
  fireEvent.change(input, { target: { value: "filtro" } });
  await waitFor(() => expect(screen.getByText("Filtro antigo")).toBeTruthy());
  fireEvent.keyDown(input, { key: "ArrowDown" });
  fireEvent.change(input, { target: { value: "vela" } });
  expect(screen.queryByText("Filtro antigo")).toBeNull();
  expect(input.getAttribute("aria-activedescendant")).toBeNull();
});
