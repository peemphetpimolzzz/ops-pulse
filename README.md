# OpsPulse

Enterprise **daily shift reporting**, **issue tracking**, **server-side RBAC**, and **immutable audit logging** starter kit built with **ASP.NET Core (.NET 10)**, **SQLite (WAL)**, and a **zero-CDN strict-CSP dashboard**.

[![CI](https://github.com/peemphetpimolzzz/ops-pulse/actions/workflows/ci.yml/badge.svg)](https://github.com/peemphetpimolzzz/ops-pulse/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](./LICENSE)

## Why OpsPulse?

Small-to-mid-sized teams often coordinate daily shift updates and operational issues inside chat apps—losing ownership, status history, and auditability. OpsPulse gives you a clean, forkable foundation with real enterprise controls baked in from day one.

## Architecture

```mermaid
flowchart LR
  UI["Strict-CSP Web Dashboard (wwwroot)"] --> API["ASP.NET Core 10 Minimal API"]
  API --> SEC["HMAC Session Auth + RBAC + Rate Limiting"]
  SEC --> DB["SQLite WAL (PostgreSQL DDL in docs/ERD.md)"]
  SEC --> AUD["Append-Only Audit Log"]
```

## Key Features

- **1-Click Demo Roles & Server-Side RBAC:** Explore `Admin`, `Manager`, and `Staff` permissions enforced server-side with audit-logged denials (`403 Forbidden`).
- **Issue Lifecycle & Validation:** Controlled transitions (`Open → InProgress → Resolved → Closed`), priority/category filtering, comments, and KPI summary.
- **Daily Shift Reports:** Structured shift handoffs with blockers linked to operational tickets.
- **CSV Export with Formula-Injection Defense:** Escapes leading `=`, `+`, `-`, `@` characters to protect spreadsheet users.
- **Security Hardening:** Strict `Content-Security-Policy`, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, fixed-window rate limiting, and HMAC-hashed IP addresses.
- **Systems Analyst Documentation:** See [`docs/ARCHITECTURE.md`](./docs/ARCHITECTURE.md), [`docs/ERD.md`](./docs/ERD.md), [`docs/RBAC_MATRIX.md`](./docs/RBAC_MATRIX.md), and [`docs/DECISIONS.md`](./docs/DECISIONS.md).

## Quickstart

### Option 1: .NET 10 CLI

```bash
git clone https://github.com/peemphetpimolzzz/ops-pulse.git
cd ops-pulse
dotnet run --project src/OpsPulse.Api/OpsPulse.Api.csproj
```

Open `http://localhost:5000` (check console output for exact bound port) and pick a demo role (`Admin`, `Manager`, or `Staff`).

### Option 2: Docker Compose

```bash
docker compose up --build
```

Open `http://localhost:8080`.

## Running Tests

```bash
dotnet test tests/OpsPulse.Api.Tests/OpsPulse.Api.Tests.csproj -c Release
```

Includes end-to-end integration tests covering strict CSP headers, authentication, RBAC enforcement, invalid workflow rejection, immutable audit logs, and CSV formula-injection protection.

## License

MIT — Copyright (c) 2026 Peem Phetpimol (Peemkraft Studio).
