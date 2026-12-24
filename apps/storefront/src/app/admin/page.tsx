"use client";
import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { AdminOrders } from "@/components/catalog/AdminOrders";
import { LogisticFields } from "@/components/catalog/LogisticFields";
import {
  ProductEditor,
  type AdminProductRecord,
} from "@/components/catalog/ProductEditor";
import Image from "next/image";
import {
  Package,
  ClipboardList,
  Inbox,
  Users,
  Tags,
  Plus,
  ArrowUpRight,
  LogOut,
  Activity,
  LockKeyhole,
} from "lucide-react";
import s from "./panel.module.css";

const areas = [
  ["Pedidos", ClipboardList],
  ["Solicitações", Inbox],
  ["Produtos", Package],
  ["Tipos e marcas", Tags],
  ["Contas", Users],
] as const;
function Brand() {
  return (
    <Image
      src="/logo-57brasil-4k.png"
      alt="57 Brasil"
      width={146}
      height={50}
      priority
    />
  );
}

type Option = { id: string; name: string; slug?: string; active?: boolean };
type Page<T> = { items: T[]; total: number; page: number; pageSize: number };
type Account = {
  id: string;
  fullName: string;
  email: string;
  emailConfirmed: boolean;
};
type PartTypePurchaseRequest = {
  id: string;
  name: string;
  group: string;
  quantity: number;
  status: string;
  createdAt: string;
  fullName: string;
  email: string;
};
type ProductPurchaseRequest = {
  id: string;
  name: string;
  sku: string;
  quantity: number;
  fullName: string;
  email: string;
  cep: string;
  street: string;
  number: string;
  complement: string | null;
  neighborhood: string;
  city: string;
  state: string;
};
type Dashboard = { products: number; publishedProducts: number };
type Overview = {
  accounts: number;
  orders: number;
  pendingOrders: number;
  visitsToday: number;
  visitsSevenDays: number;
};
const emptyPage = <T,>(): Page<T> => ({
  items: [],
  total: 0,
  page: 1,
  pageSize: 50,
});

export default function AdminPage() {
  const [area, setArea] = useState("Pedidos");
  const [logisticsVersion, setLogisticsVersion] = useState(0);
  const [authorized, setAuthorized] = useState(false);
  const [loading, setLoading] = useState(true);
  const [message, setMessage] = useState("");
  const [codeRequired, setCodeRequired] = useState(false);
  const [setupKey, setSetupKey] = useState("");
  const [recoveryCodes, setRecoveryCodes] = useState<string[]>([]);
  const [dashboard, setDashboard] = useState<Dashboard | null>(null);
  const [overview, setOverview] = useState<Overview | null>(null);
  const [products, setProducts] =
    useState<Page<AdminProductRecord>>(emptyPage());
  const [purchaseRequests, setPurchaseRequests] =
    useState<Page<PartTypePurchaseRequest>>(emptyPage());
  const [productRequests, setProductRequests] =
    useState<Page<ProductPurchaseRequest>>(emptyPage());
  const [productRequestPage, setProductRequestPage] = useState(1);
  const [accounts, setAccounts] = useState<Page<Account>>(emptyPage());
  const [categories, setCategories] = useState<Option[]>([]);
  const [brands, setBrands] = useState<Option[]>([]);
  const [search, setSearch] = useState("");
  const [productPage, setProductPage] = useState(1);
  const [productStatus, setProductStatus] = useState("");
  const [accountPage, setAccountPage] = useState(1);
  const [purchaseRequestPage, setPurchaseRequestPage] = useState(1);

  const refresh = useCallback(async () => {
    try {
      const response = await fetch("/api/v1/admin/dashboard", {
        cache: "no-store",
      });
      if (!response.ok) {
        setAuthorized(false);
        return;
      }
      const [
        stats,
        operational,
        productResults,
        requestResults,
        productRequestResults,
        accountResults,
        categoryResults,
        brandResults,
      ] = await Promise.all([
        response.json() as Promise<Dashboard>,
        fetch("/api/v1/admin/overview", { cache: "no-store" }).then(
          (r) => r.json() as Promise<Overview>,
        ),
        fetch(
          `/api/v1/admin/products?page=${productPage}&status=${productStatus}&q=${encodeURIComponent(search)}`,
          { cache: "no-store" },
        ).then((r) => r.json() as Promise<Page<AdminProductRecord>>),
        fetch(
          `/api/v1/admin/part-type-purchase-requests?page=${purchaseRequestPage}`,
          { cache: "no-store" },
        ).then((r) => r.json() as Promise<Page<PartTypePurchaseRequest>>),
        fetch(
          `/api/v1/admin/product-purchase-requests?page=${productRequestPage}`,
          { cache: "no-store" },
        ).then((r) => {
          if (!r.ok) throw new Error();
          return r.json() as Promise<Page<ProductPurchaseRequest>>;
        }),
        fetch(`/api/v1/admin/accounts?page=${accountPage}`, {
          cache: "no-store",
        }).then((r) => r.json() as Promise<Page<Account>>),
        fetch("/api/v1/admin/categories", { cache: "no-store" }).then(
          (r) => r.json() as Promise<Option[]>,
        ),
        fetch("/api/v1/brands", { cache: "no-store" }).then(
          (r) => r.json() as Promise<Option[]>,
        ),
      ]);
      setDashboard(stats);
      setOverview(operational);
      setProducts(productResults);
      setPurchaseRequests(requestResults);
      setProductRequests(productRequestResults);
      setAccounts(accountResults);
      setCategories(categoryResults);
      setBrands(brandResults);
      setAuthorized(true);
    } catch {
      setMessage("Não foi possível carregar o painel.");
    } finally {
      setLoading(false);
    }
  }, [
    search,
    productStatus,
    productPage,
    accountPage,
    purchaseRequestPage,
    productRequestPage,
  ]);
  useEffect(() => {
    void refresh();
  }, [refresh]);
  useEffect(() => {
    const onAuthUpdated = () => {
      void refresh();
    };
    window.addEventListener("auth-updated", onAuthUpdated);
    return () => window.removeEventListener("auth-updated", onAuthUpdated);
  }, [refresh]);

  async function login(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const response = await fetch("/api/v1/admin/session", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        email: data.get("email"),
        password: data.get("password"),
        code: data.get("code"),
      }),
    });
    if (!response.ok) {
        setMessage(
          response.status === 401
            ? "Credenciais ou código inválidos."
            : response.status === 429
              ? "Muitas tentativas. Aguarde um minuto e tente novamente."
              : "Não foi possível acessar o painel. Verifique a conexão com a API.",
        );
      return;
    }
    if (response.status === 200) {
      const result = (await response.json()) as {
        setupRequired?: boolean;
        codeRequired?: boolean;
      };
      if (result.setupRequired) {
        const setup = await fetch("/api/v1/admin/mfa/setup", {
          cache: "no-store",
        });
        if (setup.ok)
          setSetupKey(((await setup.json()) as { key: string }).key);
      }
      setCodeRequired(Boolean(result.codeRequired));
      return;
    }
    setMessage("");
    await refresh();
    window.dispatchEvent(new Event("auth-updated"));
  }
  async function confirmMfa(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    const response = await fetch("/api/v1/admin/mfa/setup", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ code: data.get("code") }),
    });
    if (!response.ok) {
      setMessage("Código inválido. Confira o horário do autenticador.");
      return;
    }
    setRecoveryCodes(
      ((await response.json()) as { recoveryCodes: string[] }).recoveryCodes,
    );
    setSetupKey("");
    setMessage("");
    await refresh();
    window.dispatchEvent(new Event("auth-updated"));
  }
  async function submit(
    event: React.FormEvent<HTMLFormElement>,
    kind: "categories" | "brands" | "products",
  ) {
    event.preventDefault();
    const form = event.currentTarget;
    const data = Object.fromEntries(new FormData(form));
    const { imageUrl, imageAltText, ...productData } = data;
    const body =
      kind === "products"
        ? {
            ...productData,
            price: Number(data.price),
            stock: 0,
            published: false,
            weightKg: data.weightKg ? Number(data.weightKg) : null,
            heightCm: data.heightCm ? Number(data.heightCm) : null,
            widthCm: data.widthCm ? Number(data.widthCm) : null,
            lengthCm: data.lengthCm ? Number(data.lengthCm) : null,
            supplierConfirmedAt: data.supplierConfirmedAt
              ? new Date(String(data.supplierConfirmedAt)).toISOString()
              : null,
          }
        : data;
    const response = await fetch(`/api/v1/admin/${kind}`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body),
    });
    if (!response.ok) {
      setMessage(
        "Não foi possível salvar. Confira os campos e identificadores únicos.",
      );
      return;
    }
    let savedMessage = "Registro salvo.";
    if (kind === "products" && String(imageUrl ?? "").trim()) {
      const created = (await response.json()) as { id: string };
      try {
        const imageResponse = await fetch(
          `/api/v1/admin/products/${created.id}/images`,
          {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({
              url: imageUrl,
              altText:
                String(imageAltText ?? "").trim() ||
                `Imagem de ${String(data.name ?? "produto")}`,
              sortOrder: 0,
            }),
          },
        );
        if (!imageResponse.ok)
          savedMessage =
            "Produto salvo como rascunho, mas a imagem não foi anexada. Adicione-a em Editar dados do produto.";
      } catch {
        savedMessage =
          "Produto salvo como rascunho, mas a imagem não foi anexada. Adicione-a em Editar dados do produto.";
      }
    }
    form.reset();
    if (kind === "products") setLogisticsVersion((version) => version + 1);
    setMessage(savedMessage);
    await refresh();
  }
  async function updateCategory(category: Option) {
    const response = await fetch(`/api/v1/admin/categories/${category.id}`, {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ active: !category.active }),
    });
    setMessage(
      response.ok ? "Tipo atualizado." : "Não foi possível atualizar o tipo.",
    );
    if (response.ok) await refresh();
  }
  async function renameCategory(
    event: React.FormEvent<HTMLFormElement>,
    category: Option,
  ) {
    event.preventDefault();
    const name = String(
      new FormData(event.currentTarget).get("name") ?? "",
    ).trim();
    const response = await fetch(`/api/v1/admin/categories/${category.id}`, {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ name }),
    });
    setMessage(
      response.ok ? "Tipo renomeado." : "Não foi possível renomear o tipo.",
    );
    if (response.ok) await refresh();
  }
  async function toggle(product: AdminProductRecord) {
    if (
      product.published &&
      !window.confirm(`Retirar ${product.name} da venda?`)
    )
      return;
    if (!product.published) {
      const missing = [];
      if (!(product.price > 0)) missing.push("preço maior que zero");
      if (
        !product.priceSourceReference ||
        product.priceSourceReference.trim().length < 5
      )
        missing.push("documento do preço");
      if (
        !brands.some(
          (brand) =>
            brand.id === product.brandId && brand.slug !== "marca-a-confirmar",
        )
      )
        missing.push("marca real");
      if (!(product.weightKg && product.weightKg > 0)) missing.push("peso");
      if (
        !(product.heightCm && product.heightCm > 0) ||
        !(product.widthCm && product.widthCm > 0) ||
        !(product.lengthCm && product.lengthCm > 0)
      )
        missing.push("altura, largura e comprimento");
      if (
        product.vehicleFamilies?.length &&
        (!product.compatibilitySourceReference ||
          product.compatibilitySourceReference.trim().length < 5)
      )
        missing.push("documento da aplicação veicular");
      if (missing.length) {
        setMessage(`Para publicar, informe: ${missing.join(", ")}.`);
        return;
      }
    }
    const response = await fetch(`/api/v1/admin/products/${product.id}`, {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ published: !product.published }),
    });
    setMessage(
      response.ok
        ? "Publicação atualizada."
        : "Publicação recusada. Confira preço, marca, peso, dimensões e documentos de preço e aplicação veicular.",
    );
    if (response.ok) await refresh();
  }
  async function logout() {
    await fetch("/api/v1/admin/session", { method: "DELETE" });
    setAuthorized(false);
    setRecoveryCodes([]);
    window.dispatchEvent(new Event("auth-updated"));
  }
  const notice = message && (
    <p className={s.notice} role="status">
      {message}
    </p>
  );
  if (loading || !authorized)
    return (
      <main id="main-content" className={s.login}>
        <div className={s.cover}>
          <div>
            <span>57 BRASIL • AUTOPEÇAS</span>
            <h1>Administração</h1>
          </div>
        </div>
        <div className={s.access}>
          <Brand />
          <p>
            <LockKeyhole size={15} /> Área restrita
          </p>
          {notice}
          {loading ? (
            <p>Carregando…</p>
          ) : setupKey ? (
            <form onSubmit={confirmMfa}>
              <h2>Ativar autenticação de dois fatores</h2>
              <p>
                Cadastre esta chave no aplicativo autenticador e informe o
                código atual.
              </p>
              <p>
                <code>{setupKey}</code>
              </p>
              <label>
                Código
                <input
                  name="code"
                  inputMode="numeric"
                  autoComplete="one-time-code"
                  required
                />
              </label>
              <button className="button">Ativar MFA</button>
            </form>
          ) : (
            <form onSubmit={login}>
              <h2>Acesse sua conta</h2>
              <label>
                E-mail
                <input
                  name="email"
                  type="email"
                  autoComplete="username"
                  required
                />
              </label>
              <label>
                Senha
                <input
                  name="password"
                  type="password"
                  autoComplete="current-password"
                  required
                />
              </label>
              {codeRequired && (
                <label>
                  Código do autenticador ou recuperação
                  <input name="code" autoComplete="one-time-code" required />
                </label>
              )}
              <button className="button">Entrar no painel</button>
              <p>
                <Link href="/conta">Recuperar senha</Link>
              </p>
            </form>
          )}
          <Link href="/">Voltar à loja</Link>
        </div>
      </main>
    );
  const metrics = [
    [
      "Pedidos",
      overview?.orders,
      (overview?.pendingOrders ?? "—") + " aguardando pagamento",
      ClipboardList,
    ],
    [
      "Produtos",
      dashboard?.products,
      (dashboard?.publishedProducts ?? "—") + " publicados",
      Package,
    ],
    ["Contas", overview?.accounts, "Clientes cadastrados", Users],
    [
      "Acessos hoje",
      overview?.visitsToday,
      (overview?.visitsSevenDays ?? "—") + " nos últimos 7 dias",
      Activity,
    ],
  ] as const;
  function navigate(next: string) {
    setArea(next);
    window.scrollTo(0, 0);
  }
  return (
    <main id="main-content" className={s.panel}>
      <aside className={s.rail}>
        <Brand />
        <nav aria-label="Administração">
          {areas.map(([name, Icon]) => (
            <button
              key={name}
              aria-current={area === name ? "page" : undefined}
              onClick={() => navigate(name)}
            >
              <Icon size={19} />
              {name}
            </button>
          ))}
        </nav>
        <Link href="/">
          Ver loja <ArrowUpRight size={16} />
        </Link>
      </aside>
      <div className={s.workspace}>
        <div className={s.top}>
          <span>
            57 Brasil <b>/</b> Administração
          </span>
          <button onClick={() => void logout()}>
            <LogOut size={16} /> Sair
          </button>
        </div>
        <div className={s.content}>
          <div className={s.title}>
            <h1>{area === "Pedidos" ? "Visão geral" : area}</h1>
            {area === "Novo produto" ? (
              <button onClick={() => navigate("Produtos")}>
                Voltar aos produtos
              </button>
            ) : (
              <button
                className={s.primary}
                onClick={() => navigate("Novo produto")}
              >
                <Plus size={18} /> Novo produto
              </button>
            )}
          </div>
          {recoveryCodes.length > 0 && (
            <section role="status">
              <h2>Guarde os códigos de recuperação</h2>
              <p>
                Cada código funciona uma vez. Eles não serão exibidos novamente.
              </p>
              <code>{recoveryCodes.join(" · ")}</code>
              <button type="button" onClick={() => setRecoveryCodes([])}>
                Já guardei
              </button>
            </section>
          )}
          {notice}
          <div hidden={area !== "Pedidos"}>
            <div className={s.metrics}>
              {metrics.map(([title, value, caption, Icon]) => (
                <article key={title}>
                  <div>
                    <Icon size={18} />
                    {title}
                  </div>
                  <strong>{value ?? "—"}</strong>
                  <small>{caption}</small>
                </article>
              ))}
            </div>
            <AdminOrders />
          </div>
          <div hidden={area !== "Solicitações"}>
            {" "}
            <section aria-labelledby="part-type-requests-title">
              <h2 id="part-type-requests-title">Solicitações de compra</h2>
              <p>
                {purchaseRequests.total} solicitações registradas; confirme
                preço e disponibilidade antes de concluir a venda.
              </p>
              {purchaseRequests.items.length === 0 ? (
                <p>Nenhuma solicitação recebida.</p>
              ) : (
                <ul>
                  {purchaseRequests.items.map((x) => (
                    <li key={x.id}>
                      <strong>{x.name}</strong> · {x.group} · quantidade{" "}
                      {x.quantity} ·{" "}
                      {x.status === "pending" ? "Pendente" : x.status} ·{" "}
                      {new Intl.DateTimeFormat("pt-BR").format(
                        new Date(x.createdAt),
                      )}
                      <p>
                        {x.fullName} · {x.email}
                      </p>
                    </li>
                  ))}
                </ul>
              )}
              <Pager
                page={purchaseRequests.page}
                total={purchaseRequests.total}
                size={purchaseRequests.pageSize}
                setPage={setPurchaseRequestPage}
              />
            </section>{" "}
            <section>
              <h2>Solicitações de produtos</h2>
              <p>Confirme preço e disponibilidade com o fornecedor.</p>
              {productRequests.items.length === 0 ? (
                <p>Nenhuma solicitação recebida.</p>
              ) : (
                <ul>
                  {productRequests.items.map((x) => (
                    <li key={x.id}>
                      <strong>{x.name}</strong> ({x.sku}) · quantidade{" "}
                      {x.quantity}
                      <p>
                        {x.fullName} · {x.email}
                      </p>
                      <p>
                        {x.street}, {x.number}
                        {x.complement ? `, ${x.complement}` : ""} ·{" "}
                        {x.neighborhood} · {x.city}/{x.state} · CEP {x.cep}
                      </p>
                    </li>
                  ))}
                </ul>
              )}
              <Pager
                page={productRequests.page}
                total={productRequests.total}
                size={productRequests.pageSize}
                setPage={setProductRequestPage}
              />
            </section>
          </div>
          <div hidden={area !== "Produtos"}>
            {" "}
            <section>
              <h2>Produtos cadastrados</h2>
              <form
                onSubmit={(e) => {
                  e.preventDefault();
                  setProductPage(1);
                  setSearch(
                    String(new FormData(e.currentTarget).get("q") ?? ""),
                  );
                }}
              >
                <label>
                  Buscar por nome ou SKU
                  <input name="q" defaultValue={search} maxLength={120} />
                </label>
                <label>
                  Situação
                  <select
                    value={productStatus}
                    onChange={(e) => {
                      setProductPage(1);
                      setProductStatus(e.target.value);
                    }}
                  >
                    <option value="">Todas</option>
                    <option value="draft">Rascunho</option>
                    <option value="published">Publicado</option>
                    <option value="inactive">Inativo</option>
                  </select>
                </label>
                <button type="submit">Buscar</button>
              </form>
              <p>{products.total} produtos</p>
              <ul>
                {products.items.map((x) => (
                  <li key={x.id}>
                    {x.name} · {x.sku} ·{" "}
                    {x.published
                      ? "Publicado"
                      : x.inactive
                        ? "Inativo"
                        : "Rascunho"}{" "}
                    <button type="button" onClick={() => void toggle(x)}>
                      {x.published ? "Retirar do catálogo" : "Publicar"}
                    </button>
                    <ProductEditor
                      product={x}
                      brands={brands}
                      categories={categories}
                      onSaved={refresh}
                    />
                  </li>
                ))}
              </ul>
              <Pager
                page={products.page}
                total={products.total}
                size={products.pageSize}
                setPage={setProductPage}
              />
            </section>
          </div>
          <div hidden={area !== "Tipos e marcas"}>
            {" "}
            <div className="admin-grid">
              <form onSubmit={(e) => void submit(e, "categories")}>
                <h2>Novo tipo</h2>
                <label>
                  Nome
                  <input name="name" required maxLength={120} />
                </label>
                <label>
                  Slug
                  <input
                    name="slug"
                    required
                    pattern="[a-z0-9]+(-[a-z0-9]+)*"
                  />
                </label>
                <button className="button">Salvar tipo</button>
              </form>
              <form onSubmit={(e) => void submit(e, "brands")}>
                <h2>Nova marca</h2>
                <label>
                  Nome
                  <input name="name" required maxLength={120} />
                </label>
                <label>
                  Slug
                  <input
                    name="slug"
                    required
                    pattern="[a-z0-9]+(-[a-z0-9]+)*"
                  />
                </label>
                <button className="button">Salvar marca</button>
              </form>
            </div>{" "}
            <section>
              <h2>Tipos cadastrados</h2>
              <ul>
                {categories.map((x) => (
                  <li key={x.id}>
                    {x.name} · {x.active ? "Ativo" : "Inativo"}{" "}
                    <button
                      type="button"
                      onClick={() => void updateCategory(x)}
                    >
                      {x.active ? "Desativar" : "Ativar"}
                    </button>
                    <details>
                      <summary>Editar nome</summary>
                      <form onSubmit={(e) => void renameCategory(e, x)}>
                        <label>
                          Novo nome
                          <input
                            name="name"
                            defaultValue={x.name}
                            required
                            maxLength={120}
                          />
                        </label>
                        <button type="submit">Salvar nome</button>
                      </form>
                    </details>
                  </li>
                ))}
              </ul>
            </section>
          </div>
          <div hidden={area !== "Novo produto"}>
            {" "}
            <form onSubmit={(e) => void submit(e, "products")}>
              <h2>Novo produto específico</h2>
              <p>
                O rascunho fica visível apenas na administração. A publicação
                comercial exige fontes verificadas.
              </p>
              <div className="admin-grid">
                <label>
                  Nome
                  <input name="name" required maxLength={120} />
                </label>
                <label>
                  Slug
                  <input
                    name="slug"
                    required
                    pattern="[a-z0-9]+(-[a-z0-9]+)*"
                  />
                </label>
                <label>
                  SKU
                  <input name="sku" required maxLength={80} />
                </label>
                <label>
                  Tipo
                  <select name="categoryId" required>
                    <option value="">Selecione</option>
                    {categories
                      .filter((x) => x.active)
                      .map((x) => (
                        <option value={x.id} key={x.id}>
                          {x.name}
                        </option>
                      ))}
                  </select>
                </label>
                <label>
                  Marca
                  <select name="brandId" required>
                    <option value="">Selecione</option>
                    {brands.map((x) => (
                      <option value={x.id} key={x.id}>
                        {x.name}
                      </option>
                    ))}
                  </select>
                </label>
                <label>
                  Código do fabricante
                  <input name="manufacturerCode" maxLength={100} />
                </label>
                <label>
                  Descrição curta
                  <input name="shortDescription" maxLength={1000} />
                </label>
                <label>
                  Descrição completa e especificações técnicas
                  <textarea name="description" maxLength={10000} />
                </label>
                <label>
                  Imagem do produto (URL HTTPS)
                  <input
                    name="imageUrl"
                    type="url"
                    pattern="https://.+"
                    maxLength={500}
                    placeholder="https://exemplo.com/imagem.jpg"
                  />
                </label>
                <label>
                  Texto alternativo
                  <input
                    name="imageAltText"
                    maxLength={200}
                    placeholder="Ex.: filtro de óleo visto de frente"
                  />
                </label>
                <label>
                  Preço recebido (R$), opcional no rascunho
                  <input name="price" type="number" min="0" step="0.01" />
                </label>
                <label>
                  Fonte do preço
                  <input
                    name="priceSourceReference"
                    minLength={5}
                    maxLength={200}
                  />
                </label>
                <label>
                  Fonte da aplicação
                  <input
                    name="compatibilitySourceReference"
                    minLength={5}
                    maxLength={200}
                  />
                </label>
                <label>
                  Aplicação informada
                  <textarea name="applicationNotes" maxLength={500} />
                </label>
                <label>
                  Data da confirmação
                  <input name="supplierConfirmedAt" type="date" />
                </label>
                <LogisticFields key={logisticsVersion} />
              </div>
              <button className="button">Salvar rascunho</button>
            </form>
          </div>
          <div hidden={area !== "Contas"}>
            {" "}
            <section>
              <h2>Contas de usuários</h2>
              {accounts.items.length === 0 ? (
                <p>Nenhuma conta nesta página.</p>
              ) : (
                <ul>
                  {accounts.items.map((x) => (
                    <li key={x.id}>
                      {x.fullName || "Sem nome"} · {x.email} ·{" "}
                      {x.emailConfirmed
                        ? "E-mail confirmado"
                        : "E-mail não confirmado"}
                    </li>
                  ))}
                </ul>
              )}
              <Pager
                page={accounts.page}
                total={accounts.total}
                size={accounts.pageSize}
                setPage={setAccountPage}
              />
            </section>
          </div>
        </div>
      </div>
    </main>
  );
}
function Pager({
  page,
  total,
  size,
  setPage,
}: {
  page: number;
  total: number;
  size: number;
  setPage: (page: number) => void;
}) {
  return (
    <nav aria-label="Paginação">
      <button
        type="button"
        disabled={page <= 1}
        onClick={() => setPage(page - 1)}
      >
        Anterior
      </button>{" "}
      Página {page} de {Math.max(1, Math.ceil(total / size))}{" "}
      <button
        type="button"
        disabled={page * size >= total}
        onClick={() => setPage(page + 1)}
      >
        Próxima
      </button>
    </nav>
  );
}
