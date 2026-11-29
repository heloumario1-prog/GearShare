// Light, authenticated polling of the Client database. RabbitMQ/SQL remain
// authoritative; refresh only when customer-visible server state changes.
(() => {
    "use strict";

    const detail = document.querySelector("[data-inquiry-live-url]");
    const history = document.querySelector("[data-inquiry-history-url]");
    if (!detail && !history) return;

    const endpoint = detail?.dataset.inquiryLiveUrl ||
        history?.dataset.inquiryHistoryUrl;
    if (!endpoint) return;

    const statusMessage = detail?.querySelector("[data-inquiry-live-message]") ||
        document.querySelector("[data-inquiry-history-message]");
    const originalVersion = detail?.dataset.inquiryLiveVersion || "";
    const originalOfferExpired = detail?.dataset.inquiryOfferExpired === "true";
    const originalHistory = new Map(
        Array.from(document.querySelectorAll("[data-inquiry-id]"))
            .map(row => [
                (row.dataset.inquiryId || "").toLowerCase(),
                row.dataset.inquiryStatus || ""
            ])
            .filter(([id]) => !!id)
    );

    let stopped = false;
    let pending = null;
    let timer = null;
    let delay = 4000;
    let editing = false;
    let updateWaiting = false;

    // Avoid discarding notes or other unsaved user input when an event arrives.
    document.addEventListener("input", event => {
        if (detail && event.target.closest("form") &&
            event.target.matches("input:not([type=hidden]), textarea, select")) {
            editing = true;
        }
    });

    function updateMessage(text) {
        if (statusMessage) statusMessage.textContent = text;
    }

    function showUpdateAction() {
        if (updateWaiting) return;
        updateWaiting = true;
        updateMessage("A newer status is available. Your unsaved form changes have been preserved.");

        if (!statusMessage) return;
        const button = document.createElement("button");
        button.type = "button";
        button.className = "btn btn-outline-primary btn-sm ms-2";
        button.textContent = "Show latest update";
        button.addEventListener("click", () => window.location.reload());
        statusMessage.append(" ", button);
    }

    function hasHistoryChanged(data) {
        if (!Array.isArray(data.inquiries)) return false;
        if (data.inquiries.length !== originalHistory.size) return true;
        return data.inquiries.some(item =>
            typeof item.id !== "string" ||
            !originalHistory.has(item.id.toLowerCase()) ||
            originalHistory.get(item.id.toLowerCase()) !== item.status);
    }

    function schedule() {
        if (!stopped && !updateWaiting) {
            timer = window.setTimeout(check, delay);
        }
    }

    async function check() {
        if (stopped || updateWaiting || pending) return;
        if (document.visibilityState === "hidden" || !navigator.onLine) {
            schedule();
            return;
        }

        pending = new AbortController();
        const activeRequest = pending;
        const timeout = window.setTimeout(() => activeRequest.abort(), 10000);

        try {
            const response = await fetch(endpoint, {
                credentials: "same-origin",
                method: "GET",
                cache: "no-store",
                headers: { Accept: "application/json" },
                signal: activeRequest.signal
            });

            if (response.status === 401 || response.status === 403 ||
                response.status === 404) {
                stopped = true;
                updateMessage("Live updates unavailable. You may need to sign in again.");
                return;
            }

            if (!response.ok ||
                !(response.headers.get("content-type") || "")
                    .includes("application/json")) {
                delay = 9000;
                return;
            }

            const data = await response.json();
            const changed = detail
                ? ((typeof data.version === "string" &&
                    data.version !== originalVersion) ||
                   (typeof data.offerExpired === "boolean" &&
                    data.offerExpired !== originalOfferExpired))
                : hasHistoryChanged(data);

            delay = 4000;

            if (changed) {
                if (editing) {
                    showUpdateAction();
                } else {
                    stopped = true;
                    updateMessage("Rental details updated. Loading the latest status…");
                    window.location.reload();
                }
            }
        } catch {
            if (!stopped) delay = 9000;
        } finally {
            window.clearTimeout(timeout);
            if (pending === activeRequest) pending = null;
            schedule();
        }
    }

    function checkNow() {
        if (!stopped && !updateWaiting && !pending) {
            window.clearTimeout(timer);
            timer = null;
            check();
        }
    }

    document.addEventListener("visibilitychange", () => {
        if (document.visibilityState === "visible") checkNow();
    });
    window.addEventListener("online", checkNow);
    window.addEventListener("pagehide", () => {
        stopped = true;
        window.clearTimeout(timer);
        pending?.abort();
    }, { once: true });

    timer = window.setTimeout(check, 1200);
})();
