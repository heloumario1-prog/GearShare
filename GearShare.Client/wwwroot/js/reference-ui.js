// Warm Studio interaction layer.
// All prices here are non-binding previews; server calculates the actual quote.
(() => {
    "use strict";
    document.addEventListener("DOMContentLoaded", () => {
        const form = document.querySelector("[data-ref-detail-estimate]");
        const display = document.querySelector("[data-ref-estimated-total]");
        if (!form || !display) return;

        const dailyRate = Number(form.dataset.dailyPrice);
        const currency = form.dataset.currency || "";
        const startField = form.querySelector('[name="startDate"]');
        const endField = form.querySelector('[name="endDate"]');
        const quantityField = form.querySelector('[name="quantity"]');
        if (!startField || !endField || !quantityField || !Number.isFinite(dailyRate)) return;

        const dateDay = text => {
            if (!/^\d{4}-\d{2}-\d{2}$/.test(text)) return null;
            const [y, m, d] = text.split("-").map(Number);
            const utc = Date.UTC(y, m - 1, d);
            const test = new Date(utc);
            if (test.getUTCFullYear() !== y || test.getUTCMonth() !== m - 1 ||
                test.getUTCDate() !== d) return null;
            return Math.round(utc / 86400000);
        };

        const update = () => {
            const first = dateDay(startField.value);
            const last = dateDay(endField.value);
            const quantity = Number(quantityField.value);
            if (first === null || last === null) {
                display.textContent = "Select dates";
                return;
            }
            const days = last - first;
            if (days < 1 || days > 90 || !Number.isInteger(quantity) ||
                quantity < 1 || quantity > 100) {
                display.textContent = "Check dates or quantity";
                return;
            }
            const total = days * quantity * dailyRate;
            display.textContent = total.toLocaleString("en-US", {
                minimumFractionDigits: 2,
                maximumFractionDigits: 2
            }) + " " + currency;
        };

        for (const field of [startField, endField, quantityField]) {
            field.addEventListener("input", update);
            field.addEventListener("change", update);
        }
        update();
    });
})();
