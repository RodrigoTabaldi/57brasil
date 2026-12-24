"use client";

import { Barcode, ShieldCheck } from "lucide-react";
import Link from "next/link";
import { useState } from "react";

type TabId = "mais-informacoes" | "especificacoes" | "contate-nos";

type Props = {
  name: string;
  group: string;
  sku?: string;
  manufacturerCode?: string;
  vehicleMake?: string | null;
  description?: string;
};

const tabs: { id: TabId; label: string }[] = [
  { id: "mais-informacoes", label: "Mais informações" },
  { id: "especificacoes", label: "Especificações" },
  { id: "contate-nos", label: "Contate-nos" },
];

export function PartDetailTabs({ name, group, sku, manufacturerCode, vehicleMake, description }: Props) {
  const [active, setActive] = useState<TabId>("mais-informacoes");

  return <section className="part-detail-tabs" aria-label="Detalhes do produto">
    <div className="part-detail-tablist" role="tablist" aria-label="Detalhes do produto">
      {tabs.map((tab, index) => (
        <button
          key={tab.id}
          id={`tab-${tab.id}`}
          type="button"
          role="tab"
          aria-selected={active === tab.id}
          aria-controls={`panel-${tab.id}`}
          className={active === tab.id ? "part-detail-tab is-active" : "part-detail-tab"}
          tabIndex={active === tab.id ? 0 : -1}
          onKeyDown={event => {
            let next: number;
            switch (event.key) {
              case "ArrowRight": next = (index + 1) % tabs.length; break;
              case "ArrowLeft": next = (index + tabs.length - 1) % tabs.length; break;
              case "Home": next = 0; break;
              case "End": next = tabs.length - 1; break;
              default: return;
            }
            event.preventDefault();
            setActive(tabs[next].id);
            event.currentTarget.parentElement?.querySelectorAll("button")[next]?.focus();
          }}
          onClick={() => setActive(tab.id)}
        >
          {tab.label}
        </button>
      ))}
    </div>

    <div id="panel-mais-informacoes" role="tabpanel" tabIndex={0} aria-labelledby="tab-mais-informacoes" hidden={active !== "mais-informacoes"} className="part-detail-tabpanel">
      <div className="part-detail-overview">
        <div className="part-detail-block">
          <h3 className="part-detail-product-heading">{name}</h3>
          <p>{description || "Consulte nossa equipe para confirmar aplicação, lado, acabamento e disponibilidade antes da compra."}</p>
        </div>
        <div className="part-detail-summary">
          {(sku || manufacturerCode) && <div className="part-detail-block">
            <h3><Barcode aria-hidden="true" size={19} />Códigos de referência</h3>
            {sku && <p>57 Brasil <strong>{sku}</strong></p>}
            {manufacturerCode && <p>Fabricante <strong>{manufacturerCode}</strong></p>}
          </div>}
          <div className="part-detail-block">
            <h3><ShieldCheck aria-hidden="true" size={19} />Garantia</h3>
            <p>Prazo e condições confirmados no atendimento antes da conclusão do pedido.</p>
          </div>
        </div>
      </div>
    </div>

    <div id="panel-especificacoes" role="tabpanel" tabIndex={0} aria-labelledby="tab-especificacoes" hidden={active !== "especificacoes"} className="part-detail-tabpanel">
      <dl className="part-detail-specs">
        <div><dt>Produto</dt><dd>{name}</dd></div>
        <div><dt>Categoria</dt><dd>{group}</dd></div>
        {vehicleMake && <div><dt>Linha / Montadora</dt><dd>{vehicleMake}</dd></div>}
        {sku && <div><dt>SKU</dt><dd>{sku}</dd></div>}
        {manufacturerCode && <div><dt>Código de referência</dt><dd>{manufacturerCode}</dd></div>}
        <div><dt>Unidade</dt><dd>Unidade</dd></div>
      </dl>
    </div>

    <div id="panel-contate-nos" role="tabpanel" tabIndex={0} aria-labelledby="tab-contate-nos" hidden={active !== "contate-nos"} className="part-detail-tabpanel">
      <div className="part-detail-block">
        <h3>Confirme aplicação e disponibilidade</h3>
        <p>Este item faz parte do catálogo de referência da 57 Brasil. Use o botão <strong>Comprar</strong> acima para registrar uma solicitação com seu endereço — nossa equipe confirmará preço, disponibilidade e prazo de envio antes de qualquer cobrança.</p>
        <p><Link className="inline-link" href="/produtos">Voltar ao catálogo completo</Link></p>
      </div>
    </div>
  </section>;
}
