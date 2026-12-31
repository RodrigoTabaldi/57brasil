// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { CatalogFilters } from "./CatalogFilters";

vi.mock("next/navigation", () => ({ useRouter: () => ({ push: vi.fn() }) }));

afterEach(cleanup);

const facets = {
  categories: [
    { slug: "freios", name: "Freios", count: 5 },
    { slug: "ignicao", name: "Ignição", count: 3 },
  ],
  brands: [{ slug: "bosch", name: "Bosch", count: 2 }],
};

it("restores real catalog filters and preserves the search when changing category", () => {
  render(<CatalogFilters facets={facets} query="cabo" brand="bosch" category="ignicao" count={1} />);

  expect(screen.getByRole("searchbox", { name: "Nome ou código" }).getAttribute("value")).toBe("cabo");
  expect(screen.getByRole("combobox", { name: "Tipo de peça" }).getAttribute("name")).toBe("categoria");
  expect(screen.getByRole("combobox", { name: "Marca da peça" }).getAttribute("name")).toBe("marca");
  expect(screen.getByRole("link", { name: /Freios/ }).getAttribute("href")).toBe("/?q=cabo&categoria=freios&marca=bosch#catalogo");
  expect(screen.getByRole("link", { name: /Ignição/ }).getAttribute("aria-current")).toBe("page");
});

it("disables the brand filter when no real brands are registered", () => {
  render(<CatalogFilters facets={{ categories: facets.categories, brands: [] }} count={30} />);
  expect(screen.getByRole("combobox", { name: "Marca da peça" }).hasAttribute("disabled")).toBe(true);
});

it("only offers automaker brand filters for the illustrative catalog", () => {
  const makes = [
    { slug: "chevrolet", name: "Chevrolet", count: 134 },
    { slug: "volkswagen", name: "Volkswagen", count: 168 },
  ];
  render(<CatalogFilters facets={facets} makes={makes} catalogItems count={5} />);
  expect(screen.queryByRole("heading", { name: "O que você procura?" })).toBeNull();
  expect(screen.queryByRole("navigation", { name: "Filtrar produtos por montadora" })).toBeNull();
  expect(screen.getByRole("searchbox", { name: "Nome ou código" })).toBeTruthy();
  expect(screen.getByRole("combobox", { name: "Tipo de peça" }).getAttribute("name")).toBe("categoria");
  expect(screen.getByRole("combobox", { name: "Montadora" }).getAttribute("name")).toBe("montadora");
  expect(screen.getByRole("combobox", { name: "Marca da peça" }).getAttribute("name")).toBe("marca");
});

it("keeps the selected part brand and automaker in the form", () => {
  render(<CatalogFilters facets={facets} catalogItems brand="bosch" make="fiat" query="cabo" makes={[{ slug: "fiat", name: "Fiat", count: 3 }]} />);
  expect(screen.getByRole("combobox", { name: "Montadora" })).toHaveProperty("value", "fiat");
  expect(screen.getByRole("combobox", { name: "Marca da peça" })).toHaveProperty("value", "bosch");
});
