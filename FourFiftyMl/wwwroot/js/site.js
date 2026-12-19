// Four Fifty ml — shared front-end behaviour
(function () {
    "use strict";
    const stack = document.getElementById("toasts");

    window.ffToast = function (msg, kind) {
        if (!stack) return;
        const el = document.createElement("div");
        el.className = "toast-msg" + (kind === "alert" ? " alert" : "");
        const dot = document.createElement("i");
        const span = document.createElement("span");
        span.textContent = msg;
        el.append(dot, span);
        stack.appendChild(el);
        setTimeout(() => el.remove(), 6000);
    };
    document.querySelectorAll(".toast-msg").forEach(el => setTimeout(() => el.remove(), 6000));

    // Copy buttons: <button data-copy="#elementId">
    document.addEventListener("click", e => {
        const btn = e.target.closest("[data-copy]");
        if (!btn) return;
        const src = document.querySelector(btn.dataset.copy);
        const text = src ? (src.value ?? src.textContent) : "";
        const done = () => ffToast("Copied. Paste it in WhatsApp or the ward Facebook group.");
        if (navigator.clipboard) navigator.clipboard.writeText(text).then(done, () => { src.select?.(); });
        else { src.select?.(); document.execCommand("copy"); done(); }
    });

    // Confirm buttons: <button data-confirm="Are you sure?">
    document.addEventListener("submit", e => {
        const btn = e.submitter;
        const msg = btn?.dataset.confirm || e.target.dataset.confirm;
        if (msg && !window.confirm(msg)) e.preventDefault();
    });

    // Share buttons on request cards: <button data-share="message text">
    (function () {
        let pop = null, opener = null;
        const WA = '<svg width="16" height="16" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M20.5 3.5A11 11 0 0 0 3.2 17.3L2 22l4.8-1.2A11 11 0 0 0 20.5 3.5zM12 20a8.9 8.9 0 0 1-4.5-1.2l-.3-.2-2.8.7.8-2.7-.2-.3A8.9 8.9 0 1 1 12 20zm4.9-6.6c-.3-.1-1.6-.8-1.8-.9s-.4-.1-.6.1-.7.9-.8 1-.3.2-.6.1a7.3 7.3 0 0 1-3.6-3.1c-.3-.5.3-.5.8-1.5a.5.5 0 0 0 0-.5l-.8-1.9c-.2-.5-.4-.4-.6-.4h-.5a1 1 0 0 0-.7.3 3 3 0 0 0-.9 2.2 5.1 5.1 0 0 0 1.1 2.7 11.6 11.6 0 0 0 4.5 4c1.7.7 2.3.8 3.1.7a2.6 2.6 0 0 0 1.7-1.2 2.1 2.1 0 0 0 .1-1.2c-.1-.1-.3-.2-.6-.3z"/></svg>';
        const CP = '<svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="9" y="9" width="11" height="11" rx="2"/><path d="M5 15V6a2 2 0 0 1 2-2h9"/></svg>';

        function close() {
            if (!pop) return;
            pop.remove(); pop = null;
            if (opener) { opener.setAttribute("aria-expanded", "false"); opener = null; }
        }
        function open(btn, text) {
            close();
            opener = btn; btn.setAttribute("aria-expanded", "true");
            pop = document.createElement("div");
            pop.className = "share-pop"; pop.setAttribute("role", "dialog"); pop.setAttribute("aria-label", "Share this request");
            const h = document.createElement("h4"); h.textContent = "Share this request";
            const msg = document.createElement("p"); msg.className = "msg"; msg.textContent = text;
            const row = document.createElement("div"); row.className = "row2";
            const wa = document.createElement("a");
            wa.className = "wa"; wa.target = "_blank"; wa.rel = "noopener";
            wa.href = "https://wa.me/?text=" + encodeURIComponent(text);
            wa.innerHTML = WA + " WhatsApp";
            wa.addEventListener("click", () => setTimeout(close, 0));
            const cp = document.createElement("button");
            cp.type = "button"; cp.className = "cp"; cp.innerHTML = CP + " Copy text";
            cp.addEventListener("click", () => {
                const ok = () => ffToast("Copied. Paste it anywhere.");
                if (navigator.clipboard) navigator.clipboard.writeText(text).then(ok, () => ffToast("Press and hold the text to copy it."));
                else ffToast("Press and hold the text to copy it.");
                close();
            });
            row.append(wa, cp);
            pop.append(h, msg, row);
            document.body.appendChild(pop);
            // place near the button: above if there is room, otherwise below
            const r = btn.getBoundingClientRect(), w = pop.offsetWidth, ph = pop.offsetHeight;
            let left = Math.min(Math.max(12, r.right - w), window.innerWidth - w - 12);
            let top = r.top - ph - 8;
            if (top < 12) top = Math.min(r.bottom + 8, window.innerHeight - ph - 12);
            pop.style.left = left + "px"; pop.style.top = Math.max(12, top) + "px";
            wa.focus({ preventScroll: true });
        }

        document.addEventListener("click", e => {
            const btn = e.target.closest("[data-share]");
            if (btn) {
                e.preventDefault();
                const text = btn.dataset.share;
                if (navigator.share && matchMedia("(pointer: coarse)").matches) {
                    navigator.share({ title: "Blood needed", text }).catch(() => { });
                    return;
                }
                if (opener === btn) close(); else open(btn, text);
                return;
            }
            if (pop && !e.target.closest(".share-pop")) close();
        });
        document.addEventListener("keydown", e => { if (e.key === "Escape" && pop) { const b = opener; close(); b && b.focus(); } });
        window.addEventListener("resize", close);
        document.addEventListener("scroll", close, true);
    })();

    // ---------- Real-time notifications (SignalR) ----------
    if (!window.signalR) return;
    const conn = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/notifications")
        .withAutomaticReconnect()
        .build();

    conn.on("alert", a => {
        ffToast(a.title + " — " + a.body, "alert");
        const badge = document.getElementById("alertBadge");
        if (badge) { badge.hidden = false; badge.textContent = (parseInt(badge.textContent || "0", 10) + 1).toString(); }
        document.dispatchEvent(new CustomEvent("ff:alert", { detail: a }));
    });
    conn.on("activity", a => document.dispatchEvent(new CustomEvent("ff:activity", { detail: a })));
    conn.on("request", r => document.dispatchEvent(new CustomEvent("ff:request", { detail: r })));

    window.ffHub = conn;
    conn.start().then(() => {
        const code = document.body.dataset.track;
        if (code) conn.invoke("TrackRequest", code);
        document.dispatchEvent(new Event("ff:hub-ready"));
    }).catch(() => { /* offline: pages still work without live updates */ });
})();