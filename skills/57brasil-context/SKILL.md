---
name: 57brasil-context
description: Contexto de negócio, arquitetura, tecnologia e fluxos atuais da 57 Brasil Autopeças.
---

# 57 Brasil Autopeças

Plataforma de catálogo automotivo em desenvolvimento, com operação planejada sem estoque próprio e consulta manual a fornecedores. A confirmação do fornecedor é independente do pagamento e não garante disponibilidade futura. Preço, estoque, oferta e compatibilidade dependem de fonte verificada; dados e imagens de demonstração não são ofertas. O checkout permanece fechado até pedido, reserva, frete e pagamento estarem integrados e testados.

## Arquitetura

Monólito modular .NET com frontend separado: navegador → Caddy → Next.js ou API ASP.NET Core → PostgreSQL. No Compose local há duas instâncias da API, um worker, PostgreSQL 17 primário e réplica física, Redis e RabbitMQ. Tudo pode rodar no mesmo host; isso não comprova alta disponibilidade ou capacidade de produção. As migrations EF Core são executadas uma vez pelo serviço `migrate` antes das APIs e worker.

`apps/storefront` usa Next.js 16 App Router, React 19, TypeScript e CSS em `src/styles`. Páginas ficam em `src/app`, componentes em `src/components` e acesso ao catálogo em `src/lib/catalog.ts`. `next.config.ts` encaminha `/api/*` para `API_INTERNAL_URL`; o build usa output standalone. O projeto contém testes Vitest e Testing Library.

`backend/src/Brasil57.Domain` reúne entidades e políticas; `Brasil57.Application`, contratos; `Brasil57.Infrastructure`, EF Core/Npgsql, persistência, serviços e provedores; `Brasil57.Api`, endpoints HTTP, autenticação e composição; `Brasil57.Worker`, processamento de notificações. `StoreDbContext` e migrations ficam em Infrastructure; testes unitários e de integração ficam em `backend/tests`.

PostgreSQL é a fonte de verdade. A réplica atende apenas consultas elegíveis de descoberta do catálogo sem dados comerciais ou filtro de veículo; atraso ou falha causam fallback ao primário. Preços, compatibilidade, carrinho, pedidos e pagamentos usam o primário. Redis guarda categorias e marcas por até 60 segundos e degrada para o banco em caso de falha. RabbitMQ transporta IDs de notificações; a inbox persistida no PostgreSQL é a fonte de verdade e o worker também a varre periodicamente.

## Fluxos e regras

O catálogo oferece busca, filtros e facetas, páginas de produtos, categorias, tipos de peças e seleção de veículo. A API executa filtros no PostgreSQL; aplicações de veículo exigem referência de compatibilidade. A vitrine de demonstração é separada dos produtos comerciais. A publicação usa políticas e referências de origem para dados comerciais.

Clientes têm cadastro, login, perfil e recuperação de senha; o envio de recuperação depende de SMTP configurado. O carrinho atual pertence ao usuário autenticado e persiste no PostgreSQL. Preços são conferidos no servidor; mudanças exigem revisão. Escritas verificam origem e a adição usa chave de idempotência. Adicionar ao carrinho não reserva estoque.

A API possui listagem e consulta de pedidos da própria conta. `POST /api/v1/orders` está restrito ao ambiente `Testing`: cria pedido com dados do comprador e entrega, recotação e chave de idempotência. Existem serviços internos de reserva e confirmação de pagamento, mas não representam checkout comercial pronto. O estado de confirmação manual do fornecedor é separado do pagamento e tem histórico administrativo.

Melhor Envio calcula frete quando configurado; sem configuração o serviço retorna indisponibilidade. AbacatePay é o provedor alvo documentado, mas seu adaptador não cria cobranças. Há adaptador preparatório Mercado Pago e webhook opcional desabilitado por padrão; o worker consulta o provedor antes de confirmar eventos. Nenhum desses componentes isolados habilita compra.

A administração usa ASP.NET Identity, papel `Administrator` e MFA; o Compose de desenvolvimento configura exceção local de MFA. O painel administra catálogo, contas e pedidos e registra auditoria. Cookies de autenticação são HttpOnly; chaves Data Protection são compartilhadas entre instâncias no Compose. A API possui health checks e limites de requisição.

## Referências do repositório

`README.md` dá visão geral; `docs/API.md` descreve rotas; `docs/INTEGRATIONS.md`, provedores; `docs/DECISIONS.md`, operação e fornecedores; `docs/architecture/distributed-services.md`, réplica, cache e fila; `docs/architecture/order-customer-snapshot.md`, pedidos; `docs/AMBIENTE-VERIFICACAO.md`, testes. Alguns documentos são históricos ou divergentes: o código e os testes atuais prevalecem para comportamento implementado. Testes de integração aplicam migrations e gravam dados; exigem banco descartável.
