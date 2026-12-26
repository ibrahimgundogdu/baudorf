// Kalender: Dialoge, Ziehen im Raster, Filter. Ohne Skript (und auf dem Handy) öffnen dieselben Links ganze Seiten.
(() => {
  "use strict";
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));
  const zwei = (n) => String(n).padStart(2, "0");
  const uhr = (min) => zwei(Math.floor(min / 60)) + ":" + zwei(min % 60);
  const minuten = (s) => { const [h, m] = (s || "").split(":").map(Number); return Number.isFinite(h + m) ? h * 60 + m : null; };

  // ---------- Formular (im Dialog und auf eigener Seite)
  const formular = (form) => {
    if (!form) return;
    const setzeTyp = (typ, erstes) => {
      $$("[data-only]", form).forEach((el) => { if (el.dataset.only) el.hidden = el.dataset.only !== typ; });
      const t = typ === "Termin" ? "termin" : "aufgabe";
      $("[data-kal-titel]", form).placeholder = $("[data-kal-titel]", form).dataset[t];
      if (erstes) return;
      $("[data-kal-ueberschrift]", form).textContent = $("[data-kal-ueberschrift]", form).dataset[t];
      const gewaehlt = $('input[name="KategorieId"]:checked', form);
      if (gewaehlt && gewaehlt.closest("[hidden]")) gewaehlt.checked = false;
    };
    $$('[data-kal-typ] input', form).forEach((r) => r.addEventListener("change", () => setzeTyp(r.value)));

    // Ende wandert mit dem Beginn, die Dauer bleibt
    const von = $("[data-kal-von]", form), bis = $("[data-kal-bis]", form);
    let alt = minuten(von.value);
    von.addEventListener("change", () => {
      const neu = minuten(von.value), ende = minuten(bis.value);
      if (neu !== null && (ende === null || alt === null || ende > alt)) {
        const dauer = ende !== null && alt !== null ? ende - alt : 60;
        bis.value = neu + dauer < 1440 ? uhr(neu + dauer) : "";
      }
      if (neu === null) bis.value = "";
      alt = neu;
    });

    // Ort aus dem Objekt, solange niemand einen eigenen eingetragen hat
    const ort = $("[data-kal-ort]", form);
    let automatisch = ort.value;
    $("[data-kal-objekt]", form).addEventListener("picker:wahl", (e) => {
      if (ort.value.trim() && ort.value !== automatisch) return;
      ort.value = automatisch = e.detail.adresse || "";
    });

    const wdh = $("[data-kal-wdh]", form);
    if (wdh) {
      const feld = $("[data-kal-wdh-bis]", form), zeige = () => { feld.hidden = !wdh.value; };
      wdh.addEventListener("change", zeige); zeige();
    }
    const typ = $('input[name="Typ"]:checked', form) || $('input[name="Typ"]', form);
    setzeTyp(typ.value, true);
  };
  formular($("form[data-kal-form]"));

  const seite = $("[data-kalender]"), dialog = $("[data-kal-dialog]");
  if (!seite || !dialog) return;
  const breit = window.matchMedia("(min-width: 901px)");
  const scroll = $("[data-kal-scroll]");
  const neuLaden = (url) => {
    if (scroll) sessionStorage.setItem("kal-scroll", scroll.scrollTop);
    if (!url || url === location.pathname + location.search) location.reload(); else location.href = url;
  };

  // ---------- Dialog
  const fuelle = (html) => {
    dialog.innerHTML = html;
    if (window.crmAuswahlfelder) window.crmAuswahlfelder(dialog);
    formular($("form[data-kal-form]", dialog));
  };
  const oeffne = async (url) => {
    try {
      const r = await fetch(url, { headers: { "X-Requested-With": "fetch" } });
      if (!r.ok) throw 0;
      fuelle(await r.text());
      if (!dialog.open) dialog.showModal();
      const fehler = $(".field-validation-error", dialog); if (fehler) fehler.scrollIntoView({ block: "center" });
    } catch { location.href = url; }
  };
  document.addEventListener("click", (e) => {
    const zu = e.target.closest("[data-kal-zu]");
    if (zu && dialog.contains(zu)) { e.preventDefault(); dialog.close(); return; }
    const a = e.target.closest("a[data-kal-dialog-link]");
    if (!a || !breit.matches || e.ctrlKey || e.metaKey || e.shiftKey || e.button) return;
    e.preventDefault();
    oeffne(a.href);
  });
  // Nur schließen, wenn Drücken und Loslassen außerhalb liegen (sonst schließt Textmarkieren den Dialog)
  let aussen = false;
  dialog.addEventListener("mousedown", (e) => { aussen = e.target === dialog; });
  dialog.addEventListener("click", (e) => { if (e.target === dialog && aussen && !$("form[data-kal-form]", dialog)) dialog.close(); });
  dialog.addEventListener("close", () => { dialog.innerHTML = ""; });
  dialog.addEventListener("submit", async (e) => {
    const f = e.target;
    if (!f.matches("[data-kal-form]")) return;
    e.preventDefault();
    const knopf = $("button[type=submit]", f), fehler = $("[data-kal-fehler]", f);
    knopf.disabled = true;
    try {
      const r = await fetch(f.action, { method: "POST", body: new FormData(f), headers: { "X-Requested-With": "fetch" } });
      if (r.status === 422) { fuelle(await r.text()); const x = $(".field-validation-error", dialog); if (x) x.scrollIntoView({ block: "center" }); return; }
      if (!r.ok) { fehler.textContent = T("Das hat nicht geklappt. Bitte noch einmal versuchen."); knopf.disabled = false; return; }
      neuLaden((await r.json()).url);
    } catch { fehler.textContent = T("Keine Verbindung. Bitte noch einmal versuchen."); knopf.disabled = false; }
  });

  // ---------- Filter nach Art, im Browser gemerkt
  let aus = [];
  try { aus = JSON.parse(localStorage.getItem("kal-aus") || "[]"); } catch { /* leer */ }
  const filtere = () => {
    $$("[data-kal-filter]").forEach((c) => { c.checked = !aus.includes(c.dataset.kalFilter); });
    $$("[data-art]", seite).forEach((el) => { el.hidden = aus.includes(el.dataset.art); });
  };
  $$("[data-kal-filter]").forEach((c) => c.addEventListener("change", () => {
    const art = c.dataset.kalFilter;
    aus = c.checked ? aus.filter((x) => x !== art) : aus.concat(art);
    try { localStorage.setItem("kal-aus", JSON.stringify(aus)); } catch { /* privat */ }
    filtere();
  }));
  filtere();

  // ---------- Startposition und Jetzt-Linie
  if (scroll) {
    const gemerkt = sessionStorage.getItem("kal-scroll");
    sessionStorage.removeItem("kal-scroll");
    scroll.scrollTop = gemerkt !== null ? +gemerkt : 450;
    const linie = $("[data-kal-jetzt]");
    if (linie) { const start = Date.now(), min = +linie.dataset.kalJetzt; setInterval(() => { linie.style.top = Math.min(1439, min + (Date.now() - start) / 60000) + "px"; }, 30000); }
  }

  // ---------- Ziehen
  let zug = null; // { el, id, dauer, griff }
  const geist = document.createElement("div");
  geist.className = "kal-geist";
  const minuteAus = (spalte, y, griff) => {
    const m = Math.round((y - spalte.getBoundingClientRect().top - griff) / 15) * 15;
    return Math.max(0, Math.min(1425, m));
  };
  const raeumeAuf = () => { geist.remove(); $$(".kal-ziel").forEach((x) => x.classList.remove("kal-ziel")); };
  document.addEventListener("dragstart", (e) => {
    const el = e.target.closest && e.target.closest('[draggable="true"][data-id]');
    if (!el) return;
    zug = { el, id: el.dataset.id, dauer: +(el.dataset.dauer || 60), griff: el.closest(".kal-tag") ? e.clientY - el.getBoundingClientRect().top : 8 };
    e.dataTransfer.effectAllowed = "move";
    e.dataTransfer.setData("text/plain", zug.id);
    el.classList.add("dragging");
  });
  document.addEventListener("dragend", () => { if (zug) zug.el.classList.remove("dragging"); zug = null; raeumeAuf(); });
  document.addEventListener("dragover", (e) => {
    if (!zug) return;
    const ziel = e.target.closest("[data-tag], [data-ganztags], [data-monat]");
    raeumeAuf();
    if (!ziel) return;
    e.preventDefault();
    if (ziel.dataset.tag) {
      const m = minuteAus(ziel, e.clientY, zug.griff);
      geist.style.top = m + "px"; geist.style.height = Math.min(zug.dauer, 1440 - m) + "px"; geist.textContent = uhr(m);
      ziel.append(geist);
    } else ziel.classList.add("kal-ziel");
  });
  document.addEventListener("drop", async (e) => {
    const ziel = zug && e.target.closest("[data-tag], [data-ganztags], [data-monat]");
    if (!ziel) return;
    e.preventDefault();
    const { el, id, griff } = zug;
    const body = new URLSearchParams({ datum: ziel.dataset.tag || ziel.dataset.ganztags || ziel.dataset.monat, __RequestVerificationToken: $('input[name="__RequestVerificationToken"]', seite).value });
    if (ziel.dataset.tag) body.set("zeit", uhr(minuteAus(ziel, e.clientY, griff)));
    else if (ziel.dataset.monat && el.dataset.zeit) body.set("zeit", el.dataset.zeit);
    raeumeAuf();
    try {
      const r = await fetch(`/kalender/${id}/verschieben`, { method: "POST", body, headers: { "X-Requested-With": "fetch" } });
      if (!r.ok) throw 0;
      neuLaden();
    } catch { alert(T("Das hat nicht geklappt. Bitte noch einmal versuchen.")); }
  });

  // ---------- Klick in eine freie Stelle: neuer Termin
  document.addEventListener("click", (e) => {
    const spalte = e.target.matches(".kal-tag") ? e.target : null, tag = e.target.matches(".kal-mt, .kal-gt") ? e.target : null;
    if (!breit.matches || !(spalte || tag)) return;
    const q = new URLSearchParams({ datum: spalte ? spalte.dataset.tag : tag.dataset.monat || tag.dataset.ganztags, returnUrl: seite.dataset.hier });
    if (spalte) q.set("zeit", uhr(Math.floor((e.clientY - spalte.getBoundingClientRect().top) / 30) * 30));
    oeffne("/kalender/neu?" + q);
  });
})();
