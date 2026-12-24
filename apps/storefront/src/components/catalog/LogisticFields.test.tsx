// @vitest-environment jsdom
import { afterEach, expect, it } from "vitest";
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { LogisticFields } from "./LogisticFields";

afterEach(cleanup);
it("preenche as medidas estimadas e permite ajuste individual", () => {
  render(<LogisticFields />);
  fireEvent.change(screen.getByLabelText("Preencher com estimativa"), { target: { value: "M" } });
  expect((screen.getByLabelText("Comprimento (cm)") as HTMLInputElement).value).toBe("40");
  expect((screen.getByLabelText("Peso (kg)") as HTMLInputElement).value).toBe("4");
  fireEvent.change(screen.getByLabelText("Peso (kg)"), { target: { value: "6" } });
  expect((screen.getByLabelText("Preencher com estimativa") as HTMLSelectElement).value).toBe("");
  expect((screen.getByLabelText("Peso (kg)") as HTMLInputElement).value).toBe("6");
});
