// App und Telefone: Telefon neben der Liste, Dialog mit QR-Code und Code zum Freischalten.
(() => {
  "use strict";
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));
  if (!$("[data-telefone]")) return;
  const seite = $("[data-telefon-seite]"), dialog = $("[data-telefon-dialog]");
  const breit = window.matchMedia("(min-width: 1101px)");
  const hole = async (url) => {
    const r = await fetch(url, { headers: { "X-Requested-With": "fetch" } });
    if (!r.ok || r.redirected) throw 0;
    return r;
  };

  // ---------- Telefon neben der Liste
  let lauf = 0;
  const zeigen = async (zeile) => {
    const url = zeile.dataset.telefon;
    if (!breit.matches) { location.href = url; return; }
    const nr = ++lauf;
    try {
      const html = await (await hole(url)).text();
      if (nr !== lauf) return;
      seite.innerHTML = html; seite.hidden = false; seite.scrollTop = 0;
      seite.closest(".chronik").classList.add("offen");
      $$("[data-telefon]").forEach((z) => z.classList.toggle("an", z === zeile));
      seite.focus({ preventScroll: true });
    } catch { location.href = url; }
  };
  const schliessen = () => {
    lauf++; seite.hidden = true; seite.innerHTML = "";
    seite.closest(".chronik").classList.remove("offen");
    const z = $("[data-telefon].an"); if (z) { z.classList.remove("an"); $("a", z).focus({ preventScroll: true }); }
  };

  // ---------- Code: anfordern, Zeit herunterzählen, auf das Telefon warten
  let uhr = 0, frage = 0, aktuell = 0;
  const anhalten = () => { clearInterval(uhr); clearInterval(frage); aktuell++; };
  const codeHolen = async (f) => {
    anhalten();
    const nr = aktuell, w = f.closest("[data-telefon-formular]");
    const frist = $("[data-telefon-frist]", w), warten = $("[data-telefon-warten]", w), neuer = $("[data-telefon-neuer]", w), kopieren = $("[data-telefon-kopieren]", w);
    const ziffern = $("[data-telefon-ziffern]", w), felder = $$("span", ziffern);
    const zeige = (code) => { felder.forEach((x, i) => { x.textContent = code[i] || ""; }); ziffern.classList.toggle("leer", !code); if (code) ziffern.setAttribute("aria-label", code.split("").join(" ")); else ziffern.removeAttribute("aria-label"); };
    zeige(""); kopieren.hidden = warten.hidden = neuer.hidden = true; warten.classList.remove("fertig");
    if (!f.person.value) { frist.textContent = T("Der Code erscheint, sobald eine Person gewählt ist."); return; }
    let d;
    try {
      const r = await fetch(f.action, { method: "POST", body: new FormData(f), headers: { "X-Requested-With": "fetch" } });
      if (!r.ok) throw 0;
      d = await r.json();
    } catch { if (nr === aktuell) { frist.textContent = T("Das hat nicht geklappt. Bitte noch einmal versuchen."); neuer.hidden = false; } return; }
    if (nr !== aktuell) return;
    zeige(d.code); kopieren.hidden = warten.hidden = neuer.hidden = false;
    kopieren.onclick = async () => { try { await navigator.clipboard.writeText(d.code); kopieren.textContent = T("Kopiert"); setTimeout(() => { kopieren.textContent = T("Kopieren"); }, 1500); } catch { /* dann von Hand */ } };
    const ende = Date.now() + d.sekunden * 1000;
    const tick = () => {
      const s = Math.max(0, Math.round((ende - Date.now()) / 1000));
      if (s > 0) { frist.textContent = T("Noch {0} gültig, nur einmal verwendbar", `${Math.floor(s / 60)}:${String(s % 60).padStart(2, "0")}`); return; }
      anhalten(); zeige(""); frist.textContent = T("Der Code ist abgelaufen."); kopieren.hidden = warten.hidden = true;
    };
    tick(); uhr = setInterval(tick, 1000);
    frage = setInterval(async () => {
      try {
        const x = await (await hole(`/telefone/code/${d.id}`)).json();
        if (nr !== aktuell || !x.fertig) return;
        anhalten(); zeige(""); kopieren.hidden = neuer.hidden = true;
        frist.textContent = T("Der Code ist verbraucht.");
        warten.classList.add("fertig"); $("use", warten).setAttribute("href", "#i-check"); $("span", warten).textContent = x.text;
        w.dataset.fertig = "1";
      } catch { /* nächster Versuch in drei Sekunden */ }
    }, 3000);
  };
  const dialogAuf = async (url) => {
    try { dialog.innerHTML = await (await hole(url)).text(); dialog.showModal(); }
    catch { location.href = url; }
  };

  document.addEventListener("click", (e) => {
    const t = e.target;
    if (t.closest("[data-telefon-neu]") && dialog && !e.ctrlKey && !e.metaKey) { e.preventDefault(); dialogAuf(t.closest("a").href); return; }
    if (t.closest("[data-telefon-dialog-zu]") && dialog && dialog.open) { e.preventDefault(); dialog.close(); return; }
    if (t.closest("[data-telefon-neuer]")) { codeHolen($("[data-telefon-code]", t.closest("[data-telefon-formular]"))); return; }
    if (t.closest("[data-telefon-sperren]")) { $("[data-telefon-frage]", t.closest("footer")).showModal(); return; }
    if (t.closest("[data-telefon-frage-zu]")) { t.closest("dialog").close(); return; }
    if (t.closest("[data-telefon-zu]") && seite && !seite.hidden) { e.preventDefault(); schliessen(); return; }
    const zeile = t.closest("[data-telefon]");
    if (zeile && !e.ctrlKey && !e.metaKey && !e.shiftKey) { e.preventDefault(); zeigen(zeile); }
  });
  document.addEventListener("change", (e) => {
    const f = e.target.closest("[data-telefon-code]");
    if (f) { codeHolen(f); return; }
    const s = e.target.closest("[data-telefon-sofort]");
    if (s) s.requestSubmit();
  });
  document.addEventListener("submit", (e) => { if (e.target.matches("[data-telefon-code]")) { e.preventDefault(); codeHolen(e.target); } });
  document.addEventListener("keydown", (e) => { if (e.key === "Escape" && seite && !seite.hidden && !$("dialog[open]") && !e.target.closest("input, .palette-scrim")) schliessen(); });
  if (dialog) dialog.addEventListener("close", () => { const fertig = $("[data-fertig]", dialog); anhalten(); dialog.innerHTML = ""; if (fertig) location.href = "/telefone"; });
})();
