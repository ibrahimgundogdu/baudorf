// Baudorf CRM — kleine, abhängigkeitsfreie Interaktionen (CSP: nur 'self').
(() => {
  "use strict";
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));
  const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const debounce = (fn, ms) => { let t; return (...a) => { clearTimeout(t); t = setTimeout(() => fn(...a), ms); }; };
  const token = () => ($('input[name="__RequestVerificationToken"]') || {}).value || "";

  // ---------- Hinweise ausblenden
  $$("[data-toast]").forEach((t) => setTimeout(() => { t.classList.add("out"); setTimeout(() => t.remove(), 400); }, 3200));

  // ---------- Tabellenzeilen klickbar
  document.addEventListener("click", (e) => {
    const tr = e.target.closest("tr[data-href]");
    if (tr && !e.target.closest("a, button, input, select")) {
      if (e.metaKey || e.ctrlKey) window.open(tr.dataset.href, "_blank");
      else location.href = tr.dataset.href;
    }
  });

  // ---------- Dropdowns (details) schließen bei Klick außerhalb / Esc
  document.addEventListener("click", (e) => {
    $$("details.dropdown[open]").forEach((d) => { if (!d.contains(e.target)) d.removeAttribute("open"); });
  });

  // ---------- Bestätigungen
  document.addEventListener("submit", (e) => {
    const f = e.target;
    const btn = e.submitter;
    const msg = (btn && btn.dataset.confirm) || f.dataset.confirm;
    if (msg && !confirm(msg)) e.preventDefault();
  });
  document.addEventListener("change", (e) => {
    if (e.target.matches("[data-autosubmit]")) e.target.form.requestSubmit();
  });

  // ---------- Erfassen: Notiz / Aufgabe / Termin
  $$("[data-composer]").forEach((form) => {
    const typ = $("[data-composer-typ]", form);
    const text = $("textarea", form);
    const setze = (t) => {
      typ.value = t;
      $$(".composer-tabs .seg", form).forEach((b) => {
        const on = b.dataset.typ === t;
        b.classList.toggle("active", on);
        b.setAttribute("aria-selected", on);
      });
      $$("[data-only]", form).forEach((el) => { el.hidden = !el.dataset.only.split(" ").includes(t); });
      text.placeholder = t === "Notiz" ? T("Notiz schreiben … (Gesprächsinhalt, nächste Schritte)") : T("Beschreibung (optional)");
      const titel = $(".composer-title", form);
      titel.required = t !== "Notiz";
      $('input[name="faelligAm"]', form).required = t === "Termin"; // ohne Datum stünde der Termin nirgends im Kalender
    };
    $$(".composer-tabs .seg", form).forEach((b) => b.addEventListener("click", () => { setze(b.dataset.typ); (t => t.hidden ? text : t)($(".composer-title", form)).focus(); }));
    text.addEventListener("keydown", (e) => { if ((e.ctrlKey || e.metaKey) && e.key === "Enter") form.requestSubmit(); });
  });
  $$("[data-focus-composer]").forEach((a) => a.addEventListener("click", (e) => {
    const c = $("[data-composer] textarea");
    if (c) { e.preventDefault(); c.scrollIntoView({ behavior: "smooth", block: "center" }); c.focus({ preventScroll: true }); }
    else location.href = location.pathname + "#erfassen";
  }));

  // ---------- Kontaktformular: Person / Unternehmen
  $$("[data-kontaktart-form]").forEach((form) => {
    const update = () => {
      const art = (form.querySelector('input[name="Kontaktart"]:checked') || {}).value;
      $$("[data-art]", form).forEach((el) => { el.hidden = el.dataset.art !== art; });
      $$('input[name="Kontaktart"]', form).forEach((r) => r.closest(".seg").classList.toggle("active", r.checked));
    };
    $$('input[name="Kontaktart"]', form).forEach((r) => r.addEventListener("change", update));
  });

  // ---------- Kontakt-Auswahl (Autocomplete)
  const auswahlfelder = (wurzel) => $$("[data-picker]", wurzel).forEach((p) => {
    const text = $("[data-picker-text]", p), id = $("[data-picker-id]", p), list = $("[data-picker-list]", p);
    let items = [], idx = -1;
    const render = () => {
      list.innerHTML = items.length
        ? items.map((k, i) => `<button type="button" class="picker-item${i === idx ? " active" : ""}" data-i="${i}">
            <span class="truncate">${esc(k.name)}</span><span class="row-sub">${esc(k.sub || "")}</span></button>`).join("")
        : `<div class="picker-empty">${T("Keine Treffer")}</div>`;
      list.hidden = false;
    };
    const waehle = (k) => { id.value = k.id; text.value = k.name; list.hidden = true; p.dispatchEvent(new CustomEvent("picker:wahl", { bubbles: true, detail: k })); };
    const suche = debounce(async () => {
      const q = text.value.trim();
      if (q.length < 2) { list.hidden = true; return; }
      const sep = p.dataset.picker.includes("?") ? "&" : "?";
      const r = await fetch(p.dataset.picker + sep + "q=" + encodeURIComponent(q), { headers: { Accept: "application/json" } });
      if (!r.ok) return;
      items = await r.json(); idx = -1; render();
    }, 180);
    text.addEventListener("input", () => { id.value = ""; suche(); });
    text.addEventListener("keydown", (e) => {
      if (list.hidden) return;
      if (e.key === "ArrowDown") { idx = Math.min(items.length - 1, idx + 1); render(); e.preventDefault(); }
      else if (e.key === "ArrowUp") { idx = Math.max(0, idx - 1); render(); e.preventDefault(); }
      else if (e.key === "Enter" && idx >= 0) { waehle(items[idx]); e.preventDefault(); }
      else if (e.key === "Escape") list.hidden = true;
    });
    list.addEventListener("mousedown", (e) => { const b = e.target.closest("[data-i]"); if (b) { e.preventDefault(); waehle(items[+b.dataset.i]); } });
    text.addEventListener("blur", () => setTimeout(() => { list.hidden = true; }, 120));
  });
  auswahlfelder(document);
  window.crmAuswahlfelder = auswahlfelder; // für nachgeladene Formulare (kalender.js)

  // ---------- Befehlspalette (Strg/⌘ + K)
  const scrim = $("[data-palette]");
  if (scrim) {
    const input = $("[data-palette-input]", scrim), list = $("[data-palette-list]", scrim);
    const start = list.innerHTML;
    let aktiv = 0;
    const eintraege = () => $$(".palette-item", list);
    const markiere = (i) => {
      const e = eintraege(); if (!e.length) return;
      aktiv = (i + e.length) % e.length;
      e.forEach((el, j) => el.classList.toggle("active", j === aktiv));
      e[aktiv].scrollIntoView({ block: "nearest" });
    };
    const oeffnen = () => { scrim.hidden = false; input.value = ""; list.innerHTML = start; markiere(0); setTimeout(() => input.focus(), 10); };
    const schliessen = () => { scrim.hidden = true; };
    const suche = debounce(async () => {
      const q = input.value.trim();
      if (q.length < 2) { list.innerHTML = start; markiere(0); return; }
      const r = await fetch("/suche?q=" + encodeURIComponent(q), { headers: { Accept: "application/json" } });
      if (!r.ok) return;
      const d = await r.json();
      const kontakt = (k) => `<a class="palette-item" href="${esc(k.url)}"><svg class="i"><use href="#i-${k.firma ? "building" : "user"}"/></svg><span class="truncate">${esc(k.name)}</span><span class="row-sub">${esc(k.sub || "")}</span></a>`;
      const objekt = (o) => `<a class="palette-item" href="${esc(o.url)}"><svg class="i"><use href="#i-building"/></svg><span class="truncate">${esc(o.name)}</span><span class="row-sub">${esc(o.sub || "")}</span></a>`;
      let html = "";
      if (d.kontakte.length) html += `<div class="palette-group">${T("Kontakte")}</div>` + d.kontakte.map(kontakt).join("");
      if (d.objekte.length) html += `<div class="palette-group">${T("Objekte")}</div>` + d.objekte.map(objekt).join("");
      list.innerHTML = html || `<div class="empty"><p>${T("Nichts gefunden für „{0}“.", esc(q))}</p></div>`;
      markiere(0);
    }, 160);
    $$("[data-palette-open]").forEach((b) => b.addEventListener("click", oeffnen));
    document.addEventListener("keydown", (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") { e.preventDefault(); scrim.hidden ? oeffnen() : schliessen(); }
      else if (e.key === "/" && scrim.hidden && !e.target.closest("input, textarea, select")) { e.preventDefault(); oeffnen(); }
      else if (!scrim.hidden) {
        if (e.key === "Escape") schliessen();
        else if (e.key === "ArrowDown") { e.preventDefault(); markiere(aktiv + 1); }
        else if (e.key === "ArrowUp") { e.preventDefault(); markiere(aktiv - 1); }
        else if (e.key === "Enter") { const a = eintraege()[aktiv]; if (a) { e.preventDefault(); location.href = a.href; } }
      }
      if (e.key === "Escape") $$("details.dropdown[open]").forEach((d) => d.removeAttribute("open"));
    });
    input.addEventListener("input", suche);
    scrim.addEventListener("mousedown", (e) => { if (e.target === scrim) schliessen(); });
  }

  // ---------- Deals: Drag & Drop zwischen Phasen
  const board = $("[data-board='edit']");
  if (board) {
    let karte = null;
    board.addEventListener("dragstart", (e) => {
      karte = e.target.closest(".deal"); if (!karte) return;
      karte.classList.add("dragging"); e.dataTransfer.effectAllowed = "move"; e.dataTransfer.setData("text/plain", karte.dataset.deal);
    });
    board.addEventListener("dragend", () => { if (karte) karte.classList.remove("dragging"); $$(".col-body.over", board).forEach((c) => c.classList.remove("over")); });
    board.addEventListener("dragover", (e) => {
      const zone = e.target.closest("[data-dropzone]"); if (!zone || !karte) return;
      e.preventDefault();
      $$(".col-body.over", board).forEach((c) => c !== zone && c.classList.remove("over"));
      zone.classList.add("over");
    });
    board.addEventListener("drop", async (e) => {
      const zone = e.target.closest("[data-dropzone]"); if (!zone || !karte) return;
      e.preventDefault(); zone.classList.remove("over");
      const col = zone.closest("[data-phase]");
      const alt = karte.parentElement;
      if (alt === zone) return;
      zone.prepend(karte);
      const body = new URLSearchParams({ phaseId: col.dataset.phase, __RequestVerificationToken: token() });
      const r = await fetch(`/deals/${karte.dataset.deal}/phase`, { method: "POST", body, headers: { Accept: "application/json" } });
      if (!r.ok) { alt.prepend(karte); alert(T("Die Phase konnte nicht geändert werden.")); return; }
      location.reload(); // Summen & Zähler aktualisieren
    });
  }

  // Fotos am Objekt: kleines Foto wählt das große. Ohne Skript öffnet der Link das Foto.
  document.querySelectorAll("[data-fotos]").forEach((f) => {
    const gross = f.querySelector("[data-fotos-gross]"), kleine = f.querySelectorAll("[data-fotos-klein]");
    kleine.forEach((a) => a.addEventListener("click", (e) => {
      if (e.ctrlKey || e.metaKey || e.shiftKey) return;
      e.preventDefault();
      gross.href = a.href; gross.querySelector("img").src = a.href;
      kleine.forEach((x) => x.setAttribute("aria-current", x === a ? "true" : "false"));
    }));
  });

  // Auf dem Handy den gewählten Reiter in den sichtbaren Bereich holen
  document.querySelectorAll(".web-reiter").forEach((r) => { const a = r.querySelector(".chip-on"); if (a) r.scrollLeft = a.offsetLeft - r.offsetLeft - 16; });
})();
