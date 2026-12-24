// @vitest-environment jsdom
import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { PrivacyNotice } from "./PrivacyNotice";
import { StrictMode } from "react";

beforeEach(() => {
  localStorage.clear();
  HTMLDialogElement.prototype.showModal = function () { this.setAttribute("open", ""); };
  HTMLDialogElement.prototype.close = function () { this.removeAttribute("open"); };
});

afterEach(() => { cleanup(); vi.restoreAllMocks(); });

it("pede ciência em cada carregamento e permite reabrir o aviso", () => {
  const view = render(<PrivacyNotice />);
  expect(screen.getByRole("dialog").hasAttribute("open")).toBe(true);
  expect(screen.getByRole("link", { name: /aviso de privacidade/i }).getAttribute("href")).toBe("/privacidade");
  fireEvent.click(screen.getByRole("button", { name: "Li e estou ciente" }));
  expect(screen.queryByRole("dialog")).toBeNull();
  fireEvent.click(screen.getByRole("button", { name: "Privacidade" }));
  expect(screen.getByRole("dialog").hasAttribute("open")).toBe(true);
  view.unmount();
  render(<PrivacyNotice />);
  expect(screen.getByRole("dialog").hasAttribute("open")).toBe(true);
});

it("exibe a versão atual mesmo quando uma versão anterior já foi lida", () => {
  localStorage.setItem("57brasil-privacy-notice-v4", "acknowledged");
  render(<PrivacyNotice />);
  expect(screen.getByRole("dialog").hasAttribute("open")).toBe(true);
});

it("abre como modal em Strict Mode", () => {
  const showModal = vi.spyOn(HTMLDialogElement.prototype, "showModal");
  render(<StrictMode><PrivacyNotice /></StrictMode>);
  expect(showModal).toHaveBeenCalled();
  expect(screen.getByRole("dialog").hasAttribute("open")).toBe(true);
  fireEvent.click(screen.getByRole("button", { name: "Li e estou ciente" }));
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(screen.getByRole("button", { name: "Privacidade" })).toBeTruthy();
});
