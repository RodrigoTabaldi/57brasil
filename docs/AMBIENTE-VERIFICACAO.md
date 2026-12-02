# Verificação do ambiente

O repositório descreve a configuração pretendida, não comprova qual versão está implantada. Confirme a versão e o ambiente com o responsável pela implantação antes de consultar o banco. A API usa PostgreSQL; Redis, RabbitMQ e o worker atendem cache e processamento assíncrono. Frete e pagamentos dependem de configuração externa. O serviço `migrate` aplica migrations, executa seeds e pode criar administrador se receber credenciais de bootstrap: não o use para inspeção de produção.

## Banco descartável e testes

Requisitos: Docker com daemon ativo, Compose, .NET SDK 10 e Node compatível com Next.js 16. Na raiz, em PowerShell:

```powershell
docker compose -p brasil57-test -f compose.test-db.yaml up -d --wait
$env:BRASIL57_TEST_DATABASE = 'Host=127.0.0.1;Port=15432;Database=brasil57_test;Username=brasil57_test;Password=disposable-local-test-only'
$env:BRASIL57_TEST_REDIS_PASSWORD = 'disposable-local-test-only'
$env:BRASIL57_TEST_RABBIT_PASSWORD = 'disposable-local-test-only'
dotnet test backend/tests/Brasil57.UnitTests/Brasil57.UnitTests.csproj
dotnet test backend/tests/Brasil57.IntegrationTests/Brasil57.IntegrationTests.csproj
npm ci --prefix apps/storefront
npm test --prefix apps/storefront
npm run typecheck --prefix apps/storefront
docker compose -p brasil57-test -f compose.test-db.yaml down
Remove-Item Env:BRASIL57_TEST_DATABASE
Remove-Item Env:BRASIL57_TEST_REDIS_PASSWORD, Env:BRASIL57_TEST_RABBIT_PASSWORD
```

O PostgreSQL usa armazenamento temporário: dados são perdidos ao parar o container. Redis e RabbitMQ também não usam volumes persistentes. As portas são acessíveis somente localmente, e a senha é pública e exclusiva desses serviços descartáveis. Os testes aplicam migrations e escrevem dados; nunca configure essas variáveis com serviços reais. A ausência das credenciais de teste faz as verificações de Redis e RabbitMQ falharem explicitamente. O ambiente completo é descrito no README; isole suas credenciais e desative integrações externas ao testar.

Para iniciar a API contra o banco descartável após os testes de integração aplicarem as migrations, na mesma sessão:

```powershell
$env:ConnectionStrings__Default = $env:BRASIL57_TEST_DATABASE
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project backend/src/Brasil57.Api --no-launch-profile --urls http://127.0.0.1:5250
```

Em outro terminal consulte `http://127.0.0.1:5250/health/live` e `/health/ready`. Este último retorna 200 apenas se o banco estiver acessível e não houver migrations pendentes. Encerre a API e remova as variáveis de ambiente ao concluir. Para o frontend, execute `npm run dev --prefix apps/storefront` e abra `http://localhost:3000`.

## Inspeção do banco implantado

Solicite acesso **somente leitura** ao banco correto, usando o canal seguro da organização e sem registrar credenciais em comandos, logs ou arquivos do repositório. Com `psql` conectado por um mecanismo seguro aprovado, execute:

```sql
BEGIN READ ONLY;
SELECT EXISTS (
  SELECT 1 FROM "AspNetUsers" u
  JOIN "AspNetUserRoles" ur ON ur."UserId" = u."Id"
  JOIN "AspNetRoles" r ON r."Id" = ur."RoleId"
  WHERE r."NormalizedName" = 'ADMINISTRATOR'
) AS administrator_exists;
SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId";
COMMIT;
```

A primeira consulta retorna apenas existência, sem identidade ou credenciais. Compare os IDs retornados com os nomes dos arquivos de migration no repositório correspondente à versão implantada (exclua `.Designer.cs` e o snapshot). Migrations presentes no código e ausentes no histórico estão pendentes; IDs presentes apenas no banco indicam divergência de versão. A consulta não prova que a conta consegue autenticar, nem detecta alterações manuais de esquema. Um erro de permissão ou tabela ausente não significa que não haja administrador. Não execute migrations nem bootstrap para fazer essa verificação.

## Linha de base local (2 de dezembro de 2026)

Ambiente verificado: Windows, Node.js 24.19.0, npm 11.17.0, SDK .NET 10.0.402 e Docker 29.8.0. O Compose de teste usa PostgreSQL 17, Redis 7 e RabbitMQ 4. O executável `psql` não estava instalado no host; o PostgreSQL foi acessível pelo container e pela API.

Foram executados `npm ci --prefix apps/storefront`, `npm run typecheck --prefix apps/storefront`, `npm test --prefix apps/storefront`, `npm run build --prefix apps/storefront`, `dotnet test backend/tests/Brasil57.UnitTests/Brasil57.UnitTests.csproj`, `dotnet test backend/tests/Brasil57.IntegrationTests/Brasil57.IntegrationTests.csproj` e `dotnet build backend/src/Brasil57.Worker/Brasil57.Worker.csproj`. A primeira execução de integração sem variáveis de teste falhou como esperado; outra execução encontrou CPF fixo de teste já cadastrado. A suíte foi ajustada para ser repetível sem apagar dados.

O frontend iniciou em `http://localhost:3000`, a API em `http://127.0.0.1:5250` e `/health/ready` respondeu 200. O worker iniciou com `Payment__EnableWebhook=false`; nesse modo ele não processa notificações de pagamento. Para repetir, use o Compose de teste e as variáveis `BRASIL57_TEST_*` indicados acima, defina `ConnectionStrings__Default` para um banco descartável já migrado e inicie API, worker e frontend conforme os comandos deste guia e do README. Não use credenciais nem serviços de produção.

Para testar recuperação sem enviar e-mails reais, execute um capturador SMTP local, por exemplo `docker run -d --name brasil57-local-mailpit -p 127.0.0.1:1025:1025 -p 127.0.0.1:18025:8025 axllent/mailpit`. Na sessão da API em Development, configure `Smtp__Host=127.0.0.1`, `Smtp__Port=1025`, `Smtp__From=teste@example.test`, `Smtp__EnableSsl=false` e `Storefront__Url=http://localhost:3000`. A opção de desativar TLS só tem efeito em Development; fora dele TLS continua obrigatório. Use apenas endereços `example.test` e confira as mensagens no Mailpit local. Cadastro, recebimento da mensagem e redefinição de senha foram verificados com esse arranjo. A configuração SMTP real continua pendente e depende de provedor externo.

Resultado final: 36 testes de frontend, 23 testes unitários e 23 testes de integração passaram; verificação de tipos e builds de frontend, API e worker também passaram. O cadastro com nome ausente, e-mail duplicado, atualização do perfil e isolamento de sessões foram exercitados pelos testes de integração. As mensagens de erro de rede e sessão expirada foram verificadas pelos testes de interface.
