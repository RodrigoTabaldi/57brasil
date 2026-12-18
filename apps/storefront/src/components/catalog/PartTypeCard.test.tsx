// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, expect, it } from "vitest";
import { PartTypeCard } from "./PartTypeCard";

afterEach(cleanup);

it("shows the registered part brand and identifies a reference photo", () => {
  render(<PartTypeCard item={{ id: "1", name: "Lanterna", slug: "lanterna", group: "Iluminação", groupSlug: "iluminacao", imageUrl: "/products/test.jpg", brand: "Arteb" }} />);
  expect(screen.getByText("Arteb")).toBeTruthy();
  expect(screen.getByText("Foto de referência")).toBeTruthy();
});
