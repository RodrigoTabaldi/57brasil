# Dados históricos do pedido

`POST /api/v1/orders` cria um pedido do carrinho da conta autenticada. O corpo contém `address` (cep, street, number, complement, neighborhood, city e state) e `shippingServiceId`; a escrita exige `Origin` da própria aplicação e `Idempotency-Key` com 16 a 100 caracteres ASCII alfanuméricos, hífen ou sublinhado. Uma repetição com os mesmos dados retorna o mesmo identificador; outra operação com a mesma chave retorna 409.

O servidor valida os produtos publicados e o preço documentado, cota novamente o frete pelo CEP e pelas dimensões e seleciona a modalidade indicada entre as opções retornadas pelo provedor. A transação registra nome, e-mail, telefone, endereço, SKU, produto, quantidade, preço unitário, modalidade, prazo, frete e subtotal; o total é a soma dos valores registrados. O carrinho é esvaziado na mesma transação. Escritas concorrentes do carrinho são serializadas por conta. Produtos e dados do cliente alterados depois não mudam o pedido.

`GET /api/v1/orders/{id}` consulta somente pedidos da própria conta. `GET /api/v1/admin/orders` exige Administrator e MFA. Pedidos antigos podem não conter alguns campos históricos. Para dropshipping, pedidos novos não reservam nem baixam estoque próprio; reservas antigas continuam sendo tratadas pelo fluxo anterior para preservar sua integridade. A publicação e o pedido exigem preço com fonte, e não afirmam disponibilidade física do fornecedor.

A criação não confirma pagamento nem libera o checkout. Antes de disponibilizar a finalização, integrar e testar pagamento, confirmação de disponibilidade do fornecedor e tratamento de falhas e reconciliação.
