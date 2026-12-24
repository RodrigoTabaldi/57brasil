import type { Metadata } from "next";
import "@fontsource-variable/manrope";
import { SiteHeader } from "@/components/layout/SiteHeader";
import { SiteFooter } from "@/components/layout/SiteFooter";
import { BackButton } from "@/components/layout/BackButton";
import { VisitCounter } from "@/components/layout/VisitCounter";
import { PrivacyNotice } from "@/components/layout/PrivacyNotice";
import "./globals.css";
import "../styles/base.css";
import "../styles/layout.css";
import "../styles/home.css";
import "../styles/catalog.css";
import "../styles/forms.css";
import "../styles/auth.css";
import "../styles/demo.css";
import "../styles/explore.css";
import "../styles/store.css";
import "../styles/finish.css";
import "../styles/loading.css";
import "../styles/explore-layout.css";
import "../styles/refresh.css";
import "../styles/product-showcase.css";
import "../styles/part-types.css";
import "../styles/privacy.css";
import "../styles/responsive.css";

export const metadata: Metadata = {
  title: { default: "57 Brasil | Autopeças", template: "%s | 57 Brasil" },
  description: "Encontre autopeças e acessórios no catálogo da 57 Brasil. Consulte a aplicação antes de comprar.",
  applicationName: "57 Brasil Autopeças",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return <html lang="pt-BR"><body><PrivacyNotice/><VisitCounter/><a className="skip-link" href="#main-content">Pular para o conteúdo</a><SiteHeader/><BackButton/>{children}<SiteFooter/></body></html>;
}
