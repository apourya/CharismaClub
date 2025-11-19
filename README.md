# Charisma Loyalty / Club / Rewards Platform

Charisma is a modular loyalty and rewards platform built with .NET 8 microservices, Kafka/Redpanda messaging, resilient outbox/idempotency middleware, and Next.js 15 front-ends. This repository currently focuses on the **core earn → reserve → redeem** journey while providing infrastructure scaffolding (Docker Compose, observability stack) and documentation for continuing the broader initiative outlined in the implementation brief.

## Monorepo Layout

```
Charisma.sln                # Backend solution (services + shared libs + tests)
libs/
  Common/                   # Shared primitives (Result, idempotency store, etc.)
  Contracts/                # Event/command contracts + protobuf schemas
src/
  services/
    MemberService/          # Member onboarding + campaign award integration
    TokenLedgerService/     # Double-entry ledger, reservations, wallet APIs
    RewardsService/         # Catalog CRUD, inventory, reserve/redeem flows
    NotificationService/    # Templates, preferences, notification dispatch
    CampaignService/        # Campaign CRUD, activation, trigger orchestration
    AdminService/           # Manual adjustments, DLQ replay, audit logging
    SagaHostService/        # RedeemReward saga orchestration
  apps/
    member-portal/          # Next.js 15 member UI (coming soon)
    admin-portal/
    club-portal/
    monitoring/
infra/
  docker-compose.yml        # Local dev stack
  prometheus.yml            # Metrics scrape config
docs/
  Architecture.md
  runbooks.md
  developer-guide.md
  data-retention.md
  compliance.md
tests/
  CoreFlow.Tests/           # Domain & integration-style tests for core journey
```

## Quickstart (Docker Compose)

1. **Prerequisites**
   - Docker Desktop 4.30+ with Linux containers
   - .NET 8 SDK
   - Node 20+ & pnpm (for upcoming Next.js apps)

2. **Boot the platform**

   ```bash
   cd infra
   docker compose up -d --build
   ```

   Services exposed locally:

| Service                | URL                         |
|------------------------|-----------------------------|
| IdentityService        | http://localhost:5000       |
| MemberService          | http://localhost:5010       |
| NotificationService    | http://localhost:5025       |
| AdminService           | http://localhost:5045       |
| RewardsService         | http://localhost:5055       |
| CampaignService        | http://localhost:5060       |
| SagaHostService        | http://localhost:5075       |
| TokenLedgerService     | http://localhost:5088       |
| Redpanda Console       | http://localhost:8080       |
| Schema Registry        | http://localhost:8081       |
| Grafana                | http://localhost:3000       |
| Prometheus             | http://localhost:9090       |
| Jaeger UI              | http://localhost:16686      |
| Seq (structured logs)  | http://localhost:5341       |
| Vault (dev)            | http://localhost:8200 (token: `root`) |

   > Each service database runs on its own Postgres instance to mirror the production per-bounded-context storage model defined in the specification.

3. **Seed demo data**

   For now the services self-bootstrap on-demand; run the sample flow below to create members, rewards, and ledger activity. Future iterations will provide automated seeders.

## Core API Walkthrough (Register → Award → Reserve → Redeem)

All state-changing APIs require an `idempotency-key` header. Suggested TTL: 30 days, stored inside each service’s Idempotency table (see docs).

1. **Register a member**

   ```bash
   curl -X POST http://localhost:5010/members \
     -H "Content-Type: application/json" \
     -H "idempotency-key: member-001" \
     -d '{"email":"demo@charisma.dev","firstName":"Demo","lastName":"Member"}'
   ```

2. **Award welcome points (campaign)**

   ```bash
   curl -X POST http://localhost:5010/members/<MEMBER_ID>/awards \
     -H "Content-Type: application/json" \
     -H "idempotency-key: award-001" \
     -d '{"amount":150,"currency":"POINT","campaignId":"00000000-0000-0000-0000-000000000001","reason":"welcome-bonus"}'
   ```

3. **Create a reward in the catalog**

   ```bash
   curl -X POST http://localhost:5055/rewards \
     -H "Content-Type: application/json" \
     -H "idempotency-key: reward-hoodie" \
     -d '{"name":"Charisma Hoodie","inventory":25,"cost":50,"currency":"POINT"}'
   ```

4. **Reserve reward inventory + ledger funds**

   ```bash
   curl -X POST http://localhost:5055/rewards/<REWARD_ID>/reservations \
     -H "Content-Type: application/json" \
     -H "idempotency-key: reserve-001" \
     -d '{"memberId":"<MEMBER_ID>","quantity":2,"reason":"hoodie x2","expiresAt":"2025-01-01T00:00:00Z"}'
   ```

5. **Redeem (capture ledger reservation)**

   ```bash
   curl -X POST http://localhost:5055/reservations/<RESERVATION_ID>/redeem \
     -H "idempotency-key: redeem-001"
   ```

Observe journal entries via Redpanda topics (`rewards.reserved`, `rewards.redeemed`, `members.registered`) once the outbox dispatcher is wired to Kafka (next milestone). Seq & Grafana dashboards ship with starter panels for these services’ structured logs and metrics.

> Each service hosts a background **Kafka outbox dispatcher** (see `libs/Common/Messaging`). Configure `Kafka__BootstrapServers` or the `Kafka` section in `appsettings` to point at your brokers; unpublished rows are drained in batches, marked with `PublishedAt`, and retried on failure with exponential backoff.

### Stage 1 hardening highlights

- **MemberService** now exposes `/members/{id}` (read model), `/members/{id}/kyc/documents` (multipart upload with durable storage + outbox event), `/members/{id}/kyc/result`, and `/members/{id}/tier` for the tier engine. Each path persists audit trails, enforces header-based idempotency, and emits `MemberKycSubmittedEvent`, `MemberKycVerifiedEvent`, and `TierAssignedEvent` contracts.
- **TokenLedgerService** enforces available-balance checks before reservations, persists idempotency for capture/release, and ships `/ledger/accounts/{memberId}/balance?currency=POINT` to power wallet projections. Journal posting order now keeps the double-entry ledger balanced for mint/capture flows (verified through FsCheck property tests).
- **RewardsService** benefits from the stricter ledger semantics without code changes; the existing reserve/redeem handlers automatically fail when the ledger rejects reservations (insufficient funds) and still emit catalog events via the outbox.

### Additional CQRS APIs now available

- **Campaigns:** create + activate segments before awarding points.

  ```bash
  curl -X POST http://localhost:5060/v1/campaigns \
    -H "Content-Type: application/json" \
    -H "idempotency-key: cmp-demo" \
    -d '{"name":"welcome push","description":"auto award","budget":5000,"currency":"POINT","segment":"tier=BRONZE","rewardAmount":50}'

  curl -X POST http://localhost:5060/v1/campaigns/<CAMPAIGN_ID>/start \
    -H "idempotency-key: cmp-start"

  curl -X POST http://localhost:5060/v1/campaigns/<CAMPAIGN_ID>/trigger \
    -H "Content-Type: application/json" \
    -H "idempotency-key: cmp-trigger" \
    -d '{"memberId":"<MEMBER_ID>"}'
  ```

- **Notifications:** manage templates and send in-app/email stubs with full idempotency + preference enforcement.

  ```bash
  curl -X POST http://localhost:5025/v1/templates \
    -H "Content-Type: application/json" \
    -H "idempotency-key: template-welcome" \
    -d '{"name":"welcome","locale":"en-US","channel":"EMAIL","subject":"Welcome!","body":"Hi {{firstName}}"}'

  curl -X POST http://localhost:5025/v1/notifications \
    -H "Content-Type: application/json" \
    -H "idempotency-key: notif-001" \
    -d '{"memberId":"<MEMBER_ID>","templateName":"welcome","tokens":{"firstName":"Demo"}}'
  ```

- **Admin adjustments & DLQ replay:** issue manual ledger adjustments with enforced approval workflow.

  ```bash
  curl -X POST http://localhost:5045/v1/admin/adjustments \
    -H "Content-Type: application/json" \
    -H "idempotency-key: adj-001" \
    -d '{"memberId":"<MEMBER_ID>","amount":250,"currency":"POINT","reason":"promo top-up","requestedBy":"00000000-0000-0000-0000-000000000123"}'
  ```

## Frontend Apps

Each portal lives under `src/apps/<name>` and ships with Next.js 15 (app router), Tailwind, Vitest + Testing Library.

| App | Purpose | Dev command |
|-----|---------|-------------|
| Member Portal | Self-service registration, award + reserve + redeem playground | `cd src/apps/member-portal && npm install && npm run dev` |
| Admin Portal | Manual ledger mint/capture controls + observability shortcuts | `cd src/apps/admin-portal && npm install && npm run dev` |
| Monitoring UI | Service health + latency snapshot, polling `/api/status` | `cd src/apps/monitoring && npm install && npm run dev` |

> Set the `NEXT_PUBLIC_*` vars (see each app’s `package.json`) to point the frontends at remote environments. By default they target the Docker Compose URLs listed above.

## Running Tests

```bash
dotnet test Charisma.sln
```

`CoreFlow.Tests` executes the full happy-path scenario completely in-memory (per-service DbContext + shared ledger), verifying:

- Member registration idempotency + outbox entry
- Ledger mint/reservation/capture invariants (balanced postings, immutable journal)
- Reward reservation inventory math and linkage to ledger reservations

Add `DOTNET_ENVIRONMENT=CI` to disable verbose logging in pipelines.

## Observability & Security

- **Tracing:** services emit OpenTelemetry-ready traces (middleware landing soon) and export to Jaeger via OTLP ports `4317/4318`.
- **Metrics:** Prometheus scrapes `/metrics` endpoints (ASP.NET built-in). Grafana dashboard definitions live under `docs/dashboards` (TBD) but Grafana ships with Prometheus + Jaeger data sources already pre-configured.
- **Logging:** Serilog writes structured JSON to console; Seq captures logs for ad-hoc search.
- **Secrets:** Vault dev server available at `http://localhost:8200` with root token `root`. Refer to `docs/developer-guide.md` for configuring secret mounts per service.
- **Scopes & Roles:** See `docs/Architecture.md` for the canonical list of OAuth scopes (`openid`, `profile`, `loyalty.read`, etc.) and roles (`ROLE_USER`, `ROLE_ADMIN`, …). IdentityService currently runs as a stub; upcoming work integrates OpenIddict.

## Roadmap Snapshot

- Finish IdentityService (OpenIddict) with seeded admin + device clients
- Stand up ClubService + AnalyticsService bounded contexts (currently placeholders)
- Implement Kafka outbox relays + schema registry publishing (producer scaffolding now in-place)
- Add API gateway / presentation layer (Ocelot/NGINX) and secure public endpoints
- Deliver four Next.js 15 portals (member/club/admin/monitoring) with Playwright + Storybook pipelines
- Add Helm charts + ArgoCD application set (docs already outline structure)

Contributions should follow the DDD/CQRS patterns established in Member/Ledger/Rewards services: explicit commands, domain aggregates, EF Core persistence, idempotency enforcement, and outbox writes per action.

---

For deeper design notes, operational runbooks, compliance considerations, and developer onboarding, see the documents under `docs/`.


