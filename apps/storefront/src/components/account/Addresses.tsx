"use client";

import { useEffect, useRef, useState } from "react";

export type CustomerAddress = { id: string; recipient: string; cpf: string | null; phone: string; cep: string; street: string; number: string; complement: string | null; neighborhood: string; city: string; state: string; isDefault: boolean };
type Address = CustomerAddress;
type Draft = Omit<Address, "id">;
const empty: Draft = { recipient: "", cpf: "", phone: "", cep: "", street: "", number: "", complement: "", neighborhood: "", city: "", state: "", isDefault: false };
function notifyAddressChange() { try { localStorage.setItem("brasil57.address-change", crypto.randomUUID()); } catch { /* O endereço já foi salvo no servidor. */ } }

export function Addresses({ onSelect, disabled = false }: { onSelect?: (address: CustomerAddress) => void; disabled?: boolean } = {}) {
  const [addresses, setAddresses] = useState<Address[]>([]);
  const [editing, setEditing] = useState<string | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  const [loaded, setLoaded] = useState(false);
  const cepRequest = useRef(0);

  async function load(signal?: AbortSignal) {
    const response = await fetch("/api/v1/account/addresses", { cache: "no-store", signal });
    if (!response.ok) throw new Error();
    const data = await response.json() as Address[];
    if (!signal?.aborted) { setAddresses(data); setLoaded(true); }
  }
  useEffect(() => {
    const controller = new AbortController();
    void load(controller.signal).catch(() => { if (!controller.signal.aborted) setMessage("Não foi possível carregar os endereços."); });
    return () => { controller.abort(); cepRequest.current++; };
  }, []);

  async function lookupCep(cep: string) {
    const digits = cep.replace(/\D/g, "");
    const request = ++cepRequest.current;
    if (digits.length !== 8) return;
    try {
      const response = await fetch(`https://viacep.com.br/ws/${digits}/json/`);
      if (!response.ok) throw new Error();
      const result = await response.json() as { erro?: boolean; logradouro?: string; bairro?: string; localidade?: string; uf?: string };
      if (request !== cepRequest.current) return;
      if (result.erro) { setMessage("CEP não encontrado. Preencha o endereço manualmente."); return; }
      setDraft(current => current && current.cep.replace(/\D/g, "") === digits ? { ...current, street: result.logradouro || current.street, neighborhood: result.bairro || current.neighborhood, city: result.localidade || current.city, state: result.uf || current.state } : current);
    } catch { if (request === cepRequest.current) setMessage("Não foi possível consultar o CEP. Preencha o endereço manualmente."); }
  }
  async function save(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!draft || busy) return;
    setBusy(true); setMessage("");
    try {
      const response = await fetch(editing ? `/api/v1/account/addresses/${editing}` : "/api/v1/account/addresses", { method: editing ? "PUT" : "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(draft) });
      if (!response.ok) throw new Error();
      notifyAddressChange();
      const saved = onSelect ? await response.json() as CustomerAddress : null;
      if (saved) { setDraft(null); setEditing(null); setMessage("Endereço salvo."); onSelect?.(saved); return; }
      await load(); setDraft(null); setEditing(null); setMessage("Endereço salvo.");
    } catch { setMessage("Não foi possível salvar. Confira os dados e tente novamente."); }
    finally { setBusy(false); }
  }
  async function remove(id: string) {
    setBusy(true); setMessage("");
    try {
      const response = await fetch(`/api/v1/account/addresses/${id}`, { method: "DELETE" });
      if (!response.ok) throw new Error();
      notifyAddressChange();
      await load(); setMessage("Endereço excluído.");
    } catch { setMessage("Não foi possível excluir o endereço."); }
    finally { setBusy(false); }
  }
  function field(name: keyof Draft, label: string, options: { required?: boolean; maxLength?: number; autoComplete?: string } = {}) {
    return <label>{label}<input name={name} value={String(draft?.[name] ?? "")} required={options.required} maxLength={options.maxLength} autoComplete={options.autoComplete} onChange={event => { const value = event.target.value; setDraft(current => current && ({ ...current, [name]: value })); if (name === "cep") cepRequest.current++; }} onBlur={name === "cep" ? event => void lookupCep(event.target.value) : undefined} /></label>;
  }
  return <section aria-labelledby="addresses-title">
    <h2 id="addresses-title">Meus endereços</h2>
    {message && <p role="status">{message}</p>}
    {loaded && addresses.length === 0 && <p>Nenhum endereço cadastrado.</p>}
    <ul>{addresses.map(address => <li key={address.id}>
      <p><strong>{address.recipient}</strong>{address.isDefault && " — principal"}<br />{address.street}, {address.number}{address.complement && `, ${address.complement}`} — {address.neighborhood}, {address.city}/{address.state} · CEP {address.cep}</p>
      {onSelect && <><button type="button" disabled={busy || disabled} onClick={() => onSelect(address)}>Usar este endereço</button>{" "}</>}
      <button type="button" disabled={busy || disabled} onClick={() => { cepRequest.current++; setEditing(address.id); setDraft(address); setMessage(""); }}>Editar</button>{" "}
      <button type="button" disabled={busy || disabled} onClick={() => void remove(address.id)}>Excluir</button>
    </li>)}</ul>
    {!draft ? <button type="button" disabled={disabled} onClick={() => { setEditing(null); setDraft(empty); setMessage(""); }}>Adicionar endereço</button> : <form onSubmit={event => void save(event)}>
      <h3>{editing ? "Editar endereço" : "Novo endereço"}</h3>
      {field("recipient", "Nome do destinatário", { required: true, maxLength: 160, autoComplete: "name" })}
      {field("cpf", "CPF do destinatário (opcional)", { maxLength: 14 })}
      {field("phone", "Telefone", { required: true, maxLength: 20, autoComplete: "tel" })}
      {field("cep", "CEP", { required: true, maxLength: 9, autoComplete: "postal-code" })}
      {field("street", "Logradouro", { required: true, maxLength: 200, autoComplete: "address-line1" })}
      {field("number", "Número", { required: true, maxLength: 30 })}
      {field("complement", "Complemento (opcional)", { maxLength: 100, autoComplete: "address-line2" })}
      {field("neighborhood", "Bairro", { required: true, maxLength: 100 })}
      {field("city", "Cidade", { required: true, maxLength: 100, autoComplete: "address-level2" })}
      {field("state", "Estado (UF)", { required: true, maxLength: 2, autoComplete: "address-level1" })}
      <label><input type="checkbox" checked={draft.isDefault} onChange={event => setDraft({ ...draft, isDefault: event.target.checked })} /> Endereço principal</label>
      <button type="submit" disabled={busy || disabled}>Salvar endereço</button>{" "}<button type="button" disabled={busy || disabled} onClick={() => { cepRequest.current++; setDraft(null); }}>Cancelar</button>
    </form>}
  </section>;
}
