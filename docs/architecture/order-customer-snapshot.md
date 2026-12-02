# Dados históricos do pedido

O fluxo futuro de checkout deve chamar `OrderReservationService.ReserveForCustomerAsync` no servidor. A identidade deve vir da sessão autenticada; o valor de frete deve vir de uma cotação verificada no servidor, associada ao carrinho e ao endereço. Nunca confiar em identificador de conta, preço ou frete fornecido pelo navegador.

O serviço obtém nome, e-mail e telefone da conta, valida o endereço, verifica a propriedade do carrinho e salva uma cópia dos dados e dos itens na mesma transação da reserva. A chave de idempotência impede criar pedidos duplicados e rejeita uma repetição com dados diferentes. Pedidos antigos podem não conter esses campos.

O painel administrativo consulta os pedidos pelo endpoint protegido por papel de administrador e MFA e distingue aguardando pagamento, pago e cancelado. A confirmação deve partir do provedor de pagamento autenticado; criar a reserva não significa que o pedido foi pago. A integração futura também precisa tratar prazo da reserva, falhas, reconciliação de pagamento e liberação de estoque antes de disponibilizar o checkout.
