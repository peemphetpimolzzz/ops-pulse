# Entity-Relationship Diagram (ERD)

```mermaid
erDiagram
  USERS ||--o{ ISSUE_TICKETS : reports
  USERS ||--o{ ISSUE_TICKETS : assigned_to
  USERS ||--o{ TICKET_COMMENTS : writes
  USERS ||--o{ DAILY_REPORTS : submits
  ISSUE_TICKETS ||--o{ TICKET_COMMENTS : has

  USERS {
    text id PK
    text display_name
    text email UK
    text role
    text department
  }
  ISSUE_TICKETS {
    text id PK
    text code UK
    text title
    text description
    text category
    text priority
    text status
    text department
    text reporter_id FK
    text assignee_id FK
    text created_at
    text updated_at
  }
  TICKET_COMMENTS {
    text id PK
    text ticket_id FK
    text author_id FK
    text body
    text created_at
  }
  DAILY_REPORTS {
    text id PK
    text report_date
    text shift
    text department
    text summary
    text blockers
    text author_id FK
    text created_at
  }
  AUDIT_LOGS {
    integer id PK
    text actor_id
    text actor_role
    text action
    text entity_type
    text entity_id
    text details
    text ip_hash
    text created_at
  }
```

## PostgreSQL Portability DDL

The default runtime uses SQLite in WAL mode for zero-setup demos. To adapt for PostgreSQL:

```sql
CREATE TABLE users (
  id TEXT PRIMARY KEY,
  display_name TEXT NOT NULL,
  email TEXT NOT NULL UNIQUE,
  role TEXT NOT NULL,
  department TEXT NOT NULL
);

CREATE TABLE issue_tickets (
  id TEXT PRIMARY KEY,
  code TEXT NOT NULL UNIQUE,
  title TEXT NOT NULL,
  description TEXT NOT NULL,
  category TEXT NOT NULL,
  priority TEXT NOT NULL,
  status TEXT NOT NULL,
  department TEXT NOT NULL,
  reporter_id TEXT NOT NULL REFERENCES users(id),
  assignee_id TEXT REFERENCES users(id),
  created_at TIMESTAMPTZ NOT NULL,
  updated_at TIMESTAMPTZ NOT NULL
);

CREATE TABLE audit_logs (
  id BIGSERIAL PRIMARY KEY,
  actor_id TEXT NOT NULL,
  actor_role TEXT NOT NULL,
  action TEXT NOT NULL,
  entity_type TEXT NOT NULL,
  entity_id TEXT NOT NULL,
  details TEXT NOT NULL,
  ip_hash TEXT NOT NULL,
  created_at TIMESTAMPTZ NOT NULL
);
```
