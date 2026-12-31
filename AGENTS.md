# AGENTS.md — Instruções Obrigatórias do Projeto (57 Brasil Autopeças)

Leia este arquivo integralmente antes de analisar, planejar ou alterar qualquer arquivo do repositório. Para analisar, planejar ou alterar a 57 Brasil, aplique também a skill global `57-context` (`C:/Users/rodri/.codex/skills/57-context/SKILL.md`) ou a skill do repositório `.agents/skills/57brasil-context/SKILL.md`, e confira o contexto no código e nos testes atuais. Em caso de divergência entre documentos em `docs/` e o código/testes atuais, **o código e os testes atuais prevalecem**.

---

## 1. Produto e Regras de Negócio Inegociáveis

- **Modelo de operação**: Plataforma de catálogo automotivo sem estoque próprio, com consulta manual a fornecedores. A confirmação do fornecedor (`SupplierStatus`: `NotRequested`, `Pending`, `Confirmed`, `Unavailable`, controlada por `SupplierConfirmationPolicy`) é independente do pagamento (`PaymentStatus`: `Pending`, `Paid`, `Failed`, `Cancelled`, `Refunded` e `OrderStatus`: `AwaitingPayment`, `Paid`, `Cancelled`) e não garante disponibilidade futura.
- **Publicação comercial e catálogo real**: O catálogo real já está em aplicação ativa (`backend/src/Brasil57.Api/catalog-products.json`, `catalog-drafts.json` e cadastro administrativo). Nunca publicar preços, estoque, ofertas ou compatibilidades sem fonte verificada. `ProductPublicationPolicy.CanPublish` exige:
  - `Price > 0` válido (`<= 9999999999.99m`, 2 casas decimais),
  - marca diferente de `marca-a-confirmar`,
  - `PriceSourceReference` válida (5–200 chars),
  - `CompatibilitySourceReference` válida (5–200 chars) quando houver `VehicleFamilies` ou aplicações (`ProductApplication`) ou `ApplicationNotes`,
  - `WeightKg`, `HeightCm`, `WidthCm` e `LengthCm` positivos (`> 0`).
- **Vitrine de demonstração**: Dados e imagens em `apps/storefront/src/lib/demo-catalog.ts` e `apps/storefront/public/demo-products/` são apenas ilustrativos, não representam ofertas reais e não devem ser misturados ao catálogo comercial real.
- **Checkout fechado**: Não habilitar checkout comercial até que pedido, reserva, frete e pagamento estejam integrados e testados ponta a ponta. `POST /api/v1/orders` está restrito ao ambiente `Testing`.
- **Integridade de preços e estoque**: Preços são sempre recalculados/conferidos no servidor. Adicionar ao carrinho não reserva estoque (`CartQuantityPolicy.CanAdd` / limite 1–99); alterações de preço exigem revisão explícita (`needsReview` via `ReviewedUnitPrice != Price`).

---

## 2. Stack, Arquitetura e System Design

### Topologia e Balanceamento de Carga

```text
Navegador -> Caddy (:3000 dev / :80,:443 TLS prod/VPS) -> Storefront (storefront + storefront-2) | API (api-1 + api-2) -> PostgreSQL 17 (db primário + db-replica física) | Redis 7 | RabbitMQ 4 -> Worker
```

- **Load Balancer (Caddy 2)** (`infrastructure/caddy/Caddyfile.dev`, `Caddyfile.prod`, `Caddyfile.vps`):
  - **API (`api-1` e `api-2`)**: duas instâncias atrás do Caddy com `lb_policy round_robin`, health check ativo em `/health/ready` (`health_interval 2s` dev / `10s` prod, `health_timeout 2s`, `fail_duration 3s` dev / `30s` prod).
  - **Storefront (`storefront` e `storefront-2`)**: em `compose.production.yaml` e `compose.vps.yaml`, duas instâncias atrás do Caddy com `lb_policy round_robin` e health check em `/robots.txt`.
  - **Listener interno (`:8080` em prod/VPS)**: usado pelo SSR do Next.js (`API_INTERNAL_URL=http://proxy:8080`); injeta `X-Brasil57-Internal` (`INTERNAL_API_TOKEN`) para rate limit interno. No listener público (`{$SITE_DOMAIN}`), o Caddy remove `X-Brasil57-Internal` (`header_up -X-Brasil57-Internal`) para impedir spoofing externo.
- **Stateless API**: Como há múltiplas instâncias (`api-1`, `api-2`), as chaves de Data Protection (cookies de autenticação/sessão e tokens) são compartilhadas via volume `data_protection_keys` montado em `/keys` (`DataProtection__KeyPath=/keys`, `SetApplicationName("Brasil57")`).

### Frontend (`apps/storefront`)

- **Stack**: Next.js 16 (App Router, `output: "standalone"`, `images: { unoptimized: true }`), React 19, TypeScript 5.7, Tailwind CSS v4 (`@tailwindcss/postcss`), `lucide-react`, `@fontsource-variable/manrope`. Testes com Vitest + Testing Library + jsdom.
- **Proxy interno**: `apps/storefront/src/proxy.ts` reescreve `/api/:path*` para `API_INTERNAL_URL` (default `http://127.0.0.1:5250` local; `http://proxy` no dev Compose; `http://proxy:8080` em prod/VPS).
- **Organização**: `src/app/` (rotas SSR/client), `src/components/` (`account`, `catalog`, `layout`, `ui`), `src/lib/` (`catalog.ts`, `demo-catalog.ts`, `demo-images.ts`), `src/styles/`.
- **Regra de UI**: Em toda criação, revisão ou refatoração relevante do frontend, aplicar as skills `frontend-design`, `web-design-guidelines` e `vercel-react-best-practices`. Se alguma estiver indisponível, registrar a limitação e aplicar os princípios correspondentes sem alegar uso da skill. Respeitar também `apps/storefront/AGENTS.md` sobre convenções do Next.js 16.

### Backend (`backend/` — .NET 10 / ASP.NET Core + EF Core 10)

- **`Brasil57.Domain`**: Entidades e enums (`Product`, `Category`, `Brand`, `PartType`, `VehicleMake`, `VehicleModel`, `VehicleVersion`, `ProductApplication`, `InventoryItem`, `Cart`, `CartItem`, `CartOperation`, `Order`, `OrderItem`, `Payment`, `PaymentEvent`, `PaymentNotification`, `AuditLog`, `DailyVisit`, `SupplierConfirmationEvent`, `PartTypePurchaseRequest`, `ProductPurchaseRequest`) e políticas puras (`ProductPublicationPolicy`, `SupplierConfirmationPolicy`, `CartQuantityPolicy`).
- **`Brasil57.Application`**: Contratos/interfaces (`IShippingProvider`, `IPaymentProvider`, `IPaymentGateway`).
- **`Brasil57.Infrastructure`**: `StoreDbContext` (`IdentityDbContext<StoreUser, IdentityRole<Guid>, Guid>`), migrations EF Core em `Migrations/`, `StoreUser`, `CustomerAddress`, serviços (`OrderReservationService`, `CustomerOrderService`, `PaymentService`), provedores (`MelhorEnvioShippingProvider`, `MercadoPagoPaymentProvider`, `AbacatePayPaymentGateway`, `StripePaymentGateway`) e mensageria (`PaymentNotificationQueue`).
- **`Brasil57.Api`**: Minimal APIs (`Program.cs`, `AdminEndpoints.cs`, `CustomerEndpoints.cs`), ASP.NET Core Identity + cookies HttpOnly, `CatalogQueries`, `CatalogReadRouter` / `CatalogReplicaBackoff`, `CatalogTaxonomyCache`, `CatalogSeed`, `PartTypeSeed`, Rate Limiter nativo, Health Checks (`/health/live`, `/health/ready`) e `BootstrapAdmin`.
- **`Brasil57.Worker`**: `Worker` (`BackgroundService`, ativo somente quando `Payment:EnableWebhook=true`), consome fila RabbitMQ (`PaymentNotificationQueue`) com fallback para polling na inbox PostgreSQL (`PaymentNotifications`) e consulta o provedor antes de confirmar o pagamento.

### Dados, Replicação, Cache, Mensageria e Carga

- **PostgreSQL 17 (Primário `db` + Réplica Física `db-replica`)**:
  - Replicação streaming WAL (`wal_level=replica`, `max_wal_senders=5` no primário; `pg_is_in_recovery()` na réplica via `infrastructure/postgres/01-replication.sh` e `replica.sh`).
  - O primário (`db`) é a fonte de verdade para todas as escritas, transações, preços, estoque, compatibilidade, carrinho, pedidos, pagamentos, usuários e migrations (`dotnet Brasil57.Api.dll --migrate` roda antes das APIs).
  - A réplica (`db-replica`) atende apenas leituras elegíveis de descoberta do catálogo (`/api/v1/catalog-items*`) sem filtro de veículo (`vehicleType`), roteadas por `CatalogReadRouter`.
  - Se o lag de replay exceder `Catalog:ReplicaMaxLagSeconds` (default `30s`) ou houver falha/timeout, `CatalogReplicaBackoff` aciona fallback automático e transparente para o primário.
- **Redis 7**: Cache distribuído (`IDistributedCache` / `StackExchange.Redis`) usado por `CatalogTaxonomyCache` (TTL padrão 60s; 5s em páginas de descoberta/facetas públicas), com degradação graciosa para o PostgreSQL em caso de falha (e `DistributedMemoryCache` se `Redis:Host` não estiver configurado).
- **RabbitMQ 4**: Transporta apenas IDs de notificação; a tabela `PaymentNotifications` no PostgreSQL é a fonte de verdade.
- **Carga**: Scripts k6 em `backend/tests/load/` (`catalog.js`, `capacity.js`).

### Armadilhas e Convenções Críticas

- **Schema e EF Core Migrations**: Nunca edite migrations já aplicadas; crie migrations incrementais via `dotnet ef migrations add ...` em `Brasil57.Infrastructure` (usando `StoreDbContext`) retrocompatíveis com `api-1` e `api-2`. O PostgreSQL usa identificadores em PascalCase entre aspas duplas (padrão Npgsql/EF Core).
- **Configuração .NET (`__`)**: Variáveis de ambiente usam `__` para hierarquia (ex.: `ConnectionStrings__Default`, `ConnectionStrings__CatalogReplica`, `Admin__OwnerEmail`, `Admin__LocalWithoutMfa`, `ASPNETCORE_ENVIRONMENT`, `Payment__EnableWebhook`, `InternalRequests__Token`).
- **Fronteira Frontend/API**: O browser chama sempre `/api/...` (reescrito por `apps/storefront/src/proxy.ts` para `API_INTERNAL_URL`). Nunca exponha `INTERNAL_API_TOKEN` ou segredos em variáveis `NEXT_PUBLIC_*`.

---

## 3. Fluxos da Aplicação e Conta Administrativa

### Conta Administrativa (`BootstrapAdmin` + `AdminEndpoints`)

- **Conta única de proprietário**: Apenas o e-mail configurado em `Admin:OwnerEmail` (`AdminOwner`) com papel `Administrator` pode acessar `/api/v1/admin/**`. Não existe endpoint público para criar administradores (inclusive `/api/v1/account/register` bloqueia o e-mail do `AdminOwner`).
- **Bootstrap inicial**: Na primeira execução de `dotnet Brasil57.Api.dll --migrate`, `BootstrapAdmin` cria a conta usando `BootstrapAdmin__Email` (deve coincidir com `AdminOwner`) e `BootstrapAdmin__Password`. Migrações posteriores **falham** se `BootstrapAdmin__Password` (`BOOTSTRAP_ADMIN_PASSWORD`) continuar configurada após o admin existir — remova ambas as variáveis após o primeiro bootstrap.
- **Fluxo de Login e MFA TOTP**:
  - `POST /api/v1/admin/session` valida `SameOrigin`, `AdminOwner`, papel `Administrator`, senha e lockout (`CheckPasswordSignInAsync`).
  - Se `TwoFactorEnabled == false`: gera chave TOTP (`ResetAuthenticatorKeyAsync`), cria sessão com claim `admin_setup=true` e retorna `{ "setupRequired": true }`. O admin consulta `GET /api/v1/admin/mfa/setup` e confirma o código em `POST /api/v1/admin/mfa/setup`, que ativa o 2FA, gera 8 códigos de recuperação (`recoveryCodes`) e promove a sessão para `admin_mfa=true`.
  - Se `TwoFactorEnabled == true` e `Code` não foi enviado: retorna `{ "codeRequired": true }`.
  - Com `Code` válido (TOTP de 6 dígitos ou código de recuperação de uso único via `RedeemTwoFactorRecoveryCodeAsync`): cria sessão completa `admin_mfa=true`. Em falha, incrementa `AccessFailedAsync`.
  - **Exceção local**: `Admin__LocalWithoutMfa=true` dispensa MFA **exclusivamente** quando `ASPNETCORE_ENVIRONMENT=Development`.
- **Operações do Painel**: Dashboard/overview, listagem de contas, gestão de pedidos e histórico de confirmação de fornecedor (`/orders/{id}/supplier-confirmation`), solicitações de compra, CRUD de categorias/marcas/produtos/imagens e ajustes de estoque (`/inventory/{productId}/adjustments`) — todos auditados em `AuditLogs`.

### Fluxos do Cliente e Catálogo

- **Descoberta e Catálogo**: Busca, facetas e filtros no PostgreSQL (`/api/v1/catalog-items*`, `/api/v1/part-types*`, `/api/v1/vehicles/*`, `/api/v1/categories`, `/api/v1/brands`, `/api/v1/products*`). Vitrine demo (`/demonstracao/[slug]`) separada do catálogo comercial.
- **Conta do Cliente**: Cadastro (`/api/v1/account/register`), login/logout (`/login`, `/logout`), perfil (`/me`), endereços (`/addresses/**`) e recuperação de senha (`/forgot-password`, `/reset-password`, dependente de `Smtp__Host`/`Smtp__From` e `Storefront__Url` HTTPS fora de Development).
- **Carrinho, Frete e Solicitações**: Carrinho persistido no PostgreSQL para usuário autenticado (`/api/v1/cart/**`) com `pg_advisory_xact_lock`, recálculo de preços no servidor (`needsReview`), validação de `SameOrigin` e `Idempotency-Key` (16–100 chars) na adição. Cotação de frete via Melhor Envio (`/products/{slug}/shipping-quote`, `/checkout/quote`) falha com `503` se não configurada. Solicitações de compra (`/products/{productId}/purchase-requests`, `/part-types/{slug}/purchase-requests`) para itens/tipos sob consulta.
- **Pedidos e Pagamentos (Checkout Fechado)**: `GET /api/v1/orders` e `GET /api/v1/orders/{id}` listam/consultam pedidos da própria conta. `POST /api/v1/orders` só funciona em `ASPNETCORE_ENVIRONMENT=Testing`. `OrderReservationService`, `PaymentService` e `Worker` existem como infraestrutura interna, sem checkout comercial habilitado.

---

## 4. Cibersegurança Avançada (Obrigatório em Todo Código Novo ou Alterado)

- **Autenticação, Sessão e MFA**:
  - Cookies de autenticação `HttpOnly`, `SameSite=Strict`, `Secure` obrigatório fora de `Development` (`ExpireTimeSpan = 8h`, `SlidingExpiration = true`), com chaves persistidas em `DataProtection:KeyPath`.
  - `SecurityStampValidatorOptions.ValidationInterval = TimeSpan.Zero` invalida sessões imediatamente quando o `SecurityStamp` divergir do banco, preservando claims `admin_mfa`/`admin_setup` quando válidas.
  - Senhas exigem mínimo de 12 caracteres (`options.Password.RequiredLength = 12`). Lockout após 5 tentativas (`MaxFailedAccessAttempts = 5`).
  - Rotas `/api/v1/admin/**` exigem autenticação + papel `Administrator` + `AdminOwner` + `admin_mfa=true` (exceto `Admin__LocalWithoutMfa=true` exclusivamente em `Development`).
  - Remover `BOOTSTRAP_ADMIN_EMAIL` e `BOOTSTRAP_ADMIN_PASSWORD` após criação do primeiro admin.
- **Proteção de Escritas e Idempotência**:
  - Todo endpoint de escrita autenticado ou sensível deve validar origem com `SameOrigin`.
  - Operações críticas de adição ao carrinho e criação de pedido exigem `Idempotency-Key` válido.
- **Rate Limiting e Proteção contra DoS**:
  - Kestrel limita `MaxRequestBodySize` a `64 KB`.
  - Rate Limiter global: `120 req/min` por IP externo; política `account`: `10 req/min` em auth/conta/cotação/pedido/purchase-requests; política `addresses`: `30 req/min` por usuário/IP. Bypass interno exige `X-Brasil57-Internal` (`>= 32 bytes`) validado em tempo constante (`CryptographicOperations.FixedTimeEquals`).
- **Headers, Cache e Exposição de Dados**:
  - Middleware aplica `Cache-Control: no-store` em `/api/v1/products`, `/api/v1/account`, `/api/v1/admin`, `/api/v1/cart`, `/api/v1/orders` e `*/purchase-requests`.
  - Caddy de produção impõe HSTS, `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy` e `Permissions-Policy`.
  - Erros via `UseExceptionHandler` com `ProblemDetails` (`AddProblemDetails`), sem vazar stacktraces, SQL ou segredos.
  - Nunca registrar senhas, tokens, CPF, endereços ou chaves em logs, código ou repositório (LGPD). Segredos vêm apenas de variáveis de ambiente.
- **Banco, Integrações e Fail-Closed**:
  - Usar apenas queries parametrizadas (EF Core LINQ / `ExecuteSqlInterpolatedAsync`); nunca concatenar SQL.
  - Integrações externas são fail-closed: frete sem credenciais retorna `503`; webhook de pagamento vem desabilitado (`Payment__EnableWebhook=false`), exige `Payment__SiteUrl` HTTPS e o `Worker` revalida o pagamento diretamente no provedor (`IPaymentProvider.GetPaymentAsync`) antes de confirmar.

---

## 5. Verificação e Testes Obrigatórios

Sempre execute os checks correspondentes às áreas alteradas antes de concluir (nunca usar banco real/produção em testes):

- **Banco descartável para testes de integração** (na raiz, PowerShell):
  ```powershell
  docker compose -p brasil57-test -f compose.test-db.yaml up -d --wait
  $env:BRASIL57_TEST_DATABASE = 'Host=127.0.0.1;Port=15432;Database=brasil57_test;Username=brasil57_test;Password=disposable-local-test-only'
  $env:BRASIL57_TEST_REDIS_PASSWORD = 'disposable-local-test-only'
  $env:BRASIL57_TEST_RABBIT_PASSWORD = 'disposable-local-test-only'
  ```
- **Backend**:
  - Unitários: `dotnet test backend/tests/Brasil57.UnitTests/Brasil57.UnitTests.csproj`
  - Integração: `dotnet test backend/tests/Brasil57.IntegrationTests/Brasil57.IntegrationTests.csproj`
  - Build Worker: `dotnet build backend/src/Brasil57.Worker/Brasil57.Worker.csproj`
  - Ao finalizar, derrubar o Compose de teste: `docker compose -p brasil57-test -f compose.test-db.yaml down` e limpar as variáveis `BRASIL57_TEST_*`.
- **Frontend (em `apps/storefront/` ou com `--prefix apps/storefront`)**:
  - `npm run typecheck --prefix apps/storefront`
  - `npm test --prefix apps/storefront`
  - `npm run build --prefix apps/storefront`
- **Infraestrutura / Compose (na raiz)**:
  - `docker compose --env-file .env.production.example -f compose.production.yaml config --quiet`
  - `docker compose --env-file .env.production.example -f compose.vps.yaml config --quiet`
  - Se alterar Dockerfiles, dependências ou build: `docker build -f backend/Dockerfile.api -t brasil57-api:ci backend`, `docker build -f backend/Dockerfile.worker -t brasil57-worker:ci backend` e `docker build -f apps/storefront/Dockerfile -t brasil57-storefront:ci apps/storefront`.

---

## 6. Loop de Resolução de Erros (Caso Algo Dê Errado)

Ao enfrentar falha de compilação, teste, migration ou runtime, execute este loop objetivo (máximo 3 iterações antes de reportar bloqueio):

1. **Capturar**: Leia a mensagem de erro exata, stacktrace, status HTTP ou saída do comando que falhou.
2. **Isolar**: Identifique o módulo (`Brasil57.Domain`, `Brasil57.Application`, `Brasil57.Infrastructure`, `Brasil57.Api`, `Brasil57.Worker`, `apps/storefront`) e reproduza no menor escopo possível (ex.: `--filter` no `dotnet test` ou arquivo específico no `vitest`).
3. **Diagnosticar causa raiz**:
   - Verifique divergência entre `docs/` antigos e o código .NET/Next atual.
   - Cheque regras de segurança (`SameOrigin`, Rate Limiter, `SecurityStamp`, `Testing` env, `no-store`), migrations EF Core, variáveis de ambiente (`ConnectionStrings__Default`, `BRASIL57_TEST_*`) e estado do Docker (`compose.test-db.yaml`).
   - **Proibido** relaxar asserções de teste, desabilitar validações de segurança ou contornar políticas para "fazer passar".
4. **Corrigir e Revalidar**: Aplique a correção mínima na causa raiz, reexecute o teste que falhou e depois rode a suíte completa do módulo afetado.
5. **Escalar se bloqueado**: Se após 3 ciclos o erro persistir ou depender de recurso externo/infraestrutura indisponível, interrompa e informe causa raiz provável, comandos executados, saídas observadas e próximos passos objetivos.
