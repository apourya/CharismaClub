# Compliance Playbook

## Regulatory Frameworks

- **GDPR / CCPA**: member data export/delete workflows (see Admin Portal requirements).
- **PCI Scope**: Out-of-scope by design (no PAN storage). Any payment integration must rely on tokenized references.
- **SOC 2**: Controls map (security/availability/confidentiality) documented separately; this repo provides technical hooks (auditing, access controls, monitoring).

## Controls Implemented / Planned

| Control | Status | Implementation Notes |
|---------|--------|----------------------|
| Audit logging for admin/manual actions | Planned | AdminService will persist append-only `audit_entries` table and export to CSV/S3. |
| Idempotent + authenticated APIs | Implemented | `idempotency-key` header enforced; OAuth scopes (soon) gate access. |
| Encryption at rest | Partial | Postgres uses disk encryption (in cloud). Ledger balances never leave encrypted storage. |
| Data minimization | Implemented | Only necessary member attributes stored; PII purge jobs scheduled. |
| Incident response | Documented | See `docs/runbooks.md`. |
| Vendor due diligence (KYC) | Planned | Mock provider today; plugin architecture for production vendor with signed webhooks. |

## Access Management

- IdentityService issues short-lived access tokens (plan: 10 minutes) with refresh rotation and revocation list.
- Roles mapped to scopes; Admin/Finance routes require elevated roles plus MFA.
- Service-to-service auth uses client credentials with Vault-issued secrets rotated every 24 hours.

## Logging & Monitoring

- All services log structured events with correlation IDs for traceability.
- Security events (failed logins, suspicious transfers) raise metrics exported to Prometheus and alert via Alertmanager.
- DLQ + saga supervision ensures no silent data loss.

## Change Management

- GitHub PR workflow requires:
  - CI green (tests, lint, security scan)
  - At least one senior reviewer
  - Architecture approval for schema changes
- Schema migrations versioned via EF Core (per service) and rolled out through Helm hooks.

## Data Subject Rights

- Admin Portal will provide UI/API to:
  - Search member by email/ID and export data snapshot (JSON/CSV).
  - Trigger PII deletion (soft delete + anonymization).
  - Record consent changes (NotificationService).

## Third-Party Integrations

- KYC vendor (mock) – integrate via webhook + polling; ensure signed payload validation.
- Email/SMS providers – use secrets from Vault; rotate keys monthly.
- ClickHouse analytics – limit data ingestion to pseudonymized identifiers.


