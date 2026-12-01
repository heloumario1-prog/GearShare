(() => {
    "use strict";
    const config = document.getElementById("gs-notification-config");
    const badge = document.getElementById("gs-unread-count");
    const host = document.getElementById("gs-notification-toasts");
    if (!config || !badge || !host) return;
    let seen = new Set(), initialized = false, busy = false, queued = false, stopped = false;
    let connection, connecting = false;
    function toast(item) {
        if (!window.bootstrap?.Toast) return;
        const el = document.createElement("div");
        el.className = "toast";
        el.setAttribute("role", "status");
        const header = document.createElement("div");
        header.className = "toast-header";
        const title = document.createElement("strong");
        title.className = "me-auto";
        title.textContent = item.title;
        const close = document.createElement("button");
        close.type = "button"; close.className = "btn-close";
        close.setAttribute("data-bs-dismiss", "toast");
        close.setAttribute("aria-label", "Close");
        header.append(title, close);
        const body = document.createElement("div");
        body.className = "toast-body";
        body.textContent = item.message + " ";
        const link = document.createElement("a");
        link.href = config.dataset.url.replace(/\/Feed(?:\?.*)?$/i, "");
        link.textContent = "Open inbox";
        body.append(link); el.append(header, body); host.append(el);
        const instance = new bootstrap.Toast(el, { delay: 8000 });
        el.addEventListener("hidden.bs.toast", () => { instance.dispose(); el.remove(); }, { once: true });
        instance.show();
    }
    async function refresh() {
        if (stopped) return;
        if (busy) { queued = true; return; }
        busy = true;
        try {
            const response = await fetch(config.dataset.url, { credentials: "same-origin", cache: "no-store", headers: { Accept: "application/json" } });
            if (!response.ok || !response.headers.get("content-type")?.includes("application/json")) return;
            const data = await response.json();
            badge.textContent = data.count > 99 ? "99+" : String(data.count);
            badge.hidden = data.count === 0;
            for (const item of data.items) {
                if (initialized && !seen.has(item.id)) toast(item);
                seen.add(item.id);
            }
            initialized = true;
        } catch { /* next reconciliation recovers */ }
        finally { busy = false; if (queued) { queued = false; refresh(); } }
    }
    let workspaceBusy = false, workspaceQueued = false;
    async function refreshWorkspace() {
        if (workspaceBusy) { workspaceQueued = true; return; }
        if (!/^\/(?:Home(?:\/Index)?|Reservations(?:\/Index)?)?\/?$/i.test(location.pathname)) return;
        const main = document.querySelector("#mainContent");
        if (!main || main.querySelector(".modal.show")) return;
        workspaceBusy = true;
        try {
            const response = await fetch(location.href, { credentials: "same-origin", cache: "no-store" });
            if (!response.ok || response.redirected) return;
            const next = new DOMParser().parseFromString(await response.text(), "text/html").querySelector("#mainContent");
            if (!next || main.querySelector(".modal.show")) return;
            for (const selector of ["[data-dashboard-snapshot]", "[data-dashboard-reservations]", "[data-dashboard-inventory]", "[data-dashboard-stock]", "[data-reservation-results]"]) {
                const oldPart = main.querySelector(selector);
                const newPart = next.querySelector(selector);
                if (oldPart && newPart && !oldPart.contains(document.activeElement) && oldPart.innerHTML !== newPart.innerHTML) oldPart.replaceWith(newPart);
            }
        } catch { /* next notification can retry */ }
        finally { workspaceBusy = false; if (workspaceQueued) { workspaceQueued = false; refreshWorkspace(); } }
    }
    async function connect() {
        if (stopped || connecting || !window.signalR) return;
        if (!connection) {
            connection = new signalR.HubConnectionBuilder().withUrl("/hubs/staff-notifications").withAutomaticReconnect().build();
            connection.on("StaffNotificationChanged", () => { refresh(); refreshWorkspace(); });
            connection.onreconnected(() => { refresh(); refreshWorkspace(); });
        }
        if (connection.state !== "Disconnected") return;
        connecting = true;
        try { await connection.start(); await refresh(); await refreshWorkspace(); }
        catch { /* timer retries */ }
        finally { connecting = false; if (stopped) connection.stop().catch(() => {}); }
    }
    refresh(); connect();
    const timer = setInterval(() => { refresh(); connect(); refreshWorkspace(); }, 10000);
    window.addEventListener("online", () => { refresh(); connect(); refreshWorkspace(); });
    window.addEventListener("pagehide", () => { stopped = true; clearInterval(timer); connection?.stop().catch(() => {}); }, { once: true });
})();
