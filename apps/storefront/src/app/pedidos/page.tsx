"use client";

import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { formatPrice } from "@/lib/catalog";

type Summary = { id: string; status: string | number; createdAt: string; itemsTotal: number };
type Detail = Summary & { buyerName: string; buyerEmail: string; buyerPhone: string; shippingCep: string; shippingStreet: string; shippingNumber: string; shippingComplement: string | null; shippingNeighborhood: string; shippingCity: string; shippingState: string; shippingServiceName: string; shippingTotal: number; items: { sku: string; name: string; quantity: number; unitPrice: number }[] };

export default function OrdersPage() {
  const [orders, setOrders] = useState<Summary[] | null>(null);
  const [detail, setDetail] = useState<Detail | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [page, setPage] = useState(1);
  const authVersion = useRef(0);
  useEffect(() => {
    let controller = new AbortController();
    const load = (signal: AbortSignal) => { setOrders(null); setDetail(null); setError("");
    fetch(`/api/v1/orders?page=${page}`, { cache: "no-store", signal }).then(async response => {
      if (!response.ok) throw new Error();
      const data = await response.json() as Summary[]; if (!signal.aborted) setOrders(data);
    }).catch(() => { if (!signal.aborted) setError("Não foi possível carregar seus pedidos. Entre na sua conta e tente novamente."); }); };
    const refresh = () => { authVersion.current++; controller.abort(); controller = new AbortController(); load(controller.signal); };
    load(controller.signal); window.addEventListener("auth-updated", refresh);
    return () => { controller.abort(); window.removeEventListener("auth-updated", refresh); };
  }, [page]);
  async function show(id: string) {
    const version = authVersion.current;
    setBusy(true); setError(""); setDetail(null);
    try {
      const response = await fetch(`/api/v1/orders/${id}`, { cache: "no-store" });
      if (!response.ok) throw new Error();
      const data = await response.json() as Detail; if (version === authVersion.current) setDetail(data);
    } catch { if (version === authVersion.current) setError("Não foi possível carregar o pedido. Tente novamente."); }
    finally { setBusy(false); }
  }
  return <main id="main-content" className="container empty-page"><h1>Meus pedidos</h1>
    {error && <p role="alert">{error}</p>}
    {!orders && !error && <p>Carregando…</p>}
    {orders && (orders.length === 0 ? <p>Nenhum pedido nesta página.</p> : <ul>{orders.map(order => <li key={order.id}><p>Pedido {order.id} · {new Intl.DateTimeFormat("pt-BR").format(new Date(order.createdAt))} · Subtotal dos itens: {formatPrice(order.itemsTotal)}</p><button type="button" disabled={busy} onClick={() => void show(order.id)}>Ver detalhes</button></li>)}</ul>)}
    {orders && <p><button type="button" disabled={page === 1} onClick={() => { setOrders(null); setDetail(null); setPage(page - 1); }}>Página anterior</button>{" "}<span>Página {page}</span>{" "}<button type="button" disabled={orders.length < 25} onClick={() => { setOrders(null); setDetail(null); setPage(page + 1); }}>Próxima página</button></p>}
    {busy && <p role="status">Carregando pedido…</p>}
    {detail && <section aria-live="polite"><h2>Pedido {detail.id}</h2><p>Estado: {detail.status === "AwaitingPayment" || detail.status === 0 ? "Pendente" : detail.status === "Paid" || detail.status === 1 ? "Pago" : "Cancelado"}</p>
      <p>{detail.buyerName} · {detail.buyerEmail} · {detail.buyerPhone}</p>
      <p>{detail.shippingStreet}, {detail.shippingNumber}{detail.shippingComplement && `, ${detail.shippingComplement}`} — {detail.shippingNeighborhood}, {detail.shippingCity}/{detail.shippingState}, CEP {detail.shippingCep}</p>
      <ul>{detail.items.map(item => <li key={item.sku}>{item.quantity} × {item.name} ({item.sku}) — {formatPrice(item.unitPrice)} por unidade</li>)}</ul>
      <p>Subtotal dos itens: {formatPrice(detail.itemsTotal)}</p><p>Entrega cotada: {detail.shippingServiceName} — {formatPrice(detail.shippingTotal)}</p><p>A finalização comercial e o pagamento ainda não estão disponíveis.</p>
    </section>}
    <p><Link href="/conta">Minha conta</Link> · <Link href="/carrinho">Carrinho</Link></p>
  </main>;
}
