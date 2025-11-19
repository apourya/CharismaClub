# Developer Guide

## Prerequisites

- Windows 11 / WSL2, macOS, or Linux
- Docker Desktop 4.30+
- .NET SDK 8.0.401+
- Node 20.16+ with `pnpm` 9.x
- Java 17 (for Pact + future Kafka tooling)

## Environment Setup

1. **Clone & Restore**
   ```bash
   git clone <repo>
   cd Charisma
   dotnet restore
   ```

2. **Local Secrets**
   - Copy `.env.sample` (coming soon) to `.env`.
   - For dev, Vault runs in dev mode (token `root`). To set secrets:
     ```bash
     vault kv put secret/charisma/member-service \
       ConnectionStrings__MemberDb="Host=member-db;Port=5432;Database=memberdb;Username=member;Password=member"
     ```
   - Services load secrets via `Vault__Address` + `Vault__Token` env vars (to be wired when Vault client is added).

3. **Run stack**
   ```bash
   cd infra
   docker compose up -d --build
   ```

4. **Run tests**
   ```bash
   dotnet test
   ```

5. **Upcoming Frontends**
   - Install deps per app (`pnpm install` inside `src/apps/<app>`).
   - Run `pnpm dev` for hot reload.

## Adding a New Service

1. Scaffold project via `dotnet new webapi` under `src/services/<ServiceName>`.
2. Reference shared libs:
   ```xml
   <ProjectReference Include="..\..\..\libs\Common\Charisma.Common.csproj" />
   <ProjectReference Include="..\..\..\libs\Contracts\Charisma.Contracts.csproj" />
   ```
3. Add infrastructure module (DbContext, service collection extensions) mirroring Member/Ledger.
4. Enforce:
   - Idempotency persistence (table + handler pattern)
   - Outbox writes after transactional work
   - DTO/result wrappers from `Charisma.Common`
   - Serilog + OpenTelemetry instrumentation
5. Update `Charisma.sln`, `infra/docker-compose.yml`, Helm charts (forthcoming), and docs.

## Event Schema Versioning

- **Protobuf (`libs/Contracts/protos`)** is the source of truth.
- Follow semantic versioning:
  - **Patch**: backward/forward-compatible field additions (optional).
  - **Minor**: additive but requires consumers to understand new semantics.
  - **Major**: breaking change → new message name/topic.
- The `schema_version` field is required on every envelope for audit.
- Use `protoc` generation script (to be added) to regenerate C# DTOs.

## Testing Strategy

- **Unit**: xUnit, target 90%+ coverage for ledger, member tiering, reservation math.
- **Property Tests**: forthcoming (FsCheck/Net) for double-entry invariants.
- **Contract Tests**: Pact between Member↔Ledger, Rewards↔Ledger, Voucher↔Ledger (stubs in `/tests/contracts` upcoming).
- **Integration**: Testcontainers spin up Postgres + Kafka; see future `tests/Integration` project.
- **E2E**: Playwright covers member portal flows (signup → award → redeem). CI will run headless via GitHub Actions.
- **Security**: CI pipeline runs `dotnet list package --vulnerable` and Snyk (stub).

## Coding Standards

- Prefer MediatR commands/queries.
- Keep controllers minimal; use Minimal APIs if surface remains small.
- Treat EF models as persistence-only; domain logic lives in aggregates/value objects.
- Enforce idempotency before performing writes or external calls.
- All admin operations must emit audit events.

## Working with Vault

- Dev mode: `vault server -dev -dev-root-token-id=root`.
- Production: use auto-unseal (KMS) + AppRole auth.
- Services use Vault logical path `secret/data/charisma/<service>` by default.

## Observability Instrumentation

- Use `builder.Services.AddOpenTelemetry()` (coming PR) to add tracing + metrics.
- Emit custom meters for:
  - `charisma.ledger.postings_total`
  - `charisma.rewards.reservations_active`
  - `charisma.member.registrations_total`

## Frontend Stack (Preview)

- Next.js 15 (app router), TypeScript, Tailwind, Radix UI.
- State management: React Query + Zustand for wallet snapshots.
- Testing: Vitest for component tests (95% coverage target), Cypress/Playwright for E2E.
- Accessibility: `@axe-core/react` automated checks in CI.
- i18n: `next-intl`.

## CI/CD

- `.github/workflows/ci.yml` (pending) executes:
  1. `dotnet format` + analyzers
  2. Unit + integration tests
  3. Pact verification
  4. Playwright + Lighthouse
  5. SAST (Snyk or GH CodeQL)
  6. Docker build & push (GHCR)
- Nightly job runs `docker compose` integration suite + contract tests.
- Deployment via ArgoCD; Helm charts stored under `infra/helm/<service>` (coming soon).


