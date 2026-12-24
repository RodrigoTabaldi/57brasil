"use client";
import { useEffect, useState } from "react";
import Link from "next/link";
import { AuthModal, currentUser } from "@/components/ui/AuthModal";
import { Addresses } from "@/components/account/Addresses";
type User = { fullName: string; email: string; phoneNumber: string; cpf: string | null };
const networkError = "Não foi possível conectar ao serviço de contas. Verifique sua conexão e tente novamente.";
export default function AccountPage() {
  const [user, setUser] = useState<User | null>(null);
  const [open, setOpen] = useState(false);
  const [loading, setLoading] = useState(true);
  const [message, setMessage] = useState("");
  const [reset, setReset] = useState<{email: string; token: string} | null>(null);
  useEffect(() => {
    void currentUser().then(value => setUser(value as User | null)).catch(() => setMessage(networkError)).finally(() => setLoading(false));
    const q = new URLSearchParams(location.hash.slice(1) || location.search.slice(1));
    if (q.has("token") && q.has("email")) { setReset({email: q.get("email")!, token: q.get("token")!}); history.replaceState(null, "", "/conta"); }
  }, []);
  async function save(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const data = Object.fromEntries(new FormData(e.currentTarget).entries());
    try {
      const r = await fetch("/api/v1/account/me", {method: "PATCH", headers: {"Content-Type": "application/json"}, body: JSON.stringify(data)});
      if (r.ok) { setUser(await r.json()); setMessage("Dados atualizados."); }
      else if (r.status === 401) { setUser(null); setMessage("Sua sessão expirou. Entre novamente."); }
      else setMessage(r.status >= 500 ? "Serviço de contas indisponível. Tente novamente mais tarde." : "Verifique os dados. O CPF pode já estar cadastrado.");
    } catch { setMessage(networkError); }
  }
  async function changePassword(e: React.FormEvent<HTMLFormElement>) {
    e.preventDefault(); if (!reset) return;
    const password = String(new FormData(e.currentTarget).get("password"));
    try {
      const r = await fetch("/api/v1/account/reset-password", {method: "POST", headers: {"Content-Type": "application/json"}, body: JSON.stringify({...reset, password})});
      setMessage(r.ok ? "Senha redefinida. Faça login." : r.status >= 500 ? "Recuperação de senha indisponível. Tente novamente mais tarde." : "Link inválido ou senha fora dos requisitos.");
      if (r.ok) setReset(null);
    } catch { setMessage(networkError); }
  }
  return <main id="main-content" className="container empty-page"><h1>Minha conta</h1>{user && <p><Link href="/pedidos">Meus pedidos</Link></p>}{message && <p role="status">{message}</p>}{reset ? <form onSubmit={changePassword}><label>Nova senha<input name="password" type="password" autoComplete="new-password" minLength={12} required /></label><button type="submit">Redefinir senha</button></form> : loading ? <p>Carregando...</p> : user ? <><form onSubmit={save}><p>{user.email}</p><label>Nome completo<input name="fullName" defaultValue={user.fullName} required minLength={2} maxLength={160} /></label><label>Celular<input name="phone" defaultValue={user.phoneNumber} inputMode="tel" autoComplete="tel" required pattern="[0-9 +.\(\)\-]{10,20}" /></label><label>CPF (opcional)<input name="cpf" defaultValue={user.cpf ?? ""} inputMode="numeric" pattern="[0-9.\-]{11,14}" /></label><button type="submit">Salvar dados</button></form><Addresses /></> : <><p>Entre para ver seus dados e seu carrinho.</p><button type="button" onClick={() => setOpen(true)}>Entrar ou criar conta</button></>}{open && <AuthModal onClose={() => setOpen(false)} onSuccess={async () => { setUser(await currentUser() as User); setOpen(false); }} />}</main>;
}
