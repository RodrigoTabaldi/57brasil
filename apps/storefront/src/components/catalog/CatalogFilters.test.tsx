// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, expect, it } from "vitest";
import { CatalogFilters } from "./CatalogFilters";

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
  expect(screen.getByRole("link", { name: "Carro" }).getAttribute("href")).toBe("/?q=cabo&categoria=ignicao&marca=bosch&tipo=carro#catalogo");
});

it("disables the brand filter when no real brands are registered", () => {
  render(<CatalogFilters facets={{ categories: facets.categories, brands: [] }} count={30} />);
  expect(screen.getByRole("combobox", { name: "Marca da peça" }).hasAttribute("disabled")).toBe(true);
});

it("restores the four original search tabs without claiming unverified vehicle fitment", () => {
  render(<CatalogFilters facets={facets} vehicleType="moto" count={0} />);
  expect(screen.getByRole("link", { name: "Carro" }).getAttribute("href")).toBe("/?tipo=carro#catalogo");
  expect(screen.getByRole("link", { name: "Moto" }).getAttribute("aria-current")).toBe("page");
  expect(screen.getByRole("link", { name: "Caminhão" }).getAttribute("href")).toBe("/?tipo=caminhao#catalogo");
  expect(screen.getByRole("link", { name: /selecione marca, modelo e ano/i }).getAttribute("href")).toBe("/veiculo");
  expect(screen.getByRole("heading", { name: "Peças em destaque" })).toBeTruthy();
  expect(screen.getByRole("link", { name: /Freios/ }).getAttribute("href")).toBe("/?categoria=freios&tipo=moto#catalogo");
  expect(screen.getByRole("link", { name: "Todas as peças" }).getAttribute("href")).toBe("/?tipo=moto#catalogo");
});

it("only offers automaker brand filters for the illustrative catalog", () => {
  const makes = [
    { slug: "chevrolet", name: "Chevrolet", count: 134 },
    { slug: "volkswagen", name: "Volkswagen", count: 168 },
  ];
  render(<CatalogFilters facets={facets} makes={makes} catalogItems count={5} />);
  expect(screen.getByRole("heading", { name: "Peças mais procuradas" })).toBeTruthy();
  expect(screen.getByRole("link", { name: /Lanterna e iluminação/ }).getAttribute("href")).toBe("/?categoria=iluminacao#catalogo");
  expect(screen.getByRole("link", { name: /Freios/ }).getAttribute("href")).toBe("/?categoria=freios#catalogo");
  expect(screen.getByRole("heading", { name: "Marcas em destaque" })).toBeTruthy();
  expect(screen.getByRole("link", { name: /Chevrolet/ }).getAttribute("href")).toBe("/?montadora=chevrolet#catalogo");
  expect(screen.getByRole("searchbox", { name: "Nome ou código" })).toBeTruthy();
  expect(screen.getByRole("link", { name: "Moto" }).getAttribute("href")).toBe("/?tipo=moto#catalogo");
  expect(screen.getByRole("combobox", { name: "Tipo de peça" }).getAttribute("name")).toBe("categoria");
  expect(screen.getByRole("combobox", { name: "Marca" }).getAttribute("name")).toBe("montadora");
  expect(screen.queryByRole("combobox", { name: "Marca da peça" })).toBeNull();
});
