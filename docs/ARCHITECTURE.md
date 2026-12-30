# OpsPulse Architecture

## System Overview

OpsPulse is an internal operations starter kit combining **daily shift reporting**, **issue tracking with controlled state transitions**, **server-side RBAC**, and **immutable audit logging**.

```mermaid
flowchart LR
  Browser["Browser (Strict CSP SPA)"] -->|HTTPS / HttpOnly Cookie or Bearer| API["ASP.NET Core 10 Minimal API"]
  API --> Sec["SecurityHeaders + RateLimiter + SessionAuth"]
  Sec --> Domain["Workflow & RBAC Enforcement"]
  Domain --> DB["SQLite (WAL Mode) / PostgreSQL-ready DDL"]
  Domain --> Audit["Append-Only AuditLog"]
```

## Request Sequence (Protected Mutation)

```mermaid
sequenceDiagram
  participant U as Browser
  participant M as Middleware Stack
  participant E as TicketEndpoints
  participant D as SQLite (WAL)
  U->>M: PATCH /api/tickets/{id}/status
  M->>M: Security Headers + Rate Limit + HMAC Session Validation
  M->>E: ClaimsPrincipal (userId, role)
  alt role is Staff
    E->>D: WriteAudit(rbac_denied)
    E-->>U: 403 Forbidden
  else role is Manager or Admin
    E->>E: Validate status transition matrix
    E->>D: UPDATE issue_tickets + WriteAudit(ticket_status_updated)
    E-->>U: 200 OK (Updated TicketDto)
  end
```

## Security Controls

| Control | Implementation |
|---|---|
| Strict CSP | `default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'` |
| Session Tokens | HMAC-SHA256 signed payload verified with `CryptographicOperations.FixedTimeEquals` |
| Server-Side RBAC | Every endpoint checks `ClaimsPrincipal` role server-side; denials write an audit event |
| CSV Injection Defense | `CsvSanitizer.Escape` prefixes leading `=`, `+`, `-`, `@`, `\t`, `\r` with `'` |
| Privacy | Client IPs are HMAC-hashed (`OPSPULSE_IP_SALT`) before persisting to `audit_logs` |
| Rate Limiting | Built-in fixed-window limiter (120 req/min per IP) |
