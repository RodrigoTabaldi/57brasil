# Preparação da VPS com múltiplas instâncias

O deploy automatizado usa `compose.vps.yaml`: duas APIs e duas vitrines atrás do Caddy, PostgreSQL primário e réplica, Redis e RabbitMQ, além do processo worker. O endpoint HTTP interno do Caddy na porta 8080 existe apenas na rede Compose; o tráfego externo continua nas portas 80/443. O webhook continua desabilitado na VPS; o processo worker permanece sem processador ate uma integracao de pagamento configurada e testada. Isso não ativa checkout nem cria alta disponibilidade entre hosts.

Para uma VPS com volume PostgreSQL preexistente, **antes do primeiro deploy dessa configuração**: confirme recursos disponíveis, tenha backup externo e restauração testada, defina os segredos distintos de `.env.production.example` no arquivo privado da VPS e planeje uma janela de manutenção. O PostgreSQL será recriado com configurações de replicação, preservando o volume `postgres_data`. Após obter e verificar um backup, a partir do checkout com estes arquivos execute:

```sh
docker compose -p brasil57-vps --env-file /root/brasil57/.env.production -f compose.vps.yaml up -d db
docker compose -p brasil57-vps --env-file /root/brasil57/.env.production -f compose.vps.yaml exec -T -u postgres db sh /provision-existing-replication.sh
```

O script cria o papel somente se ausente e adiciona a regra de acesso; não altera senha de papel existente. Se o papel já existir, a senha configurada deve ser a mesma; rotação exige procedimento coordenado com a réplica. Não apague ou reinicialize volumes para ativar a replicação.

O script automatizado verifica a presença do papel antes de migrar. Depois do deploy, confirme a saúde individual das duas APIs e vitrines, streaming e recuperação da réplica, Redis, RabbitMQ, worker, endpoints internos e públicos, e teste falha de uma API em janela planejada. `health/ready` isolado não valida esses componentes. Verifique também o script forçado instalado no SSH da VPS: atualizar o arquivo no repositório não atualiza automaticamente uma cópia instalada fora dele.
