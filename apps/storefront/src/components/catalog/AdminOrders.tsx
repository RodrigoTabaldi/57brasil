"use client";
import { useEffect, useState } from "react";
type SupplierEvent = {
  status: string;
  actorId: string;
  createdAt: string;
  details: string;
};
type Order = {
  supplierStatus?: string;
  supplierEvents?: SupplierEvent[];
  id: string;
  status: string;
  buyerEmail: string;
  buyerAccountId: string | null;
  buyerName: string | null;
  buyerPhone: string | null;
  shippingCep: string | null;
  shippingStreet: string | null;
  shippingNumber: string | null;
  shippingComplement: string | null;
  shippingNeighborhood: string | null;
  shippingCity: string | null;
  shippingState: string | null;
  shippingAddress: string | null;
  shippingServiceName: string | null;
  itemsTotal: number;
  shippingTotal: number;
  createdAt: string;
  paidAt: string | null;
  items: { sku: string; name: string; quantity: number; unitPrice: number }[];
};
type Page = { items: Order[]; total: number; page: number; pageSize: number };
const money = new Intl.NumberFormat("pt-BR", {
  style: "currency",
  currency: "BRL",
});
const label = (status: string) =>
  ({ pending: "Aguardando pagamento", paid: "Pago", cancelled: "Cancelado" })[
    status
  ] ?? "Situação desconhecida";
const supplierLabel = (status?: string) =>
  ({
    NotRequested: "Não solicitada",
    Pending: "Aguardando fornecedor",
    Confirmed: "Confirmada pelo fornecedor",
    Unavailable: "Produto indisponível",
  })[status ?? "NotRequested"] ?? "Desconhecida";
function SupplierForm({
  order,
  refresh,
}: {
  order: Order;
  refresh: () => void;
}) {
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const data = new FormData(form);
    setSaving(true);
    setError("");
    try {
      const response = await fetch(
        `/api/v1/admin/orders/${order.id}/supplier-confirmation`,
        {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            status: data.get("status"),
            details: data.get("details"),
          }),
        },
      );
      if (!response.ok) throw new Error();
      form.reset();
      refresh();
    } catch {
      setError(
        "Não foi possível registrar. Atualize a página e tente novamente.",
      );
    } finally {
      setSaving(false);
    }
  }
  const pending = order.supplierStatus === "Pending";
  return (
    <>
      <p>Fornecedor: {supplierLabel(order.supplierStatus)}</p>
      {order.supplierStatus === "Unavailable" && (
        <p>
          Atendimento: identifique o item indisponível no histórico, consulte o
          cliente e registre a solução acordada conforme as políticas da equipe.
          Não prometa preço ou prazo sem confirmação.
        </p>
      )}
      <form onSubmit={submit}>
        <label>
          Alterar situação operacional
          <select name="status">
            {pending ? (
              <>
                <option value="Confirmed">Confirmada pelo fornecedor</option>
                <option value="Unavailable">Produto indisponível</option>
              </>
            ) : (
              <option value="Pending">
                Solicitar confirmação ao fornecedor
              </option>
            )}
          </select>
        </label>
        <label>
          Referência e detalhes (para indisponibilidade, identifique os itens)
          <textarea name="details" required maxLength={500} />
        </label>
        <button disabled={saving} type="submit">
          {saving ? "Salvando…" : "Registrar situação"}
        </button>
        {error && <p role="alert">{error}</p>}
      </form>
      <h3>Histórico operacional</h3>
      {!order.supplierEvents?.length ? (
        <p>Nenhuma alteração registrada.</p>
      ) : (
        <ul>
          {order.supplierEvents.map((entry, index) => (
            <li key={index}>
              {supplierLabel(entry.status)} ?{" "}
              {new Date(entry.createdAt).toLocaleString("pt-BR")} ? Responsável:{" "}
              {entry.actorId}
              <p>{entry.details}</p>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}
export function AdminOrders() {
  const [supplierStatus, setSupplierStatus] = useState("");
  const [query, setQuery] = useState("");
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<Page | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    setLoading(true);
    setError("");
    setResult(null);
    const params = new URLSearchParams({
      q: query,
      status,
      supplierStatus,
      page: String(page),
    });
    fetch(`/api/v1/admin/orders?${params}`, {
      cache: "no-store",
      signal: controller.signal,
    })
      .then((response) => {
        if (!response.ok) throw new Error();
        return response.json() as Promise<Page>;
      })
      .then(setResult)
      .catch(() => {
        if (!controller.signal.aborted)
          setError(
            "Não foi possível carregar os pedidos. Verifique sua sessão e tente novamente.",
          );
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [query, status, supplierStatus, page, attempt]);
  return (
    <section aria-labelledby="admin-orders-title">
      <h2 id="admin-orders-title">Pedidos</h2>
      <form
        onSubmit={(event) => {
          event.preventDefault();
          setPage(1);
          setQuery(
            String(new FormData(event.currentTarget).get("q") ?? "").trim(),
          );
        }}
      >
        <label>
          Buscar por ID, conta, nome, e-mail ou telefone
          <input
            placeholder="Digite para pesquisar"
            name="q"
            maxLength={120}
            defaultValue={query}
          />
        </label>
        <label>
          Situação do pedido
          <select
            value={status}
            onChange={(event) => {
              setPage(1);
              setStatus(event.target.value);
            }}
          >
            <option value="">Todas</option>
            <option value="pending">Aguardando pagamento</option>
            <option value="paid">Pagos</option>
            <option value="cancelled">Cancelados</option>
          </select>
        </label>
        <label>
          Fornecedor
          <select
            value={supplierStatus}
            onChange={(event) => {
              setPage(1);
              setSupplierStatus(event.target.value);
            }}
          >
            <option value="">Todas</option>
            <option value="NotRequested">Não solicitada</option>
            <option value="Pending">Aguardando fornecedor</option>
            <option value="Confirmed">Confirmada pelo fornecedor</option>
            <option value="Unavailable">Produto indisponível</option>
          </select>
        </label>
        <button type="submit">Buscar</button>
      </form>
      {loading && <p role="status">Carregando pedidos…</p>}
      {error && (
        <div role="alert">
          <p>{error}</p>
          <button
            type="button"
            onClick={() => setAttempt((value) => value + 1)}
          >
            Tentar novamente
          </button>
        </div>
      )}
      {result && (
        <>
          <p>
            {result.total}{" "}
            {result.total === 1 ? "pedido encontrado" : "pedidos encontrados"}
          </p>
          {result.items.length === 0 ? (
            <p>Nenhum pedido encontrado nesta página.</p>
          ) : (
            <ul>
              {result.items.map((order) => (
                <li key={order.id}>
                  <details>
                    <summary>
                      <strong>{order.id}</strong>
                      <span data-payment={order.status}>
                        {label(order.status)} · {order.buyerEmail}
                      </span>
                      <time>
                        {new Date(order.createdAt).toLocaleDateString("pt-BR")}
                      </time>
                      <b>
                        {money.format(order.itemsTotal + order.shippingTotal)}
                      </b>
                    </summary>
                    <p>
                      Data: {new Date(order.createdAt).toLocaleString("pt-BR")}{" "}
                      · Situação: {label(order.status)}
                    </p>
                    <SupplierForm
                      order={order}
                      refresh={() => setAttempt((value) => value + 1)}
                    />
                    <p>
                      Conta:{" "}
                      {order.buyerAccountId || "Não registrada no pedido"}
                    </p>
                    <p>
                      Nome: {order.buyerName || "Não registrado no pedido"} ·
                      E-mail: {order.buyerEmail} · Telefone:{" "}
                      {order.buyerPhone || "Não registrado"}
                    </p>
                    <p>
                      Endereço:{" "}
                      {order.shippingStreet
                        ? `${order.shippingStreet}, ${order.shippingNumber || ""}${order.shippingComplement ? `, ${order.shippingComplement}` : ""} · ${order.shippingNeighborhood || ""} · ${order.shippingCity || ""}/${order.shippingState || ""} · CEP ${order.shippingCep || ""}`
                        : order.shippingAddress || "Não informado"}
                    </p>
                    {order.paidAt && (
                      <p>
                        Pagamento confirmado:{" "}
                        {new Date(order.paidAt).toLocaleString("pt-BR")}
                      </p>
                    )}
                    <ul>
                      {order.items.map((item, index) => (
                        <li key={`${item.sku}-${index}`}>
                          {item.quantity} × {item.name} ({item.sku}) · unitário{" "}
                          {money.format(item.unitPrice)} · subtotal{" "}
                          {money.format(item.quantity * item.unitPrice)}
                        </li>
                      ))}
                    </ul>
                    <p>
                      Itens: {money.format(order.itemsTotal)} · Frete
                      {order.shippingServiceName
                        ? ` (${order.shippingServiceName})`
                        : ""}
                      : {money.format(order.shippingTotal)} · Total:{" "}
                      {money.format(order.itemsTotal + order.shippingTotal)}
                    </p>
                  </details>
                </li>
              ))}
            </ul>
          )}
          <nav aria-label="Paginação de pedidos">
            <button
              type="button"
              disabled={page <= 1}
              onClick={() => setPage(page - 1)}
            >
              Anterior
            </button>{" "}
            Página {result.page} de{" "}
            {Math.max(1, Math.ceil(result.total / result.pageSize))}{" "}
            <button
              type="button"
              disabled={page * result.pageSize >= result.total}
              onClick={() => setPage(page + 1)}
            >
              Próxima
            </button>
          </nav>
        </>
      )}
    </section>
  );
}
