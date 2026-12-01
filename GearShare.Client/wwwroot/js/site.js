// GearShare progressive enhancements.
// All navigation, catalogue filtering and rental forms continue working without JS.
(() => {
    "use strict";

    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    let revealObserver;

    // Scroll-reveal is disabled: hiding equipment cards until they scroll into
    // view made the catalogue look empty in long pages, printouts and
    // screenshots, and added motion without helping users.
    const scrollReveal = false;

    function revealWithin(root = document) {
        if (!scrollReveal || reducedMotion || !("IntersectionObserver" in window)) return;

        if (!revealObserver) {
            revealObserver = new IntersectionObserver((entries, observer) => {
                for (const entry of entries) {
                    if (!entry.isIntersecting) continue;
                    entry.target.classList.add("gs-reveal-visible");
                    observer.unobserve(entry.target);
                }
            }, { rootMargin: "0px 0px 45px 0px", threshold: 0.06 });
        }

        for (const item of root.querySelectorAll(
            ".gs-cinema-product-card, .gs-cinema-featured-item, .gs-ref-product-card, .gs-product-card, .gs-market-guide-grid article, .gs-showcase-main, .gs-showcase-mini")) {
            if (item.dataset.revealEnhanced === "true") continue;
            item.dataset.revealEnhanced = "true";
            item.classList.add("gs-reveal-pending");
            revealObserver.observe(item);
        }
    }

    function enhanceCatalogue() {
        const form = document.querySelector("[data-catalog-form]");
        const results = document.querySelector("[data-catalog-results]");
        const summary = document.querySelector("[data-catalog-summary]");
        const categoryNav = document.querySelector("[data-catalog-categories]");
        if (!form || !results || !summary) return;

        const searchInput = form.querySelector('input[name="search"]');
        const categoryInput = form.querySelector('select[name="categoryId"]');
        if (!searchInput || !categoryInput) return;

        const status = document.createElement("span");
        status.className = "gs-catalog-live-status";
        status.setAttribute("role", "status");
        status.setAttribute("aria-live", "polite");
        categoryNav?.after(status);

        let debounceHandle;
        let pendingRequest;
        let generation = 0;

        function buildUrl() {
            const address = new URL(form.action || window.location.pathname, location.origin);
            const search = searchInput.value.trim();
            if (search) address.searchParams.set("search", search);
            const categoryId = categoryInput.value;
            if (categoryId) address.searchParams.set("categoryId", categoryId);
            return address;
        }

        function updateChips() {
            if (!categoryNav) return;
            for (const chip of categoryNav.querySelectorAll("[data-catalog-chip]")) {
                const selected = (chip.dataset.categoryId || "") === categoryInput.value;
                chip.classList.toggle("is-active", selected);
                if (selected) chip.setAttribute("aria-current", "page");
                else chip.removeAttribute("aria-current");
                const target = new URL(chip.href, location.origin);
                const search = searchInput.value.trim();
                if (search) target.searchParams.set("search", search);
                else target.searchParams.delete("search");
                chip.href = target.pathname + target.search;
            }
        }

        async function loadResults() {
            clearTimeout(debounceHandle);
            if (searchInput.value.length > 100) return;

            const address = buildUrl();
            const thisGeneration = ++generation;
            pendingRequest?.abort();
            const controller = new AbortController();
            pendingRequest = controller;
            results.setAttribute("aria-busy", "true");
            status.textContent = "Updating equipment…";
            updateChips();

            try {
                const response = await fetch(address.toString(), {
                    credentials: "same-origin",
                    headers: { "Accept": "text/html" },
                    signal: controller.signal
                });
                if (!response.ok) throw new Error("Catalogue request failed");

                const html = await response.text();
                if (thisGeneration !== generation) return;
                const parsed = new DOMParser().parseFromString(html, "text/html");
                const nextResults = parsed.querySelector("[data-catalog-results]");
                const nextSummary = parsed.querySelector("[data-catalog-summary]");
                if (!nextResults || !nextSummary) throw new Error("Catalogue markup not found");

                results.innerHTML = nextResults.innerHTML;
                summary.innerHTML = nextSummary.innerHTML;
                history.replaceState(history.state, "", address.pathname + address.search);
                revealWithin(results);
                status.textContent = "Equipment results updated.";
            } catch (error) {
                if (error.name === "AbortError") return;
                status.textContent = "Live search unavailable. Press Search to load the results.";
            } finally {
                if (thisGeneration === generation) {
                    results.removeAttribute("aria-busy");
                    pendingRequest = null;
                }
            }
        }

        searchInput.addEventListener("input", () => {
            clearTimeout(debounceHandle);
            debounceHandle = window.setTimeout(loadResults, 330);
        });
        categoryInput.addEventListener("change", loadResults);
        form.addEventListener("submit", event => {
            event.preventDefault();
            loadResults();
        });
        categoryNav?.addEventListener("click", event => {
            const chip = event.target.closest("[data-catalog-chip]");
            if (!chip) return;
            event.preventDefault();
            categoryInput.value = chip.dataset.categoryId || "";
            loadResults();
        });
        updateChips();
    }

    document.addEventListener("DOMContentLoaded", () => {
        enhanceCatalogue();
        revealWithin();
    });
})();


// Presentation enhancements: catalog filtering and rental contracts stay server-owned.
(() => {
    "use strict";
    const home = document.querySelector("[data-home-search]");
    if (home) {
        home.addEventListener("submit", () => {
            const from = home.querySelector("[data-home-from]")?.value || "";
            const to = home.querySelector("[data-home-to]")?.value || "";
            if (/^\d{4}-\d{2}-\d{2}$/.test(from) && /^\d{4}-\d{2}-\d{2}$/.test(to) && to > from) {
                try {
                    sessionStorage.setItem("gearshare.rentalDates", JSON.stringify({from, to}));
                } catch { /* optional local convenience only */ }
            }
        });
    }
    const rentalStart = document.getElementById("StartDate");
    const rentalEnd = document.getElementById("EndDate");
    if (rentalStart && rentalEnd && !rentalStart.value && !rentalEnd.value) {
        try {
            const dates = JSON.parse(sessionStorage.getItem("gearshare.rentalDates") || "null");
            if (dates && /^\d{4}-\d{2}-\d{2}$/.test(dates.from) &&
                /^\d{4}-\d{2}-\d{2}$/.test(dates.to) && dates.to > dates.from) {
                rentalStart.value = dates.from;
                rentalEnd.value = dates.to;
                rentalStart.dispatchEvent(new Event("change", { bubbles: true }));
                rentalEnd.dispatchEvent(new Event("change", { bubbles: true }));
            }
        } catch { /* optional local convenience only */ }
    }
    const filters = document.querySelector("[data-inquiry-filters]");
    if (filters) {
        const rows = Array.from(document.querySelectorAll("[data-inquiry-status]"));
        const empty = document.querySelector("[data-inquiry-filter-empty]");
        filters.addEventListener("click", event => {
            const button = event.target.closest("[data-inquiry-filter]");
            if (!button) return;
            const filter = button.dataset.inquiryFilter;
            let visible = 0;
            for (const row of rows) {
                const status = row.dataset.inquiryStatus || "";
                const isClosed = /^(Withdrawn|OfferDeclined|Cancelled|Rejected|BookingRejected|Expired|Returned)$/.test(status);
                const show = filter === "all" || (filter === "ready" && status === "OfferReady") ||
                    (filter === "active" && !isClosed && status !== "OfferReady") ||
                    (filter === "closed" && isClosed);
                row.hidden = !show;
                if (show) visible++;
            }
            for (const element of filters.querySelectorAll("[data-inquiry-filter]")) {
                const selected = element === button;
                element.classList.toggle("active", selected);
                element.setAttribute("aria-pressed", String(selected));
            }
            if (empty) empty.hidden = visible !== 0;
        });
    }
    const countdowns = Array.from(document.querySelectorAll("[data-utc-countdown]"));
    if (countdowns.length) {
        const format = remaining => {
            if (remaining <= 0) return "Deadline reached";
            const seconds = Math.floor(remaining / 1000);
            const hours = Math.floor(seconds / 3600);
            const minutes = Math.floor((seconds % 3600) / 60);
            return hours > 0 ? hours + "h " + String(minutes).padStart(2, "0") + "m" :
                minutes + "m " + String(seconds % 60).padStart(2, "0") + "s";
        };
        const render = () => {
            for (const element of countdowns) {
                const expiry = Date.parse(element.dataset.utcCountdown || "");
                element.textContent = Number.isFinite(expiry) ? format(expiry - Date.now()) : "See deadline below";
            }
        };
        render();
        const timer = window.setInterval(render, 1000);
        window.addEventListener("pagehide", () => window.clearInterval(timer), { once: true });
    }
})();

// Light/dark theme toggle (Client only). The saved choice is applied in the
// layout <head> before paint; this wires the header button.
(() => {
    "use strict";
    const root = document.documentElement;
    function apply(theme) {
        root.setAttribute("data-theme", theme);
        const meta = document.querySelector('meta[name="theme-color"]');
        if (meta) meta.setAttribute("content", theme === "light" ? "#f5f4f0" : "#0e0f11");
        for (const button of document.querySelectorAll("[data-theme-toggle]")) {
            button.setAttribute("aria-pressed", String(theme === "light"));
            button.setAttribute("aria-label", theme === "light" ? "Switch to dark theme" : "Switch to light theme");
        }
    }
    apply(root.getAttribute("data-theme") === "light" ? "light" : "dark");
    document.addEventListener("click", event => {
        const button = event.target.closest("[data-theme-toggle]");
        if (!button) return;
        const next = root.getAttribute("data-theme") === "light" ? "dark" : "light";
        apply(next);
        try { localStorage.setItem("gs-theme", next); } catch { /* not saved; still applied */ }
    });
})();