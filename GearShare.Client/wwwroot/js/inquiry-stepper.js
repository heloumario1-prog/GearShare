// Progressive enhancement of server-rendered inquiry details.
// All original forms, validation, anti-forgery tokens and message state remain intact.
(() => {
    "use strict";

    const root = document.querySelector(".gs-inquiry-detail[data-inquiry-current-stage]");
    if (!root) return;

    const nav = root.querySelector("[data-inquiry-stage-nav]");
    const requestStart = root.querySelector(".gs-request-summary");
    const offerStart = root.querySelector("#offerSection");
    const bookingStart = root.querySelector("#bookingSection");
    const nextStep = root.querySelector(".gs-next-step");
    if (!nav || !requestStart || !offerStart || !bookingStart || !nextStep) return;

    const originalChildren = Array.from(root.children);
    const requestIndex = originalChildren.indexOf(requestStart);
    const offerIndex = originalChildren.indexOf(offerStart);
    const bookingIndex = originalChildren.indexOf(bookingStart);

    if (requestIndex < 0 || offerIndex <= requestIndex ||
        bookingIndex <= offerIndex) return;

    const titles = [
        "Your request",
        "Admin's offer",
        "Booking confirmation",
        "Payment",
        "Pickup & return"
    ];

    const container = document.createElement("div");
    container.className = "gs-stage-panels";
    container.setAttribute("data-stage-panels", "");

    const panels = titles.map((title, index) => {
        const number = index + 1;
        const panel = document.createElement("section");
        panel.className = "gs-stage-panel";
        panel.id = "gs-stage-panel-" + number;
        panel.setAttribute("aria-labelledby", "gs-stage-tab-" + number);
        panel.setAttribute("role", "region");
        panel.dataset.stagePanel = String(number);

        const heading = document.createElement("div");
        heading.className = "gs-stage-panel-heading";
        const eyebrow = document.createElement("span");
        eyebrow.className = "gs-section-kicker";
        eyebrow.textContent = "STEP " + String(number).padStart(2, "0") + " / 05";
        const headingTitle = document.createElement("h2");
        headingTitle.textContent = title;
        heading.append(eyebrow, headingTitle);
        panel.append(heading);

        container.append(panel);
        return panel;
    });

    // Keep the top status, next-step prompt and live notification visible.
    // Group the existing page nodes; do not duplicate buttons or forms.
    const moveRange = (from, to, destination) => {
        originalChildren.slice(from, to).forEach(node => destination.append(node));
    };
    moveRange(requestIndex, offerIndex, panels[0]);
    moveRange(offerIndex, bookingIndex, panels[1]);
    moveRange(bookingIndex, originalChildren.length, panels[2]);

    // The booking information, payment actions and pickup tracking were
    // rendered together in one card. Separate their original DOM nodes.
    const bookingHeading = panels[2].querySelector("#bookingSection");
    const bookingCard = bookingHeading?.nextElementSibling;
    if (bookingCard?.classList.contains("card")) {
        const originalBody = bookingCard.querySelector(":scope > .card-body");

        if (originalBody) {
            const children = Array.from(originalBody.children);
            const findHeadingIndex = text => children.findIndex(node =>
                node.tagName === "H4" &&
                node.textContent.trim() === text);

            const paymentIndex = findHeadingIndex("Payment Deadline");
            const cancellationIndex = findHeadingIndex("Booking Cancellation");
            const pickupIndex = findHeadingIndex("Equipment Rental Tracking");

            const buildCard = nodes => {
                const card = document.createElement("div");
                card.className = "card shadow-sm gs-stage-content-card mb-4";
                const body = document.createElement("div");
                body.className = "card-body";
                nodes.forEach(node => body.append(node));
                card.append(body);
                return card;
            };

            if (paymentIndex >= 0 && cancellationIndex > paymentIndex) {
                const paymentNodes = children.slice(paymentIndex, cancellationIndex);
                panels[3].append(buildCard(paymentNodes));
            }

            if (pickupIndex >= 0) {
                // Include the original tracking table, status and completion
                // messages. Cancellation stays with booking actions in Step 3.
                const pickupNodes = children.slice(pickupIndex);
                panels[4].append(buildCard(pickupNodes));
            }
        }
    }

    if (!panels[3].querySelector(".gs-stage-content-card")) {
        const note = document.createElement("p");
        note.className = "gs-stage-pending-notice";
        note.textContent = "Payment details will appear after Admin confirms your booking.";
        panels[3].append(note);
    }
    if (!panels[4].querySelector(".gs-stage-content-card")) {
        const note = document.createElement("p");
        note.className = "gs-stage-pending-notice";
        note.textContent = "Pickup and return updates will appear after Admin confirms payment.";
        panels[4].append(note);
    }

    nextStep.after(container);

    const links = Array.from(nav.querySelectorAll("[data-inquiry-stage]"));
    let active = Math.max(1, Math.min(5, Number(root.dataset.inquiryCurrentStage) || 1));

    function selectStage(number, scroll = false) {
        if (!Number.isInteger(number) || number < 1 || number > 5) return;
        active = number;
        panels.forEach((panel, i) => {
            panel.hidden = i !== number - 1;
        });
        links.forEach(link => {
            const selected = Number(link.dataset.inquiryStage) === number;
            link.classList.toggle("is-selected", selected);
            if (selected) link.setAttribute("aria-current", "step");
            else link.removeAttribute("aria-current");
        });
        if (scroll) {
            panels[number - 1].scrollIntoView({
                block: "start",
                behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches
                    ? "instant"
                    : "smooth"
            });
        }
    }

    nav.addEventListener("click", event => {
        const link = event.target.closest("[data-inquiry-stage]");
        if (!link || !nav.contains(link)) return;
        event.preventDefault();
        selectStage(Number(link.dataset.inquiryStage), true);
    });

    // Existing offer/payment deadline buttons now open the appropriate panel
    // before scrolling to their target.
    root.addEventListener("click", event => {
        const link = event.target.closest('a[href^="#"]');
        if (!link || nav.contains(link)) return;
        const hash = link.getAttribute("href");
        if (!hash || hash.length < 2) return;
        const destination = document.getElementById(hash.substring(1));
        if (!destination || !root.contains(destination)) return;
        const panel = destination.closest("[data-stage-panel]");
        if (!panel) return;
        event.preventDefault();
        selectStage(Number(panel.dataset.stagePanel), false);
        destination.scrollIntoView({ block: "start", behavior: "smooth" });
    });

    nav.addEventListener("keydown", event => {
        const index = links.indexOf(document.activeElement);
        if (index < 0) return;
        let destination = index;
        if (event.key === "ArrowRight") destination = (index + 1) % links.length;
        else if (event.key === "ArrowLeft") destination = (index + links.length - 1) % links.length;
        else if (event.key === "Home") destination = 0;
        else if (event.key === "End") destination = links.length - 1;
        else return;
        event.preventDefault();
        links[destination].focus();
        selectStage(destination + 1, false);
    });

    root.classList.add("gs-stage-enhanced");
    const target = location.hash
        ? document.getElementById(location.hash.substring(1))
        : null;
    const deepLinkedPanel = target?.closest("[data-stage-panel]");
    if (deepLinkedPanel) {
        selectStage(Number(deepLinkedPanel.dataset.stagePanel), false);
    } else {
        selectStage(active, false);
    }
})();