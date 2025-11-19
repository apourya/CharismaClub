# Architecture Overview

## Domain-Driven Service Map

| Bounded Context / Service | Responsibilities | Persistence | Notes |
|---------------------------|------------------|-------------|-------|
| IdentityService           | OIDC/OAuth2 (OpenIddict), MFA, sessions, OAuth clients, seed admin/dev SPA clients | `identity-db` (Postgres) | Currently scaffolded; implementation roadmap documented in `developer-guide.md`. |
| MemberService (LoyaltyCore) | Member registration & lifecycle, KYC hooks, referrals, tier evaluation, manual adjustments | `member-db` (Postgres) | Emits `members.registered` via outbox. Calls TokenLedger for points minting/reservations. |
| TokenLedgerService        | Double-entry journal, wallets (CHT/POINT), reservations, mint/burn/transfer, reconciliations | `ledger-db` (Postgres) | Enforces immutable journal + balanced postings. Applies idempotency per ledger command. |
| RewardsService            | Catalog CRUD, inventory, reservation/fulfillment orchestration | `rewards-db` (Postgres) | Integrates with ledger for debit reservations and captures. |
| VoucherService            | Voucher batches, issue, redeem, revoke, lifecycle events | `voucher-db` | Pending implementation. |
| CampaignService           | Campaign/tier rules, schedulers, awarding automation, simulation | `campaign-db` | Will publish `PointsAwarded` commands. |
| ClubService               | Club lifecycle, invites, perks, leaderboards | `club-db` | Planned domain aggregates documented in backlog. |
| NotificationService       | Templates, preferences, email/SMS/push adapters | `notification-db` + Redis for batching | Use outbox → Kafka for channel fan-out. |
| SagaHostService           | Durable saga orchestrations (MassTransit state machine) | `admin-db` (shared) or dedicated `sagas-db` | First saga: `RedeemRewardSaga` (reserve reward, capture ledger, notify). |
| AdminService              | Manual adjustments, dispute handling, DLQ replay, approvals, audit exports | `admin-db` | Exposes UI APIs for Admin Portal and Monitoring UI. |
| AnalyticsService          | ETL to ClickHouse (or simulated) for reporting | TBD | Consumes Kafka topics and surfaces reports (Grafana dashboards + Monitoring UI). |

## Eventing & Integration

- **Outbox Pattern:** Each service writes `OutboxMessage` records with schema version metadata. A shared background worker (future addition) relays to Kafka/Redpanda topics using Schema Registry (Protobuf described under `libs/Contracts/protos`).
- **Kafka Topics (initial):**
  - `members.registered`
  - `ledger.journal-posted`
  - `ledger.reservation-created`
  - `rewards.reserved`
  - `rewards.redeemed`
  - `vouchers.redeemed`
- **Schema Registry:** Protobuf schemas versioned `major.minor.patch`; additive changes only for minor versions. Breaking changes require new topic or version.
- **Sagas:** `RedeemRewardSaga` coordinates reservation + capture + notification. Compensation steps add ledger reversal + inventory re-enrichment. Additional sagas: VoucherRedeem, TransferCHT.

## Security Model

- **OIDC Scopes:** `openid`, `profile`, `loyalty.read`, `loyalty.write`, `ledger.read`, `ledger.write`, `admin.*`.
- **Roles:** `ROLE_USER`, `ROLE_SUPPORT`, `ROLE_ADMIN`, `ROLE_FINANCE`, `ROLE_AUDITOR`, `ROLE_SERVICE`.
- **Idempotency:** Every mutating API enforces the `idempotency-key` header and persists payload hashes. TTL 30 days (configurable). Conflicting hashes return HTTP 409.
- **Secrets & Config:** HashiCorp Vault (dev server in Compose) stores API keys/connection strings; services read via environment-specific secret injection (documented in developer guide).
- **Audit:** Admin/manual actions push append-only records to `admin-db.audit_entries` and are exportable to MinIO/S3 for compliance (implementation pending).

## Observability

- **Tracing:** .NET OpenTelemetry instrumentation (to be wired) exports to Jaeger (OTLP gRPC `4317`). Traces propagate via `x-correlation-id` and `x-causation-id` headers defined in `Charisma.Common.Headers`.
- **Metrics:** Default ASP.NET metrics + custom domain counters (ledger postings, reward reservations). Prometheus scrapes `/metrics` endpoints; Grafana dashboards focus on loyalty flow SLOs (p95 < 300 ms, p99 < 800 ms for core APIs).
- **Logging:** Serilog JSON → console → Seq/Elasticsearch; includes correlation/idempotency metadata for auditability.
- **Alerting (future):** Prometheus rules + Alertmanager for ledger imbalance detection, outbox backlog, saga stuck events.

## Deployment Model

- **Local:** Docker Compose (see `infra/docker-compose.yml`), minimal dev secrets, in-memory substitutes fallback when connection strings omitted.
- **CI/CD:** GitHub Actions (see `.github/workflows` upcoming) run lint + tests + vulnerability scan + docker publish. Nightly integration pipeline spins up Testcontainers to execute multi-service scenarios.
- **Kubernetes:** Each service ships with Helm charts (WIP) including horizontal pod autoscaling, PodDisruptionBudgets, service monitors, and Vault CSI secret injection. ArgoCD ApplicationSet manages per-environment overlays.

## Core Flow (Delivered)

1. **Register Member** → MemberService persists aggregate, writes outbox, returns DTO.
2. **Award Points** → MemberService command proxies to TokenLedgerService `MintPointsCommand`, which:
   - Ensures wallet + treasury accounts exist
   - Creates balanced journal (treasury debit / member credit)
   - Writes idempotency record + returns `JournalEntryPostedEvent`
3. **Reserve Reward** → RewardsService checks inventory, calls ledger `ReservePointsCommand`, decrements inventory, stores reservation + outbox event.
4. **Redeem Reward** → RewardsService captures ledger reservation, marks reservation `CAPTURED`, emits `RewardRedeemedEvent`.

`tests/CoreFlow.Tests` exercise the entire sequence using in-memory EF providers per service, ensuring ledger invariants and idempotency replays.

## Future Enhancements

- Implement full IdentityService with OpenIddict, password/MFA policies, token revocation, refresh rotation.
- Finish Voucher/Campaign/Notification/Admin services with persistent outbox, Kafka publishing, and saga integrations.
- Build automated reconciliation jobs comparing ledger balances vs. wallets (exposing Prometheus alerts).
- Expand analytics pipeline with ClickHouse ingestion & Monitoring UI dashboards.


