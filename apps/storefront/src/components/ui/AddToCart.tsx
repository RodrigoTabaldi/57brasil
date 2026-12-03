"use client";
import { useRef, useState } from "react";
import { useRouter } from "next/navigation";
import { AuthModal, currentUser } from "./AuthModal";
import { formatPrice } from "../../lib/catalog";

type ShippingOption = { serviceId: string; name: string; price: number; deliveryDays: number };
export function AddToCart({ productId, price, slug, compact = false, cartOnly = false }: { productId: string; price?: number; slug?: string; compact?: boolean; cartOnly?: boolean }) {
  const router = useRouter();
  const maximum = 99;
  const [quantity, setQuantity] = useState("1");
  const [status, setStatus] = useState("");
  const [pending, setPending] = useState(false);
  const [auth, setAuth] = useState(false);
  const [cep, setCep] = useState("");
  const [shipping, setShipping] = useState<ShippingOption[] | null>(null);
  const [quoting, setQuoting] = useState(false);
  const intent = useRef<"cart" | "buy" | null>(null);
  const lock = useRef(false);
  const operationKey = useRef("");
  const operationQuantity = useRef(0);
  const selected = Number(quantity);
  const valid = quantity !== "" && Number.isInteger(selected) && selected >= 1 && selected <= maximum;

  async function put() {
    if (lock.current || !valid) return;
    lock.current = true;
    setPending(true);
    setStatus("");
    try {
      const response = await fetch("/api/v1/cart/items", {
        method: "POST",
        headers: { "Content-Type": "application/json", "Idempotency-Key": operationKey.current },
        body: JSON.stringify({ productId, quantity: selected }),
      });
      if (response.status === 401) { setAuth(true); return; }
      if (!response.ok) { if (response.status < 500) operationKey.current = ""; throw new Error(); }
      const action = intent.current;
      intent.current = null;
      operationKey.current = "";
      window.dispatchEvent(new Event("cart-updated"));
      if (action === "buy") router.push("/checkout");
      else setStatus("Produto adicionado ao carrinho.");
    } catch {
      setStatus("Não foi possível adicionar esta quantidade. Confira os dados e tente novamente.");
    } finally { lock.current = false; setPending(false); }
  }

  async function add(action: "cart" | "buy") {
    if (lock.current || !valid) return;
    intent.current = action;
    if (!operationKey.current || operationQuantity.current !== selected) { operationKey.current = crypto.randomUUID(); operationQuantity.current = selected; }
    lock.current = true;
    setPending(true);
    try {
      if (!await currentUser()) { setAuth(true); return; }
    } catch { setStatus("Não foi possível verificar a sessão."); return; }
    finally { lock.current = false; setPending(false); }
    await put();
  }

  async function quote(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const digits = cep.replace(/\D/g, "");
    if (!slug || !valid || !/^\d{8}$/.test(digits)) { setStatus("Informe um CEP válido e uma quantidade válida."); return; }
    setQuoting(true); setShipping(null); setStatus("");
    try {
      const response = await fetch(`/api/v1/products/${encodeURIComponent(slug)}/shipping-quote`, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ cep: digits, quantity: selected }) });
      if (!response.ok) throw new Error();
      setShipping(await response.json() as ShippingOption[]);
    } catch { setStatus("Não foi possível cotar o frete. Confira o CEP e os dados logísticos do produto."); }
    finally { setQuoting(false); }
  }

  if (cartOnly) return <div className="purchase-actions quick-buy">
    <button type="button" onClick={() => void add("cart")} disabled={pending || !valid}>{pending ? "Aguarde…" : "Adicionar ao carrinho"}</button>
    <p role="status" aria-live="polite">{status}</p>
    {auth && <AuthModal onClose={() => { intent.current = null; setAuth(false); }} onSuccess={async () => { setAuth(false); await put(); }} />}
  </div>;

  if (compact) return <div className="purchase-actions quick-buy">
    <button className="button" type="button" onClick={() => void add("buy")} disabled={pending || !valid}>{pending ? "Aguarde…" : "COMPRAR"}</button>
    <p role="status" aria-live="polite">{status || (!valid && maximum > 0 ? "Informe uma quantidade válida." : "")}</p>
    {auth && <AuthModal onClose={() => { intent.current = null; setAuth(false); }} onSuccess={async () => { setAuth(false); await put(); }} />}
  </div>;

  return <div className="purchase-actions">
    <><label htmlFor={`product-quantity-${productId || "unavailable"}`}>Quantidade</label><div className="quantity-control">
      <button type="button" aria-label="Diminuir quantidade" disabled={pending || !valid || selected <= 1} onClick={() => { setQuantity(String(selected - 1)); setShipping(null); }}>−</button>
      <input id={`product-quantity-${productId || "unavailable"}`} type="number" inputMode="numeric" min={1} max={maximum} step={1} value={quantity} onChange={event => { setQuantity(event.target.value); setShipping(null); }} onBlur={() => { if (!valid) setQuantity("1"); }} />
      <button type="button" aria-label="Aumentar quantidade" disabled={pending || !valid || selected >= maximum} onClick={() => { setQuantity(String(selected + 1)); setShipping(null); }}>+</button>
    </div><p>{`Limite por item: ${maximum}`}</p>{price !== undefined && valid && <p>Subtotal: <strong>{formatPrice(price * selected)}</strong></p>}</>
    <button className="button" type="button" onClick={() => void add("buy")} disabled={pending || !valid}>{pending ? "Aguarde..." : "COMPRAR"}</button>
    <button type="button" onClick={() => void add("cart")} disabled={pending || !valid}>Adicionar ao carrinho</button>
    {slug && maximum > 0 && <form className="product-shipping" onSubmit={event => void quote(event)}><label htmlFor={`shipping-cep-${productId}`}>Calcule o frete e prazo de entrega</label><div><input id={`shipping-cep-${productId}`} name="cep" inputMode="numeric" autoComplete="postal-code" placeholder="00000-000" maxLength={9} value={cep} onChange={event => { const digits = event.target.value.replace(/\D/g, "").slice(0, 8); setCep(digits.length > 5 ? `${digits.slice(0, 5)}-${digits.slice(5)}` : digits); setShipping(null); }} required /><button type="submit" disabled={quoting || !valid}>{quoting ? "Calculando…" : "Calcular"}</button></div>{shipping && <div aria-live="polite">{shipping.length === 0 ? <p>Nenhuma modalidade disponível para este CEP.</p> : <ul>{shipping.map(option => <li key={option.serviceId}>{option.name}: {formatPrice(option.price)} · {option.deliveryDays} dias úteis</li>)}</ul>}</div>}</form>}
    <p role="status" aria-live="polite">{status || (!valid && maximum > 0 ? "Informe uma quantidade válida." : "")}</p>
    {auth && <AuthModal onClose={() => { intent.current = null; setAuth(false); }} onSuccess={async () => { setAuth(false); await put(); }} />}
  </div>;
}
