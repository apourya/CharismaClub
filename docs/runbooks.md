# Runbooks

## 1. Ledger Freeze / Imbalance

1. **Detect**: Alert triggers from Prometheus rule `ledger_unbalanced_total > 0`.
2. **Triage**
   - Check Seq for `JournalNotBalanced` errors (correlation IDs).
   - Query `ledger-db`:
     ```sql
     select reference, sum(case when direction = 'DEBIT' then amount else -amount end) as delta
     from ledger_postings
     group by reference
     having delta <> 0;
     ```
   - Inspect recent outbox messages to ensure events published.
3. **Contain**
   - Set feature flag `Ledger:FreezePosting=true` (config map / Vault) to stop new mint/burn requests.
   - Notify impacted teams via PagerDuty + MS Teams.
4. **Correct**
   - For each unbalanced journal, create reversing entry via AdminService API `/admin/ledger/journals/{id}/reverse`.
   - Resume posting (`Ledger:FreezePosting=false`) once total imbalance = 0.
5. **Post-Incident**
   - File RCA in Confluence.
   - Add regression test covering scenario.

## 2. DLQ / Dead Letter Replay

1. **Detect**: Monitoring UI shows non-zero DLQ depth or Kafka consumer lag alerts.
2. **Inspect Message**
   - Use Redpanda Console to view DLQ topic payload.
   - Identify root cause (schema mismatch, validation failure, downstream outage).
3. **Fix Data / Code**
   - If transient validation: adjust data manually (AdminService) and mark message re-playable.
   - If code issue: cherry-pick fix, deploy hotfix (see section 3), then continue.
4. **Replay**
   - Use AdminService endpoint `/admin/dlq/{topic}/replay` (idempotent) to publish messages back to primary topic.
   - Monitor consumer success + metrics `dlq_replayed_total`.

## 3. Hotfix Deployment

1. **Cut Hotfix Branch**
   - Branch from latest release tag (`release/vX.Y.Z`).
   - Apply fix + unit/integration tests.
2. **CI Pipeline**
   - Run `dotnet test`, `pnpm test`, security scan.
   - Build container images with `hotfix` tag.
3. **Deploy**
   - Use Helm chart override `image.tag=hotfix-<sha>` on affected services.
   - ArgoCD sync specific applications (CLI or UI) with `--prune=false`.
4. **Verify**
   - Check health probes, Grafana dashboards, Jaeger traces.
   - Run smoke tests (core flow).
5. **Post**
   - Merge hotfix branch back to `main` (fast-forward) and create release tag.

## 4. Vault Outage

1. **Symptoms**: Services logging `VaultClientUnavailable`, 5xx on secret fetch.
2. **Action**
   - Restart Vault pod (stateful set) or Docker container.
   - Ensure unseal keys available; in dev we use `DEV_ROOT_TOKEN_ID`.
   - Re-run `vault kv put` scripts (documented in developer-guide) for missing secrets.

## 5. KYC Vendor Degradation

1. **Detection**: MemberService integration tests failing, KYC callback latency > SLO.
2. **Response**
   - Flip feature flag to `KycProvider:Mode=Mock`.
   - Queue incoming requests for later reconciliation.
   - Notify compliance.
3. **Recovery**
   - When vendor stabilizes, process backlog via AdminService `KYC Replay` UI.

## 6. Outbox Backlog / Publishing Failures

1. **Detection**: Prometheus alert `outbox_unpublished_messages > 1000` or `outbox_publish_failures_total` increasing.
2. **Triage**
   - Check Kafka/Redpanda connectivity: `kubectl exec -it redpanda-0 -- rpk cluster health`
   - Verify Schema Registry is accessible: `curl http://schema-registry:8081/subjects`
   - Check service logs for `KafkaEventPublisher` errors.
3. **Contain**
   - If Kafka is down: Services will continue operating, but events won't publish. Monitor Kafka recovery.
   - If Schema Registry issue: Check schema compatibility, may need to update schemas.
4. **Correct**
   - Restart outbox dispatcher pods if stuck: `kubectl rollout restart deployment/<service>`
   - Manually trigger outbox processing via AdminService if needed.
   - Verify events are publishing: Check Redpanda Console topics.

## 7. Saga Stuck / Compensation Required

1. **Detection**: Monitoring UI shows sagas in `PENDING` or `FAILED` state for > 5 minutes.
2. **Inspect**
   - Query SagaHostService: `GET /sagas/{sagaId}` to see logs and last error.
   - Check dependent services (RewardsService, TokenLedgerService) health.
3. **Recovery**
   - If transient failure: Saga will auto-retry. Monitor for completion.
   - If permanent failure: Use AdminService to trigger compensation manually:
     - `POST /admin/sagas/{sagaId}/compensate` (reverses ledger, releases inventory)
   - For stuck sagas: Mark as `CANCELLED` and create compensating transactions.

## 8. Database Connection Pool Exhaustion

1. **Detection**: Services logging `NpgsqlException: connection pool exhausted` or high connection count.
2. **Triage**
   - Check connection pool metrics: `pg_stat_activity` in Postgres.
   - Identify long-running queries or connection leaks.
3. **Contain**
   - Increase connection pool size temporarily: `MaxPoolSize=200` in connection string.
   - Restart affected service pods to clear stuck connections.
4. **Correct**
   - Fix connection leaks in code (ensure `DbContext` is disposed).
   - Optimize slow queries identified in `pg_stat_statements`.
   - Set appropriate connection pool limits per service.

## 9. Idempotency Key Collision / TTL Issues

1. **Detection**: Services returning `409 Conflict` for valid requests or idempotency records not expiring.
2. **Triage**
   - Check idempotency table size: `SELECT COUNT(*) FROM idempotency_records WHERE completed_at < NOW() - INTERVAL '30 days'`
   - Verify TTL cleanup job is running.
3. **Correct**
   - Run manual cleanup: `DELETE FROM idempotency_records WHERE completed_at < NOW() - INTERVAL '30 days'`
   - If collision: Check if same idempotency key used with different payloads (hash mismatch).
   - Ensure idempotency cleanup job is scheduled and running.

## 10. Reward Inventory Discrepancy

1. **Detection**: Reward inventory counts don't match reservations + available stock.
2. **Triage**
   - Query: `SELECT reward_id, inventory, 
     (SELECT COUNT(*) FROM reward_reservations WHERE reward_id = r.id AND status = 'ACTIVE') as active_reservations
     FROM rewards r`
   - Check for orphaned reservations or failed redemption flows.
3. **Correct**
   - Reconcile inventory: `UPDATE rewards SET inventory = <correct_count> WHERE id = <reward_id>`
   - Cancel expired reservations: `UPDATE reward_reservations SET status = 'EXPIRED' WHERE expires_at < NOW() AND status = 'ACTIVE'`
   - Audit trail: Log all manual adjustments in AdminService audit log.


