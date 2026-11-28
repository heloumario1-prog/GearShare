// GearShare Cinema Edition: ambient visual motion and nav behavior.
// Everything here is decorative. Without JavaScript, all links, forms and text remain usable.
(() => {
    "use strict";

    const header = document.querySelector(".gs-cinema-header");
    const hero = document.querySelector(".gs-cinema-hero");
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)");

    if (header) {
        const reflectScroll = () => {
            header.classList.toggle("is-scrolled", window.scrollY > 28);
        };
        window.addEventListener("scroll", reflectScroll, { passive: true });
        reflectScroll();
    }

    if (!hero || reducedMotion.matches) return;

    const camera = hero.querySelector(".gs-cinema-hero-camera");
    const statement = hero.querySelector(".gs-cinema-statement");
    if (!camera || !statement) return;

    let frame = 0;
    let targetX = 0;
    let targetY = 0;

    const move = event => {
        if (window.innerWidth < 992 || event.pointerType === "touch") return;
        const bounds = hero.getBoundingClientRect();
        if (!bounds.width || !bounds.height) return;

        targetX = (event.clientX - bounds.left) / bounds.width - .5;
        targetY = (event.clientY - bounds.top) / bounds.height - .5;

        if (frame) return;
        frame = window.requestAnimationFrame(() => {
            camera.style.transform = `translate3d(${targetX * -17}px, ${targetY * -10}px, 0) scale(1.015)`;
            statement.style.transform = `translate3d(${targetX * 11}px, ${targetY * 7}px, 0)`;
            frame = 0;
        });
    };

    const reset = () => {
        camera.style.transform = "";
        statement.style.transform = "";
    };

    hero.addEventListener("pointermove", move, { passive: true });
    hero.addEventListener("pointerleave", reset);
    reducedMotion.addEventListener?.("change", event => {
        if (event.matches) reset();
    });
})();
