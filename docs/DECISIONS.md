# Architecture Decision Records (ADRs)

## ADR-001: SQLite (WAL) Default with Portable Relational Schema
- **Context:** Contributors and evaluators should be able to clone and run OpsPulse locally with zero external database setup.
- **Decision:** Use parameterized SQL via `Microsoft.Data.Sqlite` in WAL mode by default, with an accompanying PostgreSQL DDL in [`docs/ERD.md`](./ERD.md).
- **Consequences:** Single-command startup (`dotnet run` or `docker compose up`) and fast isolated xUnit tests using temporary DB files; moving to PostgreSQL requires only swapping the connection factory and SQL parameter syntax.

## ADR-002: Server-Side RBAC & Append-Only Audit Logging
- **Context:** Internal operations platforms require defensible access control and traceability for status changes and privilege denials.
- **Decision:** Enforce all role checks server-side in Minimal API handlers and record every mutation and `rbac_denied` event inside `audit_logs` with HMAC-hashed client IPs.
- **Consequences:** Clear auditability and immediate testability via `WebApplicationFactory<Program>`.

## ADR-003: Zero-CDN Strict-CSP Dashboard
- **Context:** Reducing supply-chain and XSS surface area matters for internal enterprise tooling.
- **Decision:** Serve a clean static frontend from `wwwroot/` with zero external CDNs, zero inline scripts/styles, and DOM creation via `textContent` / `createElement` under a strict CSP header.
- **Consequences:** Zero frontend build step required, instant startup, and eliminated `innerHTML` XSS risk.
