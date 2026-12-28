// Suchprofil: Orte und Assetklassen als Marken, passende Objekte ändern sich mit jeder Angabe.
(() => {
  "use strict";
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));
  const form = $("[data-suchprofil]");
  if (!form) return;
  const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text) e.textContent = text; return e; };
  const icon = (name) => { const t = document.createElement("template"); t.innerHTML = `<svg class="i i-12" aria-hidden="true"><use href="#${name}"/></svg>`; return t.content.firstChild; };

  // ---------- Vorschau
  const ziel = $("[data-treffer]"), kurz = $("[data-treffer-kurz]"), fuss = $(".sp-fuss"), hinweis = $("[data-orte-hinweis]");
  let uhr = 0, laeuft = null;
  const uebernehmen = () => {
    const d = $("[data-unbekannt]", ziel); if (!d) return;
    kurz.textContent = d.dataset.kurz;
    fuss.classList.toggle("gut", !!d.dataset.gut);
    const fremd = JSON.parse(d.dataset.unbekannt).map((x) => x.toLowerCase());
    $$('[data-chips="orte"] .sp-chip').forEach((c) => c.classList.toggle("fremd", fremd.includes(c.dataset.wert.toLowerCase())));
    hinweis.hidden = fremd.length === 0;
    hinweis.textContent = fremd.length ? T("Gelb markierte Orte kennt das Matching nicht. Bitte aus den Vorschlägen wählen.") : "";
  };
  const laden = async () => {
    if (laeuft) laeuft.abort();
    const a = laeuft = new AbortController();
    ziel.classList.add("laedt");
    try {
      const r = await fetch("/suchprofile/vorschau", { method: "POST", body: new FormData(form), signal: a.signal, headers: { "X-Requested-With": "fetch" } });
      if (!r.ok || r.redirected) throw 0;
      const html = await r.text();
      if (a !== laeuft) return;
      ziel.innerHTML = html; uebernehmen();
    } catch (e) {
      if (a !== laeuft || (e && e.name === "AbortError")) return;
      ziel.replaceChildren(el("p", "sp-mehr", T("Die passenden Objekte konnten nicht geladen werden. Speichern geht trotzdem.")));
    }
    ziel.classList.remove("laedt");
  };
  const neu = () => { clearTimeout(uhr); uhr = setTimeout(laden, 300); };
  form.addEventListener("input", (e) => { if (!e.target.closest("[data-frei]")) neu(); });
  form.addEventListener("change", (e) => { if (!e.target.closest("[data-frei]")) neu(); });
  form.addEventListener("picker:wahl", neu);

  // ---------- Marken mit Vorschlägen
  const marken = (feld, { platzhalter, name, suchen, werte, schreiben, frei }) => {
    const eingabe = el("input"), liste = el("div", "picker-list");
    eingabe.type = "text"; eingabe.autocomplete = "off"; eingabe.dataset.frei = ""; eingabe.setAttribute("aria-label", name);
    eingabe.setAttribute("role", "combobox"); eingabe.setAttribute("aria-expanded", "false");
    liste.hidden = true;
    let treffer = [], idx = -1, lauf = 0;
    const zu = () => { liste.hidden = true; lauf++; eingabe.setAttribute("aria-expanded", "false"); };
    const zeichne = () => {
      $$(".sp-chip", feld).forEach((c) => c.remove());
      werte.forEach((w, i) => {
        const c = el("span", "sp-chip"); c.dataset.wert = w.name;
        if (frei) c.append(icon("i-pin"));
        c.append(el("span", "", w.name));
        const x = el("button"); x.type = "button"; x.append(icon("i-x")); x.setAttribute("aria-label", T("{0} entfernen", w.name));
        x.addEventListener("click", () => { werte.splice(i, 1); fertig(); eingabe.focus(); });
        c.append(x); feld.insertBefore(c, eingabe);
      });
      eingabe.placeholder = platzhalter(werte.length);
    };
    const fertig = () => { schreiben(werte); zeichne(); neu(); };
    const dazu = (w) => {
      if (!werte.some((x) => x.name.toLowerCase() === w.name.toLowerCase())) werte.push(w);
      eingabe.value = ""; zu(); fertig();
    };
    const zeige = () => {
      liste.replaceChildren(...(treffer.length ? treffer.map((t, i) => {
        const b = el("button", "picker-item" + (i === idx ? " active" : "")); b.type = "button"; b.dataset.i = i; b.tabIndex = -1;
        b.append(el("span", "truncate", t.name)); if (t.sub) b.append(el("span", "row-sub", t.sub));
        return b;
      }) : [el("div", "picker-empty", T("Keine Treffer"))]));
      liste.hidden = false; eingabe.setAttribute("aria-expanded", "true");
      const an = $(".active", liste); if (an) an.scrollIntoView({ block: "nearest" });
    };
    const suche = async () => {
      const nr = ++lauf, q = eingabe.value.trim();
      const t = await suchen(q);
      if (nr !== lauf) return;
      if (!t) { liste.hidden = true; return; }
      treffer = t.filter((x) => !werte.some((w) => w.name.toLowerCase() === x.name.toLowerCase())); idx = treffer.length && q ? 0 : -1; zeige();
    };
    let warte = 0;
    eingabe.addEventListener("input", () => { clearTimeout(warte); warte = setTimeout(suche, frei ? 160 : 0); });
    eingabe.addEventListener("focus", () => { if (!frei) suche(); });
    eingabe.addEventListener("keydown", (e) => {
      if (e.key === "ArrowDown" || e.key === "ArrowUp") {
        if (liste.hidden) { suche(); return; }
        idx = Math.max(0, Math.min(treffer.length - 1, idx + (e.key === "ArrowDown" ? 1 : -1))); zeige(); e.preventDefault();
      } else if (e.key === "Enter" || (e.key === "," && frei)) {
        e.preventDefault();
        const q = eingabe.value.trim();
        if (!liste.hidden && treffer[idx]) dazu(treffer[idx]);
        else if (q && frei) dazu({ name: q });
      } else if (e.key === "Escape") zu();
      else if (e.key === "Backspace" && !eingabe.value && werte.length) { werte.pop(); fertig(); }
    });
    // Getippt, aber nichts gewählt: der Ort geht beim Speichern nicht verloren.
    eingabe.addEventListener("blur", () => { clearTimeout(warte); zu(); const q = eingabe.value.trim(); if (q && frei) dazu({ name: q }); else eingabe.value = ""; });
    liste.addEventListener("mousedown", (e) => { e.preventDefault(); const b = e.target.closest("[data-i]"); if (b) dazu(treffer[+b.dataset.i]); });
    feld.addEventListener("click", (e) => { if (e.target === feld) eingabe.focus(); });
    feld.append(eingabe, liste); feld.classList.add("bereit"); zeichne();
  };

  const orte = $('[data-chips="orte"]'), roh = $("input[name=Orte]", orte);
  roh.type = "hidden";
  marken(orte, {
    name: T("Orte und Regionen"), frei: true,
    platzhalter: (n) => T(n ? "Weiteren Ort eingeben …" : "Ort, Region oder Bundesland …"),
    werte: roh.value.split(/[,;/+\n]/).map((x) => x.trim()).filter(Boolean).map((name) => ({ name })),
    schreiben: (w) => { roh.value = w.map((x) => x.name).join(", "); },
    suchen: async (q) => {
      if (q.length < 2) return null;
      try { const r = await fetch("/suche/orte?q=" + encodeURIComponent(q), { headers: { Accept: "application/json" } }); return r.ok ? await r.json() : null; } catch { return null; }
    },
  });

  const klasse = $('[data-chips="merkmal"]'), alle = JSON.parse(klasse.dataset.options);
  marken(klasse, {
    name: T("Assetklasse"), frei: false,
    platzhalter: () => T("Hinzufügen …"),
    werte: $$("input", klasse).map((i) => alle.find((a) => a.id === +i.value)).filter(Boolean),
    schreiben: (w) => {
      $$('input[type="hidden"]', klasse).forEach((i) => i.remove());
      w.forEach((x) => { const i = el("input"); i.type = "hidden"; i.name = "MerkmalIds"; i.value = x.id; klasse.prepend(i); });
    },
    suchen: async (q) => alle.filter((a) => a.name.toLowerCase().includes(q.toLowerCase())),
  });

  // ---------- Zahlen beim Verlassen des Feldes lesbar machen: 2000000 wird 2.000.000
  $$("[data-zahl]", form).forEach((f) => f.addEventListener("blur", () => {
    const faktor = f.dataset.zahl === "faktor";
    const t = f.value.replace(/[€\s]|m²/g, "");
    const n = Number(faktor ? t.replace(",", ".") : t.replace(/\./g, "").replace(",", "."));
    if (t && Number.isFinite(n) && n >= 0) f.value = n.toLocaleString("de-DE", { maximumFractionDigits: 2 });
  }));

  // ---------- Treffer auf dem Handy als eigene Ansicht
  const seite = $("[data-treffer-seite]"), auf = $("[data-treffer-auf]");
  const klappe = (an) => { seite.classList.toggle("offen", an); document.body.classList.toggle("sp-fest", an); (an ? $("[data-treffer-zu]") : auf).focus(); };
  auf.addEventListener("click", () => klappe(true));
  $("[data-treffer-zu]").addEventListener("click", () => klappe(false));
  document.addEventListener("keydown", (e) => { if (e.key === "Escape" && seite.classList.contains("offen")) klappe(false); });

  // Auf dem Handy läuft die Reihe der Kilometer über den Rand: die gewählte Angabe zeigen
  const wahl = $("input[name=Umkreis]:checked", form);
  if (wahl) { const reihe = wahl.closest("fieldset"), l = wahl.closest("label"); reihe.scrollLeft = l.offsetLeft + l.offsetWidth - reihe.clientWidth + 120; }

  uebernehmen();
})();
