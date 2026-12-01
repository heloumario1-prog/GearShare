// GearShare Admin progressive enhancements.
// Pages remain fully functional with standard MVC navigation and no JavaScript.
(() => {
    "use strict";
    document.addEventListener("DOMContentLoaded", () => {
        const refreshButton = document.querySelector("[data-dashboard-refresh]");
        if (!refreshButton) return;

        const status = document.querySelector("[data-dashboard-status]");
        const sectionSelectors = [
            "[data-dashboard-snapshot]",
            "[data-dashboard-reservations]",
            "[data-dashboard-inventory]",
            "[data-dashboard-stock]"
        ];

        refreshButton.addEventListener("click", async () => {
            refreshButton.disabled = true;
            if (status) status.textContent = "Refreshing inventory…";

            try {
                const response = await fetch(window.location.href, {
                    credentials: "same-origin",
                    headers: { "Accept": "text/html" },
                    cache: "no-store"
                });
                if (!response.ok) throw new Error("Inventory refresh failed");
                const html = await response.text();
                const parsed = new DOMParser().parseFromString(html, "text/html");

                const updates = sectionSelectors.map(selector => {
                    const current = document.querySelector(selector);
                    const next = parsed.querySelector(selector);
                    if (!current || !next) throw new Error("Missing dashboard section");
                    return { current, html: next.innerHTML };
                });

                for (const section of updates) section.current.innerHTML = section.html;
                if (status) {
                    status.textContent = "Inventory updated at " +
                        new Intl.DateTimeFormat(undefined, {
                            hour: "2-digit", minute: "2-digit", timeZone: "Asia/Beirut"
                        }).format(new Date()) + " (Lebanon time)";
                }
            } catch {
                if (status) status.textContent = "Could not refresh the dashboard. Reload the page to try again.";
            } finally {
                refreshButton.disabled = false;
            }
        });
    });
})();
