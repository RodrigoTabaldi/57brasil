# Revisão parcial de segurança e testes — 3 de dezembro de 2026

Base: commit `bd1abc2`, atualizado com `git pull --ff-only origin main`. Não foram usados serviços nem dados de produção. Esta revisão é parcial e não certifica a prontidão para pagamento.

## Evidências executadas

- `dotnet test backend/tests/Brasil57.UnitTests/Brasil57.UnitTests.csproj`: 31 aprovados.
- `dotnet test backend/tests/Brasil57.IntegrationTests/Brasil57.IntegrationTests.csproj`: 31 aprovados contra PostgreSQL, Redis e RabbitMQ descartáveis, em portas alternativas. As suítes incluem MFA administrativo, restrições de acesso, isolamento de pedidos e carrinho, publicação e retirada de produto, concorrência, repetição idempotente e falha de frete simulada.
- `npm test --prefix apps/storefront -- --maxWorkers=2`: 46 aprovados. Uma execução simultânea ao build falhou por tempo de espera em um teste administrativo; a repetição com dois workers passou.
- `npm run typecheck --prefix apps/storefront`, `npm run build --prefix apps/storefront` e `dotnet build backend/src/Brasil57.Worker/Brasil57.Worker.csproj`: passaram.
- `pg_dump -Fc` e `pg_restore --exit-on-error` foram executados no PostgreSQL descartável após os testes, para outro banco descartável. A restauração apresentou 31 tabelas e dados sintéticos, incluindo pedidos e migrations. Não foi feita comparação completa de registros nem teste de recuperação operacional.
- A tela de conta foi inspecionada no navegador a 390 × 844 com API deliberadamente indisponível: exibiu mensagem de falha de conexão e orientação para tentar novamente. Isso não substitui auditoria completa de acessibilidade ou teste visual dos demais fluxos.

## Controles observados e limitações

O código exige autenticação para carrinho e pedidos, filtra pedidos pelo usuário e exige papel administrativo e confirmação MFA para ações administrativas. As rotas mutáveis revisadas usam verificação de origem; cookies são HttpOnly e SameSite Strict, com Secure fora de Development. Há limite por IP e testes de origem inválida. Essas observações não equivalem à revisão exaustiva de todas as rotas, configurações, logs, segredos, índices ou migrations.

A criação de pedidos está limitada ao ambiente `Testing`; os testes confirmam bloqueio em Development e Production. Não foi realizado o percurso completo em navegador de administrador e cliente com produto, pedido e MFA; os testes automatizados cobrem partes desse percurso separadamente. Não foram comprovadas a expiração visual da sessão nem a responsividade e acessibilidade de todas as telas.

Backup externo, retenção, monitoramento, recuperação operacional e metas RPO/RTO permanecem pendentes, conforme `docs/VPS.md` e `docs/DEPLOYMENT.md`. A restauração local não prova que backups reais existam ou sejam recuperáveis. A segurança da configuração efetivamente implantada e os valores de segredos não foram verificados. Nenhuma hipótese adicional foi validada como vulnerabilidade nesta revisão parcial; ausência de achados não comprova ausência de riscos.

Os testes de Redis e RabbitMQ aceitam `BRASIL57_TEST_REDIS_PORT` e `BRASIL57_TEST_RABBIT_PORT`; sem elas mantêm as portas originais. Use somente serviços descartáveis. O checkout comercial deve permanecer bloqueado até a integração e testes de pedido, reserva, frete e pagamento.

## Correção de privacidade

Uma falha SMTP causava resposta 503 apenas para e-mails cadastrados, permitindo distinguir contas existentes. A recuperação agora responde de forma igual para contas existentes e inexistentes também nessa falha e registra um aviso sem endereço ou token. É necessário monitorar esse aviso: o cliente não recebe confirmação de entrega da mensagem. Um teste de integração simula SMTP indisponível e compara as respostas.
