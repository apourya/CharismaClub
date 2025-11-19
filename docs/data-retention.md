# Data Retention & Privacy

## PII Categories

| Data Element        | System            | Classification | Retention | Notes |
|---------------------|-------------------|----------------|-----------|-------|
| Member profile (name, email, phone) | MemberService | PII | 7 years after last activity | Required for loyalty/legal lookback. |
| KYC documents (ID images) | Object storage (MinIO/S3) | Sensitive PII | 18 months | Auto-delete job planned; store only encrypted blobs, never raw PAN. |
| Referral relationships | MemberService | PII | 7 years | Stored as graph edges for anti-fraud. |
| Wallet addresses & balances | TokenLedgerService | Financial | Permanent | Ledger is immutable; reversals only. |
| Voucher codes | VoucherService | Confidential | 2 years post-expiry | Hash voucher codes at rest. |
| Campaign analytics | AnalyticsService | Aggregated | 5 years | Contains no PII once aggregated. |

## Retention Controls

- **Soft Delete**: Members can request deletion; profile data pseudonymized while ledger entries remain (referential integrity with audit trail).
- **Automated Jobs**:
  - `member-pii-purge`: nightly job to delete PII for accounts inactive > 7 years.
  - `kyc-blob-purge`: runs weekly, deletes MinIO objects older than 18 months.
  - `voucher-expiry`: revokes vouchers past TTL and deletes metadata after 2 years.
- **Backups**:
  - Postgres: PITR enabled with 14-day log retention.
  - MinIO: daily replication to cold storage (AES-256 server-side encryption).
- **Export Requests**:
  - Admin Portal exposes `/compliance/export` API streaming CSV/JSON of member data for DSAR (Data Subject Access Request).

## Compliance Notes

- No payment PAN is stored. Integrations must use tokenized payment provider references.
- Audit logs are append-only, immutable, and retained for 10 years.
- Access to PII-labeled tables requires `ROLE_SUPPORT` minimum and is enforced at API level plus row-level security (future).
- Encryption in transit (TLS) mandatory in non-dev environments; Compose uses HTTP for simplicity only.


