// Aktivitäten: Eintrag neben der Liste, Notiz im Dialog. Ohne Skript und auf dem Handy öffnen dieselben Links ganze Seiten.
(() => {
  "use strict";
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));
  const wurzel = $("[data-chronik]"), seite = $("[data-chronik-seite]"), dialog = $("[data-chronik-fenster]");
  if (!wurzel || !seite || !dialog) return;
  const breit = window.matchMedia("(min-width: 1101px)");
  const hole = async (url) => {
    const r = await fetch(url, { headers: { "X-Requested-With": "fetch" } });
    if (!r.ok || r.redirected) throw 0;
    return r.text();
  };

  // ---------- Eintrag neben der Liste
  let letzte = null, lauf = 0;
  const markiere = (pfad) => $$(".chronik-zeile", wurzel).forEach((a) => {
    const an = pfad !== null && a.pathname === pfad;
    a.classList.toggle("an", an);
    if (an) a.setAttribute("aria-current", "true"); else a.removeAttribute("aria-current");
  });
  const zeige = async (a) => {
    const nr = ++lauf;
    try {
      const html = await hole(a.href);
      if (nr !== lauf) return; // inzwischen wurde etwas anderes geöffnet
      if (a.closest(".chronik-liste")) letzte = a;
      seite.innerHTML = html;
      seite.hidden = false; seite.scrollTop = 0;
      wurzel.classList.add("offen");
      markiere(a.pathname);
      seite.focus({ preventScroll: true });
    } catch { location.href = a.href; }
  };
  const schliesse = () => { lauf++; seite.hidden = true; seite.innerHTML = ""; wurzel.classList.remove("offen"); markiere(null); if (letzte) letzte.focus({ preventScroll: true }); };

  // ---------- Notiz im Dialog
  const fuelle = (html) => { dialog.innerHTML = html; if (window.crmAuswahlfelder) window.crmAuswahlfelder(dialog); };
  const oeffne = async (url) => {
    try { fuelle(await hole(url)); if (!dialog.open) dialog.showModal(); const t = $("textarea", dialog); if (t) t.focus(); }
    catch { location.href = url; }
  };

  document.addEventListener("click", (e) => {
    const zu = e.target.closest("[data-chronik-zu]");
    if (zu && dialog.contains(zu)) { e.preventDefault(); dialog.close(); return; }
    if (zu && seite.contains(zu)) { e.preventDefault(); schliesse(); return; }
    if (!breit.matches || e.ctrlKey || e.metaKey || e.shiftKey || e.button) return;
    const eintrag = e.target.closest("a[data-chronik-eintrag]");
    if (eintrag) { e.preventDefault(); zeige(eintrag); return; }
    const form = e.target.closest("a[data-chronik-dialog]");
    if (form) { e.preventDefault(); oeffne(form.href); }
  });
  document.addEventListener("keydown", (e) => {
    if (e.key === "Escape" && !seite.hidden && !dialog.open && !$("details[open]") && !e.target.closest("input, textarea, .palette-scrim")) schliesse();
  });
  dialog.addEventListener("close", () => { dialog.innerHTML = ""; });
  dialog.addEventListener("keydown", (e) => { if ((e.ctrlKey || e.metaKey) && e.key === "Enter" && e.target.matches("textarea")) e.target.form.requestSubmit(); });
  dialog.addEventListener("submit", async (e) => {
    const f = e.target;
    if (!f.matches("[data-notiz-form]")) return;
    e.preventDefault();
    const knopf = $("button[type=submit]", f), fehler = $("[data-notiz-fehler]", f);
    knopf.disabled = true;
    try {
      const r = await fetch(f.action, { method: "POST", body: new FormData(f), headers: { "X-Requested-With": "fetch" } });
      if (r.status === 422) { fuelle(await r.text()); const x = $(".field-validation-error", dialog); if (x) x.scrollIntoView({ block: "center" }); return; }
      if (!r.ok) throw 0;
      const { url } = await r.json();
      if (url === location.pathname + location.search) location.reload(); else location.href = url;
    } catch { fehler.textContent = T("Das hat nicht geklappt. Bitte noch einmal versuchen."); knopf.disabled = false; }
  });
})();
