"use client";
import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { AuthModal } from "@/components/ui/AuthModal";
import { formatPrice } from "@/lib/catalog";

type Item = { id: string; productId: string; name: string; slug: string; quantity: number; price: number | null; needsReview: boolean; productUnavailable: boolean; isConsultation?: boolean };
type Cart = { items: Item[]; subtotal: number };
type ShippingOption = { serviceId: string; name: string; price: number; deliveryDays: number };

export default function CartPage() {
  const [cart, setCart] = useState<Cart | null>(null);
  const [auth, setAuth] = useState(false);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [shipping, setShipping] = useState<ShippingOption[] | null>(null);
  const locked = useRef(false);
  const requestVersion = useRef(0);
  const quoteVersion = useRef(0);

  async function load() {
    const version = ++requestVersion.current;
    try {
      const response = await fetch("/api/v1/cart", { cache: "no-store" });
      if (version !== requestVersion.current) return;
      if (response.status === 401) { setCart(null); setShipping(null); setAuth(true); setError("Sua sessão expirou. Entre novamente para acessar o carrinho."); return; }
      if (!response.ok) throw new Error();
      const data = await response.json() as Cart;
      if (version === requestVersion.current) { setCart(data); setError(""); }
    } catch { if (version === requestVersion.current) setError("Não foi possível carregar o carrinho. Tente novamente."); }
  }
  useEffect(() => { void load(); return () => { requestVersion.current++; }; }, []);

  async function mutate(id: string, method: "PATCH" | "DELETE", body?: object) {
    if (locked.current) return;
    locked.current = true; quoteVersion.current++; setBusy(true); setShipping(null); setError("");
    try {
      const response = await fetch(`/api/v1/cart/items/${id}`, { method, ...(body ? { headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) } : {}) });
      if (response.status === 401) { setCart(null); setAuth(true); setError("Sua sessão expirou. Entre novamente para acessar o carrinho."); return; }
      if (!response.ok) { await load(); setError("O carrinho mudou ou o produto precisa ser revisado. Confira os dados e tente novamente."); return; }
      window.dispatchEvent(new Event("cart-updated"));
      try { localStorage.setItem("brasil57.cart-change", crypto.randomUUID()); } catch { /* A alteração já foi salva no servidor. */ }
      await load();
    } catch { await load(); setError("Não foi possível confirmar a alteração. Confira o carrinho antes de tentar novamente."); }
    finally { locked.current = false; setBusy(false); }
  }
  async function quote(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (locked.current) return;
    const cep = String(new FormData(event.currentTarget).get("cep") ?? "").replace(/\D/g, "");
    if (!/^\d{8}$/.test(cep)) { setError("Informe um CEP com oito dígitos."); return; }
    const version = ++quoteVersion.current;
    locked.current = true; setBusy(true); setShipping(null); setError("");
    try {
      const response = await fetch("/api/v1/checkout/quote", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ cep }) });
      if (response.status === 401) { setCart(null); setAuth(true); setError("Sua sessão expirou. Entre novamente para acessar o carrinho."); return; }
      if (!response.ok) throw new Error();
      const result = await response.json() as ShippingOption[];
      if (version === quoteVersion.current) setShipping(result);
    } catch { if (version === quoteVersion.current) setError("Frete indisponível. Confira os produtos e o CEP e tente novamente."); }
    finally { locked.current = false; setBusy(false); }
  }
  const review = cart?.items.some(item => item.needsReview) ?? false;
  return <main id="main-content" className="container empty-page"><h1>Carrinho</h1>
    {auth && <AuthModal onClose={() => setAuth(false)} onSuccess={async () => { setAuth(false); await load(); }} />}
    {error && <p role="alert">{error}</p>}
    {!cart && !error && <p>Carregando carrinho…</p>}
    {cart && (cart.items.length === 0 ? <p>Seu carrinho está vazio.</p> : <>
      <ul className="cart-list">{cart.items.map(item => <li key={item.id}><div>
        <Link href={item.isConsultation ? `/tipos/${item.slug}` : `/produtos/${item.slug}`}>{item.name}</Link>
        <p>{item.price === null ? "Preço sob consulta" : `${item.quantity} × ${formatPrice(item.price)}`}</p>
        {item.productUnavailable ? <p role="status">Produto indisponível. Remova o item para continuar.</p> : item.isConsultation ? <p role="status">Preço e disponibilidade precisam ser confirmados antes de continuar.</p> : item.needsReview && <p role="status">O preço precisa ser revisado. Confira o valor atual e confirme. <button type="button" disabled={busy} onClick={() => void mutate(item.id, "PATCH", { quantity: item.quantity, reviewedUnitPrice: item.price })}>Confirmar preço</button></p>}
        <label>Quantidade <select value={item.quantity} disabled={busy || item.productUnavailable} onChange={event => void mutate(item.id, "PATCH", { quantity: Number(event.target.value) })}>{Array.from({ length: 99 }, (_, index) => <option value={index + 1} key={index + 1}>{index + 1}</option>)}</select></label>
      </div><button type="button" disabled={busy} onClick={() => { if (window.confirm("Remover este produto do carrinho?")) void mutate(item.id, "DELETE"); }}>Remover</button></li>)}</ul>
      {cart.items.some(item => item.price === null) ? <p><strong>Total sob consulta</strong>{cart.items.some(item => item.price !== null) && <> · Subtotal dos itens com preço: {formatPrice(cart.subtotal)}</>}</p> : <strong>Subtotal: {formatPrice(cart.subtotal)}</strong>}{review && <p>Revise os itens indicados antes de continuar. O subtotal inclui apenas preços atuais válidos.</p>}
      <form onSubmit={event => void quote(event)}><label htmlFor="cep">Calcular frete pelo CEP</label><div><input id="cep" name="cep" inputMode="numeric" autoComplete="postal-code" pattern="[0-9]{8}" maxLength={8} placeholder="Ex.: 01001000" onChange={() => { quoteVersion.current++; setShipping(null); }} required /><button type="submit" disabled={busy || review}>Calcular frete</button></div></form>
      {shipping && <section aria-live="polite"><h2>Opções de entrega</h2>{shipping.length === 0 ? <p>Nenhuma opção de entrega disponível para este CEP.</p> : <ul>{shipping.map(option => <li key={option.serviceId}>{option.name}: {formatPrice(option.price)} · {option.deliveryDays} dias úteis</li>)}</ul>}</section>}
      {!review && <p><Link className="button" href="/checkout">Continuar para endereço</Link></p>}
      <p>A finalização será liberada após a integração segura de pedido, reserva, frete e pagamento.</p>
    </>)}
  </main>;
}
