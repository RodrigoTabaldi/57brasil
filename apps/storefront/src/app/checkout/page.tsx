"use client";

import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { formatPrice } from "@/lib/catalog";

type Cart = { items: { productId: string; name: string; quantity: number; price: number | null; needsReview: boolean }[]; subtotal: number };
type User = { id: string; fullName: string; email: string; phoneNumber: string };
type Address = { cep: string; street: string; number: string; complement: string; neighborhood: string; city: string; state: string };
type Option = { serviceId: string; name: string; price: number; deliveryDays: number };
type Pending = { userId: string; key: string; address: Address; shippingServiceId: string; reviewedShippingPrice: number; reviewedItems: { productId: string; quantity: number; unitPrice: number }[] };
const storageKey = (userId: string) => `brasil57.pending-order.v1.${userId}`;
const states = new Set("AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO".split(" "));

export default function CheckoutPage() {
  const [cart, setCart] = useState<Cart | null>(null);
  const [user, setUser] = useState<User | null>(null);
  const [enabled, setEnabled] = useState(false);
  const [address, setAddress] = useState<Address | null>(null);
  const [editing, setEditing] = useState(true);
  const [options, setOptions] = useState<Option[]>([]);
  const [service, setService] = useState("");
  const [pending, setPending] = useState<Pending | null>(null);
  const [orderId, setOrderId] = useState("");
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const locked = useRef(false);
  const authVersion = useRef(0);

  useEffect(() => {
    let controller = new AbortController();
    async function load(signal: AbortSignal) {
      setLoading(true); setError(""); setUser(null); setCart(null); setPending(null); setOrderId(""); setAddress(null); setEditing(true); setEnabled(false);
      try {
        const [profile, basket, status] = await Promise.all(["/api/v1/account/me", "/api/v1/cart", "/api/v1/orders/preparation"].map(url => fetch(url, { cache: "no-store", signal })));
        if (!profile.ok || !basket.ok || !status.ok) throw new Error();
        const [account, basketData, statusData] = await Promise.all([profile.json() as Promise<User>, basket.json() as Promise<Cart>, status.json() as Promise<{ enabled: boolean }>]);
        if (signal.aborted) return;
        setUser(account); setCart(basketData); setEnabled(statusData.enabled);
        const saved = localStorage.getItem(storageKey(account.id));
        if (saved) {
          try { const operation = JSON.parse(saved) as Pending; if (operation.userId === account.id && operation.key && operation.address && operation.shippingServiceId && typeof operation.reviewedShippingPrice === "number" && Array.isArray(operation.reviewedItems)) setPending(operation); }
          catch { localStorage.removeItem(storageKey(account.id)); }
        }
      } catch { if (!signal.aborted) setError("Não foi possível carregar o checkout. Entre na sua conta e tente novamente."); }
      finally { if (!signal.aborted) setLoading(false); }
    }
    const refresh = () => { authVersion.current++; controller.abort(); controller = new AbortController(); void load(controller.signal); };
    void load(controller.signal); window.addEventListener("auth-updated", refresh);
    return () => { controller.abort(); window.removeEventListener("auth-updated", refresh); };
  }, []);

  async function quote(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (locked.current) return;
    const version = authVersion.current;
    const data = new FormData(event.currentTarget);
    const value = (key: string) => String(data.get(key) ?? "").trim();
    const next: Address = { cep: value("cep").replace(/\D/g, ""), street: value("street"), number: value("number"), complement: value("complement"), neighborhood: value("neighborhood"), city: value("city"), state: value("state").toUpperCase() };
    if (!/^\d{8}$/.test(next.cep) || !next.street || !next.number || !next.neighborhood || !next.city || !states.has(next.state)) { setError("Confira o CEP, os campos obrigatórios e a UF."); return; }
    locked.current = true; setBusy(true); setError("");
    try {
      const response = await fetch("/api/v1/checkout/quote", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ cep: next.cep }) });
      if (!response.ok) throw new Error();
      const result = await response.json() as Option[];
      if (version === authVersion.current) { setOptions(result); setService(""); setAddress(next); setEditing(false); }
    } catch { if (version === authVersion.current) setError("Não foi possível obter o frete. Confira o endereço e tente novamente."); }
    finally { locked.current = false; setBusy(false); }
  }

  async function create(operation: Pending) {
    if (locked.current) return;
    const version = authVersion.current;
    locked.current = true; setBusy(true); setError("");
    try {
      // Persist before sending: a lost response must be retried with the same key and body.
      localStorage.setItem(storageKey(operation.userId), JSON.stringify(operation)); setPending(operation);
      const response = await fetch("/api/v1/orders", { method: "POST", headers: { "Content-Type": "application/json", "Idempotency-Key": operation.key }, body: JSON.stringify({ accountId: operation.userId, address: operation.address, shippingServiceId: operation.shippingServiceId, reviewedShippingPrice: operation.reviewedShippingPrice, reviewedItems: operation.reviewedItems }) });
      if (version !== authVersion.current) return;
      if (response.status === 409 || response.status === 400) {
        localStorage.removeItem(storageKey(operation.userId)); setPending(null);
        setError("O carrinho ou a opção de entrega mudou. Revise os dados e tente novamente."); return;
      }
      if (!response.ok) throw new Error();
      const result = await response.json() as { id: string };
      if (version !== authVersion.current) return;
      if (!result.id) throw new Error();
      localStorage.removeItem(storageKey(operation.userId)); setPending(null); setOrderId(result.id);
    } catch { if (version === authVersion.current) setError("Não foi possível confirmar o resultado. Retome a tentativa com a mesma chave antes de iniciar outra."); }
    finally { locked.current = false; setBusy(false); }
  }

  const review = cart?.items.some(item => item.needsReview || item.price === null) ?? false;
  return <main id="main-content" className="container empty-page">
    <h1>Preparação do pedido</h1>
    {error && <p role="alert">{error}</p>}
    {loading && <p>Carregando…</p>}
    {orderId ? <section aria-live="polite"><h2>Pedido preparado</h2><p>Identificador: {orderId}</p><p>Nenhuma cobrança foi realizada. A finalização comercial permanece indisponível.</p><Link href="/pedidos">Consultar meus pedidos</Link></section> :
      !loading && user && cart && <>
        {!enabled ? <p>A preparação de pedidos ainda não está disponível. Nenhum pedido será criado ou cobrado.</p> : pending ? <section><h2>Retomar tentativa</h2><p>Existe uma tentativa cujo resultado ainda precisa ser confirmado. Retome-a para evitar duplicidade.</p><button type="button" disabled={busy} onClick={() => void create(pending)}>{busy ? "Consultando…" : "Retomar tentativa"}</button></section> : <>
          <p>Ambiente de teste. Nenhuma cobrança será realizada.</p>
          {cart.items.length === 0 ? <p>Seu carrinho está vazio. <Link href="/produtos">Ver produtos</Link></p> : review ? <p role="alert">Revise os produtos e preços no carrinho antes de continuar.</p> : <>
            <h2>Itens</h2><ul>{cart.items.map(item => <li key={item.productId}>{item.quantity} × {item.name} — {formatPrice(item.price!) } por unidade</li>)}</ul>
            <p>Subtotal dos itens: {formatPrice(cart.subtotal)}. Não é o preço final comercial.</p>
            <p>Cliente: {user.fullName} · {user.email} · {user.phoneNumber}</p>
            {address && !editing ? <section><h2>Revisão do endereço e entrega</h2><p>{address.street}, {address.number}{address.complement && `, ${address.complement}`} — {address.neighborhood}, {address.city}/{address.state}, CEP {address.cep}</p>
              {options.length ? <fieldset><legend>Escolha uma opção de entrega</legend>{options.map(option => <label key={option.serviceId}><input type="radio" name="shipping" value={option.serviceId} checked={service === option.serviceId} onChange={() => setService(option.serviceId)} /> {option.name}: {formatPrice(option.price)} · {option.deliveryDays} dias úteis</label>)}</fieldset> : <p>Nenhuma opção de entrega disponível para este CEP.</p>}
              <button type="button" disabled={busy} onClick={() => setEditing(true)}>Alterar endereço</button>{" "}<button type="button" disabled={busy || !service} onClick={() => { const selected = options.find(option => option.serviceId === service); if (selected) void create({ userId: user.id, key: crypto.randomUUID(), address, shippingServiceId: service, reviewedShippingPrice: selected.price, reviewedItems: cart.items.map(item => ({ productId: item.productId, quantity: item.quantity, unitPrice: item.price! })) }); }}>{busy ? "Preparando…" : "Preparar pedido de teste"}</button>
              <p>O valor de entrega é uma cotação; a compra não será concluída.</p>
            </section> : <form onSubmit={event => void quote(event)}><h2>Endereço de entrega</h2>
              <p><label htmlFor="cep">CEP</label> <input id="cep" name="cep" defaultValue={address?.cep} autoComplete="postal-code" inputMode="numeric" maxLength={9} required /></p>
              <p><label htmlFor="street">Rua ou avenida</label> <input id="street" name="street" defaultValue={address?.street} autoComplete="address-line1" maxLength={200} required /></p>
              <p><label htmlFor="number">Número</label> <input id="number" name="number" defaultValue={address?.number} maxLength={30} required /></p>
              <p><label htmlFor="complement">Complemento (opcional)</label> <input id="complement" name="complement" defaultValue={address?.complement} autoComplete="address-line2" maxLength={100} /></p>
              <p><label htmlFor="neighborhood">Bairro</label> <input id="neighborhood" name="neighborhood" defaultValue={address?.neighborhood} maxLength={100} required /></p>
              <p><label htmlFor="city">Cidade</label> <input id="city" name="city" defaultValue={address?.city} autoComplete="address-level2" maxLength={100} required /></p>
              <p><label htmlFor="state">UF</label> <input id="state" name="state" defaultValue={address?.state} autoComplete="address-level1" maxLength={2} pattern="[A-Za-z]{2}" required /></p>
              <button type="submit" disabled={busy}>{busy ? "Consultando…" : "Revisar entrega"}</button>
            </form>}
          </>}
        </>}
        <p><Link href="/pedidos">Meus pedidos</Link></p>
      </>}
    <p><Link href="/carrinho">Voltar ao carrinho</Link></p>
  </main>;
}
