// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, expect, it } from "vitest";
import { PartTypeCard } from "./PartTypeCard";

afterEach(cleanup);

it("renders a clean catalog card with product name and link", () => {
  render(<PartTypeCard item={{ id: "1", name: "Lanterna", slug: "lanterna", group: "Iluminação", groupSlug: "iluminacao", imageUrl: "/products/test.jpg", brand: "Importado" }} />);
  expect(screen.getByRole("link", { name: /Lanterna/ }).getAttribute("href")).toBe("/tipos/lanterna");
  expect(screen.queryByText("Importado")).toBeNull();
  expect(screen.queryByText("Foto de referência")).toBeNull();
  expect(screen.queryByText("Preço e disponibilidade a confirmar")).toBeNull();
});
