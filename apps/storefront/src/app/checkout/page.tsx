"use client";

import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { Addresses, type CustomerAddress } from "@/components/account/Addresses";
import { formatPrice } from "@/lib/catalog";

type Cart = { items: { productId: string; name: string; quantity: number; price: number | null; needsReview: boolean; productUnavailable?: boolean }[]; subtotal: number };
type User = { id: string; fullName: string; email: string; phoneNumber: string };
type Address = { cep: string; street: string; number: string; complement: string; neighborhood: string; city: string; state: string };
type Option = { serviceId: string; name: string; price: number; deliveryDays: number };
type Pending = { userId: string; key: string; address: Address; shippingServiceId: string; reviewedShippingPrice: number; reviewedItems: { productId: string; quantity: number; unitPrice: number }[] };
const storageKey = (userId: string) => `brasil57.pending-order.v1.${userId}`;
const quoteLifetime = 15 * 60 * 1000;

export default function CheckoutPage() {
  const [cart, setCart] = useState<Cart | null>(null);
  const [user, setUser] = useState<User | null>(null);
  const [enabled, setEnabled] = useState(false);
  const [address, setAddress] = useState<CustomerAddress | null>(null);
  const [step, setStep] = useState<"address" | "shipping" | "review" | "payment">("address");
  const [options, setOptions] = useState<Option[]>([]);
  const [service, setService] = useState("");
  const [expiresAt, setExpiresAt] = useState(0);
  const [expired, setExpired] = useState(false);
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
      setLoading(true); setBusy(false); setError(""); setUser(null); setCart(null); setPending(null); setOrderId(""); setAddress(null); setStep("address"); setEnabled(false); setOptions([]); setService(""); setExpiresAt(0); setExpired(false);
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
    const storageChanged = (event: StorageEvent) => { if (event.key === "brasil57.cart-change" || event.key === "brasil57.address-change") refresh(); };
    void load(controller.signal); window.addEventListener("auth-updated", refresh); window.addEventListener("cart-updated", refresh); window.addEventListener("storage", storageChanged);
    return () => { authVersion.current++; controller.abort(); window.removeEventListener("auth-updated", refresh); window.removeEventListener("cart-updated", refresh); window.removeEventListener("storage", storageChanged); };
  }, []);

  useEffect(() => {
    if (!expiresAt) return;
    const timer = window.setTimeout(() => setExpired(true), Math.max(0, expiresAt - Date.now()));
    return () => window.clearTimeout(timer);
  }, [expiresAt]);

  async function quote(next: CustomerAddress) {
    if (locked.current) return;
    const version = authVersion.current;
    locked.current = true; setBusy(true); setError(""); setAddress(next); setOptions([]); setService(""); setExpiresAt(0); setExpired(false);
    try {
      const response = await fetch("/api/v1/checkout/quote", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ cep: next.cep }) });
      if (!response.ok) throw new Error();
      const result = await response.json() as Option[];
      if (version === authVersion.current) { setOptions(result); setExpiresAt(Date.now() + quoteLifetime); setStep("shipping"); }
    } catch { if (version === authVersion.current) setError("Não foi possível obter o frete. Confira o endereço e tente novamente."); }
    finally { locked.current = false; if (version === authVersion.current) setBusy(false); }
  }

  async function create(operation: Pending) {
    if (locked.current) return;
    const version = authVersion.current;
    locked.current = true; setBusy(true); setError("");
    try {
      localStorage.setItem(storageKey(operation.userId), JSON.stringify(operation)); setPending(operation);
      const response = await fetch("/api/v1/orders", { method: "POST", headers: { "Content-Type": "application/json", "Idempotency-Key": operation.key }, body: JSON.stringify({ accountId: operation.userId, address: operation.address, shippingServiceId: operation.shippingServiceId, reviewedShippingPrice: operation.reviewedShippingPrice, reviewedItems: operation.reviewedItems }) });
      if (version !== authVersion.current) return;
      if (response.status === 409 || response.status === 400) { localStorage.removeItem(storageKey(operation.userId)); setPending(null); setStep("address"); setOptions([]); setService(""); setError("O carrinho ou a opção de entrega mudou. Revise os dados e tente novamente."); return; }
      if (!response.ok) throw new Error();
      const result = await response.json() as { id: string };
      if (version !== authVersion.current) return;
      if (!result.id) throw new Error();
      localStorage.removeItem(storageKey(operation.userId)); setPending(null); setOrderId(result.id);
    } catch { if (version === authVersion.current) setError("Não foi possível confirmar o resultado. Retome a tentativa com a mesma chave antes de iniciar outra."); }
    finally { locked.current = false; if (version === authVersion.current) setBusy(false); }
  }

  const review = cart?.items.some(item => item.needsReview || item.price === null || item.productUnavailable) ?? false;
  const selected = options.find(option => option.serviceId === service);
  const cheapest = options.length ? Math.min(...options.map(option => option.price)) : null;
  const fastest = options.length ? Math.min(...options.map(option => option.deliveryDays)) : null;
  function changeAddress() { setStep("address"); setOptions([]); setService(""); setExpiresAt(0); setExpired(false); setError(""); }

  return <main id="main-content" className="container empty-page checkout-page">
    <h1>Endereço e entrega</h1>
    <p>A finalização da compra ainda não está disponível. Nenhuma cobrança será realizada.</p>
    {error && <p role="alert">{error}</p>}
    {loading && <p>Carregando…</p>}
    {orderId ? <section aria-live="polite"><h2>Pedido de teste preparado</h2><p>Identificador: {orderId}</p><p>Nenhuma cobrança foi realizada.</p><Link href="/pedidos">Consultar meus pedidos</Link></section> :
      !loading && user && cart && <>
        {pending && enabled ? <section><h2>Retomar tentativa</h2><p>Existe uma tentativa cujo resultado ainda precisa ser confirmado. Retome-a para evitar duplicidade.</p><button type="button" disabled={busy} onClick={() => void create(pending)}>{busy ? "Consultando…" : "Retomar tentativa"}</button></section> : <>
          {cart.items.length === 0 ? <p>Seu carrinho está vazio. <Link href="/produtos">Ver produtos</Link></p> : review ? <p role="alert">Revise os produtos e preços no carrinho antes de continuar.</p> : <>
            <ol className="checkout-steps" aria-label="Etapas"><li aria-current={step === "address" ? "step" : undefined}>Endereço</li><li aria-current={step === "shipping" ? "step" : undefined}>Entrega</li><li aria-current={step === "review" ? "step" : undefined}>Revisão</li><li aria-current={step === "payment" ? "step" : undefined}>Pagamento</li></ol>
            {step === "address" && <section><h2>1. Endereço de entrega</h2><p>Selecione um endereço cadastrado ou adicione um novo para consultar o frete.</p><Addresses disabled={busy} onSelect={next => void quote(next)} />{busy && <p role="status">Consultando frete…</p>}</section>}
            {step === "shipping" && address && <section><h2>2. Escolha a entrega</h2><p>{address.recipient} · {address.street}, {address.number}{address.complement && `, ${address.complement}`} — {address.neighborhood}, {address.city}/{address.state}, CEP {address.cep}</p>
              {expired ? <p role="status">A cotação expirou. Consulte novamente.</p> : options.length ? <fieldset><legend>Opções de entrega</legend>{options.map(option => <label key={option.serviceId}><input type="radio" name="shipping" value={option.serviceId} checked={service === option.serviceId} onChange={() => setService(option.serviceId)} /> {option.name}: {formatPrice(option.price)} · {option.deliveryDays} dias úteis{option.price === cheapest && " · Mais econômica"}{option.deliveryDays === fastest && " · Mais rápida"}</label>)}</fieldset> : <p>Nenhuma opção de entrega disponível para este CEP.</p>}
              <button type="button" disabled={busy} onClick={changeAddress}>Alterar endereço</button>{" "}<button type="button" disabled={busy} onClick={() => void quote(address)}>Consultar novamente</button>{" "}<button type="button" disabled={!selected || expired || Date.now() >= expiresAt} onClick={() => setStep("review")}>Revisar entrega</button>
            </section>}
            {step === "review" && address && selected && <section><h2>3. Revisão</h2><ul>{cart.items.map(item => <li key={item.productId}>{item.quantity} × {item.name} — {formatPrice(item.price!)} por unidade</li>)}</ul>
              <p>Destinatário: {address.recipient} · {address.phone}<br />{address.street}, {address.number}{address.complement && `, ${address.complement}`} — {address.neighborhood}, {address.city}/{address.state}, CEP {address.cep}</p>
              <p>Entrega: {selected.name} · {selected.deliveryDays} dias úteis</p><p>Produtos: {formatPrice(cart.subtotal)} · Frete: {formatPrice(selected.price)} · Total estimado: {formatPrice(cart.subtotal + selected.price)}</p>
              <p>Os valores serão conferidos novamente pelo servidor antes de qualquer pedido.</p>
              <button type="button" onClick={() => setStep("shipping")}>Alterar entrega</button>{" "}<button type="button" onClick={changeAddress}>Alterar endereço</button>
              {" "}<button type="button" disabled={busy || expired || Date.now() >= expiresAt} onClick={() => { if (!expired && Date.now() < expiresAt) setStep("payment"); }}>Continuar para pagamento</button>
              {enabled && <><p>Ambiente de teste: o pedido usa nome e telefone da conta como dados do comprador; os dados do destinatário ainda não são registrados separadamente.</p><button type="button" disabled={busy || expired || Date.now() >= expiresAt} onClick={() => { if (!expired && Date.now() < expiresAt) void create({ userId: user.id, key: crypto.randomUUID(), address: { cep: address.cep, street: address.street, number: address.number, complement: address.complement ?? "", neighborhood: address.neighborhood, city: address.city, state: address.state }, shippingServiceId: selected.serviceId, reviewedShippingPrice: selected.price, reviewedItems: cart.items.map(item => ({ productId: item.productId, quantity: item.quantity, unitPrice: item.price! })) }); }}>{busy ? "Preparando…" : "Preparar pedido de teste"}</button></>}
              {expired && <p role="status">A cotação expirou. Volte à entrega e consulte novamente.</p>}
            </section>}
            {step === "payment" && address && selected && <section><h2>4. Pagamento</h2><p>O pagamento ainda não está disponível. Nenhuma cobrança será realizada.</p><p>Total estimado: {formatPrice(cart.subtotal + selected.price)}, incluindo {formatPrice(selected.price)} de frete.</p><button type="button" onClick={() => setStep("review")}>Voltar à revisão</button>{" "}<button type="button" disabled>Finalizar pagamento</button>{expired && <p role="status">A cotação expirou. Volte à entrega e consulte novamente.</p>}</section>}
          </>}
        </>}
        <p><Link href="/pedidos">Meus pedidos</Link></p>
      </>}
    <p><Link href="/carrinho">Voltar ao carrinho</Link></p>
  </main>;
}
