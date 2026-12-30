# RBAC Permission Matrix

All permissions are enforced **server-side** on every API request. Unauthorized attempts return `403 Forbidden` and append an `rbac_denied` entry to `audit_logs`.

| Endpoint | Method | Public | Staff | Manager | Admin |
|---|---|---|---|---|---|
| `/api/health` | `GET` | Allow | Allow | Allow | Allow |
| `/api/auth/demo-login` | `POST` | Allow | Allow | Allow | Allow |
| `/api/auth/me` | `GET` | 401 | Allow | Allow | Allow |
| `/api/dashboard/summary` | `GET` | 401 | Allow | Allow | Allow |
| `/api/tickets` | `GET` | 401 | Allow | Allow | Allow |
| `/api/tickets` | `POST` | 401 | Allow | Allow | Allow |
| `/api/tickets/{id}/comments` | `POST` | 401 | Allow | Allow | Allow |
| `/api/tickets/{id}/status` | `PATCH` | 401 | **403** | Allow | Allow |
| `/api/tickets/{id}/assign` | `PATCH` | 401 | **403** | Allow | Allow |
| `/api/reports` | `GET`/`POST` | 401 | Allow | Allow | Allow |
| `/api/reports/export.csv` | `GET` | 401 | **403** | Allow | Allow |
| `/api/audit-logs` | `GET` | 401 | **403** | **403** | Allow |
| `/api/users/{id}/role` | `PATCH` | 401 | **403** | **403** | Allow |

## Ticket Status Transition Rules

- `Open` → `InProgress`, `Closed`
- `InProgress` → `Resolved`, `Open`, `Closed`
- `Resolved` → `Closed`, `InProgress`
- `Closed` → `Open`
