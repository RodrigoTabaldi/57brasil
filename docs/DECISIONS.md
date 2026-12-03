# Decisões

- Next.js App Router e ASP.NET Core .NET 10 em containers independentes para deploy sem Vercel.
- PostgreSQL como fonte de verdade; busca textual inicial via índices e trigramas, sem serviço de busca prematuro.
- Nenhum dado comercial demonstrativo é exibido como real.
- PitStop mostrou navegação por departamentos e seletor progressivo tipo/marca/modelo/ano/versão. MercadoCar e Jocar retornaram HTTP 403 na consulta automatizada em 2026-11-12; suas interfaces não foram inferidas.
- A skill `frontend-design` solicitada não foi encontrada no ambiente em 2026-11-12; as outras duas foram lidas. A auditoria web completa depende da interface implementada e das regras atualizadas.

## Frontend da loja — 2026-11-13

- Referências: PitStop acessível, com busca, departamentos e seletor progressivo de veículo; MercadoCar e Jocar bloquearam a leitura automatizada das páginas (HTTP 403). Usei apenas padrões observáveis e uma identidade visual própria para a 57 Brasil.
- `web-design-guidelines`: aplicado ao layout semântico, link de pular conteúdo, foco visível, rótulos, navegação por teclado no autocomplete, estados vazios e de erro, e respeito a `prefers-reduced-motion`.
- `vercel-react-best-practices`: homepage, catálogo e produto continuam como Server Components. Apenas busca, veículo, carrinho e administração carregam JavaScript de interação. As consultas independentes de produtos, categorias e marcas no catálogo são paralelas.
- Auditoria: o build de produção e o TypeScript estrito passaram. Não foi realizada inspeção visual em navegador neste ambiente; conferir desktop e mobile com API e dados reais antes de publicar. A skill `frontend-design` permanece indisponível neste ambiente.
- As categorias na homepage representam a taxonomia prevista. Preços, estoque e aplicações só aparecem quando retornados pela API. O checkout permanece indisponível até a integração transacional de frete e pagamento.

## Confirmação com fornecedor — operação sem estoque próprio

O estado operacional é independente do estado de pagamento do pedido. Pedidos existentes começam como “Não solicitada”; o administrador registra a necessidade de consulta, depois o resultado confirmado ou indisponível. Uma nova consulta pode ser aberta após um resultado. Cada mudança registra data, identificador do administrador e detalhes. Para confirmar o resultado, registre uma referência verificável do contato com o fornecedor e seus limites; a aplicação não verifica essa referência nem integra fornecedores. A confirmação não significa pagamento aprovado, reserva ou garantia futura de disponibilidade.

Quando houver indisponibilidade, registre os SKUs afetados e a referência da resposta. O atendimento deve contatar o cliente, verificar quais alternativas são realmente possíveis e documentar o acordo e a próxima ação na abertura de nova consulta, se necessária. Não prometa disponibilidade, preço ou prazo sem confirmação verificável. A situação permanece indisponível enquanto não houver nova consulta; o sistema não cancela, substitui, reembolsa nem altera o pagamento automaticamente.

Ainda dependem de decisão da operação: responsáveis e canais de contato, prazo de resposta, alternativas autorizadas, política de cancelamento e reembolso, e onde registrar acordos que não envolvam nova consulta. Não foram implementadas regras automáticas para essas decisões.
