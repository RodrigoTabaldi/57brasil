// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { PrivacyNotice } from "./PrivacyNotice";

beforeEach(() => {
  localStorage.clear();
  HTMLDialogElement.prototype.showModal = function () { this.setAttribute("open", ""); };
  HTMLDialogElement.prototype.close = function () { this.removeAttribute("open"); };
});

afterEach(() => { cleanup(); vi.restoreAllMocks(); });

it("pede ciência na primeira visita e lembra a confirmação", () => {
  const view = render(<PrivacyNotice />);
  expect(screen.getByRole("dialog").hasAttribute("open")).toBe(true);
  expect(screen.getByRole("link", { name: /aviso de privacidade/i }).getAttribute("href")).toBe("/privacidade");
  fireEvent.click(screen.getByRole("button", { name: "Li e estou ciente" }));
  expect(localStorage.getItem("57brasil-privacy-notice-v3")).toBe("acknowledged");
  view.unmount();
  render(<PrivacyNotice />);
  expect(screen.queryByRole("dialog")).toBeNull();
  fireEvent.click(screen.getByRole("button", { name: "Privacidade" }));
  expect(screen.getByRole("dialog").hasAttribute("open")).toBe(true);
});
