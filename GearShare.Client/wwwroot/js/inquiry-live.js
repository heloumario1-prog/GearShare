// Inquiry offers arrive through RabbitMQ and are committed by the Client inbox.
// Poll only while an offer is pending. Reload once on a real database status change.
(() => {
    "use strict";

    const page = document.querySelector("[data-inquiry-live-url]");
    if (!page || page.dataset.inquiryLiveStatus !== "PendingOffer") return;

    const endpoint = page.dataset.inquiryLiveUrl;
    if (!endpoint) return;

    const notice = page.querySelector("[data-inquiry-live-message]");
    let stopped = false;
    let timer = null;
    let currentRequest = null;

    const schedule = (delay) => {
        if (!stopped) timer = window.setTimeout(checkStatus, delay);
    };

    async function checkStatus() {
        if (stopped) return;

        // Background tabs and offline clients do not generate unnecessary requests.
        if (document.visibilityState === "hidden" || !navigator.onLine) {
            schedule(5000);
            return;
        }

        currentRequest = new AbortController();
        const timeout = window.setTimeout(() => currentRequest?.abort(), 10000);
        let nextDelay = 4000;

        try {
            const response = await fetch(endpoint, {
                method: "GET",
                credentials: "same-origin",
                cache: "no-store",
                headers: { "Accept": "application/json" },
                signal: currentRequest.signal
            });

            if (response.status === 401 || response.status === 403 ||
                response.status === 404) {
                stopped = true;
                if (notice) {
                    notice.textContent = "Live updates are unavailable. Sign in again if your session expired.";
                }
                return;
            }

            const contentType = response.headers.get("content-type") || "";
            if (!response.ok || !contentType.includes("application/json")) {
                nextDelay = 8000;
                return;
            }

            const data = await response.json();
            if (typeof data.status !== "string") {
                nextDelay = 8000;
                return;
            }

            if (data.status !== "PendingOffer") {
                stopped = true;
                if (notice) notice.textContent = "Admin has responded. Loading your updated inquiry…";
                // The server renders the authoritative offer details, prices,
                // antiforgery tokens and the correct next-step actions.
                window.location.reload();
                return;
            }
        } catch (error) {
            if (stopped) return;
            // Network interruptions should not break the rental workflow.
            nextDelay = 8000;
        } finally {
            window.clearTimeout(timeout);
            currentRequest = null;
            schedule(nextDelay);
        }
    }

    document.addEventListener("visibilitychange", () => {
        if (!stopped && document.visibilityState === "visible") {
            window.clearTimeout(timer);
            timer = null;
            if (!currentRequest) checkStatus();
        }
    });

    window.addEventListener("online", () => {
        if (!stopped && !currentRequest) {
            window.clearTimeout(timer);
            timer = null;
            checkStatus();
        }
    });

    window.addEventListener("pagehide", () => {
        stopped = true;
        window.clearTimeout(timer);
        currentRequest?.abort();
    }, { once: true });

    schedule(1200);
})();
