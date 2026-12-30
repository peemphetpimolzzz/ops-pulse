const state = {
  user: null,
  users: [],
  activeTab: "tickets",
};

const $ = (id) => document.getElementById(id);

function showBanner(text, kind = "ok") {
  const el = $("banner");
  el.textContent = text;
  el.className = `banner ${kind === "error" ? "banner-error" : "banner-ok"}`;
  el.hidden = false;
  setTimeout(() => { el.hidden = true; }, 4500);
}

async function api(url, opts = {}) {
  const res = await fetch(url, {
    credentials: "same-origin",
    headers: { "Content-Type": "application/json", ...(opts.headers || {}) },
    ...opts,
  });
  if (res.status === 401) {
    state.user = null;
    renderAuth();
    throw new Error("Session expired. Please sign in.");
  }
  const contentType = res.headers.get("content-type") || "";
  if (!res.ok) {
    if (contentType.includes("application/json") || contentType.includes("problem+json")) {
      const data = await res.json();
      throw new Error(data.message || data.title || `Request failed (${res.status})`);
    }
    throw new Error(`Request failed (${res.status})`);
  }
  return contentType.includes("application/json") ? res.json() : res;
}

function el(tag, props = {}, children = []) {
  const node = document.createElement(tag);
  for (const [k, v] of Object.entries(props)) {
    if (k === "className") node.className = v;
    else if (k === "textContent") node.textContent = v;
    else if (k.startsWith("on") && typeof v === "function") node.addEventListener(k.slice(2).toLowerCase(), v);
    else node.setAttribute(k, String(v));
  }
  for (const child of children) {
    node.appendChild(typeof child === "string" ? document.createTextNode(child) : child);
  }
  return node;
}

function renderAuth() {
  const signedIn = Boolean(state.user);
  $("login-view").hidden = signedIn;
  $("app-view").hidden = !signedIn;
  $("logout-btn").hidden = !signedIn;
  $("current-user-label").textContent = signedIn
    ? `${state.user.displayName} (${state.user.role})`
    : "Not signed in";
  if (signedIn) {
    $("audit-tab-btn").hidden = state.user.role !== "Admin";
    $("export-csv-btn").hidden = state.user.role === "Staff";
  }
}

function renderKpis(summary) {
  const grid = $("kpi-grid");
  grid.replaceChildren(
    kpiCard("Open Tickets", summary.openTickets),
    kpiCard("In Progress", summary.inProgressTickets),
    kpiCard("Critical Open", summary.criticalOpenTickets),
    kpiCard("Resolution Rate", `${summary.resolutionRatePercent}%`),
    kpiCard("Daily Reports", summary.totalDailyReports),
  );
}

function kpiCard(label, value) {
  return el("div", { className: "kpi" }, [
    el("div", { className: "kpi-label", textContent: label }),
    el("div", { className: "kpi-val", textContent: String(value) }),
  ]);
}

async function loadAll() {
  const [summary, users] = await Promise.all([
    api("/api/dashboard/summary"),
    api("/api/users"),
  ]);
  state.users = users;
  renderKpis(summary);
  await loadTickets();
  await loadReports();
  if (state.user.role === "Admin" && state.activeTab === "audit") {
    await loadAudit();
  }
}

async function loadTickets() {
  const status = $("filter-status").value;
  const query = status ? `?status=${encodeURIComponent(status)}` : "";
  const tickets = await api(`/api/tickets${query}`);
  const tbody = $("tickets-tbody");
  const rows = tickets.map((t) => {
    const canManage = state.user.role === "Manager" || state.user.role === "Admin";
    const actionCell = el("td");
    if (canManage) {
      const next = t.status === "Open" ? "InProgress" : t.status === "InProgress" ? "Resolved" : t.status === "Resolved" ? "Closed" : "Open";
      actionCell.appendChild(
        el("button", {
          type: "button",
          className: "btn btn-sm",
          textContent: `→ ${next}`,
          onClick: async () => {
            try {
              await api(`/api/tickets/${t.id}/status`, {
                method: "PATCH",
                body: JSON.stringify({ status: next }),
              });
              showBanner(`${t.code} moved to ${next}.`);
              await loadAll();
            } catch (err) {
              showBanner(err.message, "error");
            }
          },
        }),
      );
    } else {
      actionCell.appendChild(el("span", { className: "muted", textContent: "View only" }));
    }

    return el("tr", {}, [
      el("td", { textContent: t.code }),
      el("td", { textContent: t.title }),
      el("td", { textContent: t.category }),
      el("td", {}, [el("span", { className: `pill pill-${t.priority.toLowerCase()}`, textContent: t.priority })]),
      el("td", {}, [el("span", { className: `pill pill-${t.status.toLowerCase()}`, textContent: t.status })]),
      el("td", { textContent: t.assigneeName || "Unassigned" }),
      actionCell,
    ]);
  });
  tbody.replaceChildren(...rows);
}

async function loadReports() {
  const reports = await api("/api/reports");
  const container = $("reports-list");
  const cards = reports.map((r) =>
    el("div", { className: "report-card" }, [
      el("div", {
        className: "report-meta",
        textContent: `${r.reportDate} · ${r.shift} Shift · ${r.department} · by ${r.authorName}`,
      }),
      el("div", { textContent: r.summary }),
      ...(r.blockers ? [el("div", { className: "report-meta", textContent: `Blockers: ${r.blockers}` })] : []),
    ]),
  );
  container.replaceChildren(...cards);
}

async function loadAudit() {
  const logs = await api("/api/audit-logs?limit=100");
  const tbody = $("audit-tbody");
  const rows = logs.map((l) =>
    el("tr", {}, [
      el("td", { textContent: l.createdAt.slice(0, 19).replace("T", " ") }),
      el("td", { textContent: l.actorId }),
      el("td", { textContent: l.actorRole }),
      el("td", { textContent: l.action }),
      el("td", { textContent: `${l.entityType}:${l.entityId}` }),
      el("td", { textContent: l.details }),
    ]),
  );
  tbody.replaceChildren(...rows);
}

function switchTab(name) {
  state.activeTab = name;
  for (const btn of document.querySelectorAll(".tab")) {
    btn.classList.toggle("active", btn.dataset.tab === name);
  }
  $("tab-tickets").hidden = name !== "tickets";
  $("tab-reports").hidden = name !== "reports";
  $("tab-audit").hidden = name !== "audit";
  if (name === "audit" && state.user?.role === "Admin") {
    loadAudit().catch((err) => showBanner(err.message, "error"));
  }
}

document.addEventListener("DOMContentLoaded", async () => {
  const today = new Date().toISOString().slice(0, 10);
  const dateInput = document.querySelector('#report-form input[name="reportDate"]');
  if (dateInput) dateInput.value = today;

  for (const btn of document.querySelectorAll("[data-login-role]")) {
    btn.addEventListener("click", async () => {
      try {
        const res = await api("/api/auth/demo-login", {
          method: "POST",
          body: JSON.stringify({ role: btn.dataset.loginRole }),
        });
        state.user = res.user;
        renderAuth();
        switchTab("tickets");
        await loadAll();
      } catch (err) {
        showBanner(err.message, "error");
      }
    });
  }

  $("logout-btn").addEventListener("click", async () => {
    await fetch("/api/auth/logout", { method: "POST", credentials: "same-origin" });
    state.user = null;
    renderAuth();
  });

  for (const tab of document.querySelectorAll(".tab")) {
    tab.addEventListener("click", () => switchTab(tab.dataset.tab));
  }

  $("filter-status").addEventListener("change", () => loadTickets().catch((e) => showBanner(e.message, "error")));
  $("refresh-audit-btn").addEventListener("click", () => loadAudit().catch((e) => showBanner(e.message, "error")));
  $("export-csv-btn").addEventListener("click", () => {
    window.location.href = "/api/reports/export.csv";
  });

  $("toggle-ticket-form-btn").addEventListener("click", () => {
    $("ticket-form").hidden = !$("ticket-form").hidden;
  });
  $("toggle-report-form-btn").addEventListener("click", () => {
    $("report-form").hidden = !$("report-form").hidden;
  });

  $("ticket-form").addEventListener("submit", async (e) => {
    e.preventDefault();
    const fd = new FormData(e.target);
    try {
      const created = await api("/api/tickets", {
        method: "POST",
        body: JSON.stringify(Object.fromEntries(fd.entries())),
      });
      e.target.reset();
      e.target.hidden = true;
      showBanner(`Created ${created.code}.`);
      await loadAll();
    } catch (err) {
      showBanner(err.message, "error");
    }
  });

  $("report-form").addEventListener("submit", async (e) => {
    e.preventDefault();
    const fd = new FormData(e.target);
    try {
      await api("/api/reports", {
        method: "POST",
        body: JSON.stringify(Object.fromEntries(fd.entries())),
      });
      e.target.reset();
      if (dateInput) dateInput.value = today;
      e.target.hidden = true;
      showBanner("Daily report submitted.");
      await loadAll();
    } catch (err) {
      showBanner(err.message, "error");
    }
  });

  try {
    state.user = await api("/api/auth/me");
    renderAuth();
    await loadAll();
  } catch {
    renderAuth();
  }
});
