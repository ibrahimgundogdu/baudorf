// Property Care: Bericht schreiben. Jede Änderung landet zuerst im Ausgang auf dem Gerät (IndexedDB)
// und wird von dort gesendet. Ohne Empfang geht nichts verloren, nachgesendet wird auf jeder Care-Seite.
(() => {
  "use strict";
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));
  const token = () => ($('input[name="__RequestVerificationToken"]') || {}).value || "";
  const icon = (n) => `<svg class="i"><use href="#i-${n}"/></svg>`;
  const melden = (text) => {
    const t = document.createElement("div");
    t.className = "toast toast-err"; t.setAttribute("role", "alert"); t.innerHTML = icon("alert");
    t.append(text); document.body.append(t);
    setTimeout(() => t.remove(), 6000);
  };

  // ------------------------------------------------------------------ Ausgang (IndexedDB)
  let dbP = null;
  const offen = () => dbP ??= new Promise((ok, nein) => {
    const r = indexedDB.open("baudorf-care", 1);
    r.onupgradeneeded = () => r.result.createObjectStore("ausgang", { keyPath: "key" });
    r.onsuccess = () => ok(r.result); r.onerror = () => nein(r.error);
  });
  const tx = async (art, tun) => {
    const db = await offen();
    return new Promise((ok, nein) => {
      const t = db.transaction("ausgang", art); let wert;
      tun(t.objectStore("ausgang"), (w) => { wert = w; });
      t.oncomplete = () => ok(wert); t.onerror = t.onabort = () => nein(t.error);
    });
  };
  const alle = async () => (await tx("readonly", (s, r) => { s.getAll().onsuccess = (e) => r(e.target.result); })).sort((a, b) => a.nr - b.nr);
  let letzteNr = 0;
  const legeAb = (e) => { letzteNr = Math.max(Date.now(), letzteNr + 0.001); return tx("readwrite", (s) => s.put({ ...e, nr: letzteNr })); };
  // Nur löschen, wenn in der Zwischenzeit nichts Neueres unter demselben Schlüssel liegt
  const entferne = (e) => tx("readwrite", (s) => { s.get(e.key).onsuccess = (x) => { if (x.target.result && x.target.result.nr === e.nr) s.delete(e.key); }; });
  const verwerfe = (key) => tx("readwrite", (s) => s.delete(key));

  const sende = (e, fortschritt) => new Promise((ok) => {
    const f = new FormData();
    e.felder.forEach(([n, w, name]) => { if (w !== null && w !== undefined) w instanceof Blob ? f.append(n, w, name || "datei") : f.append(n, w); });
    const x = new XMLHttpRequest();
    x.open("POST", e.url);
    x.setRequestHeader("X-CSRF-TOKEN", token());
    x.setRequestHeader("X-Requested-With", "fetch");
    x.timeout = 120000;
    if (fortschritt) x.upload.onprogress = (p) => p.lengthComputable && fortschritt(Math.round((p.loaded / p.total) * 100));
    // Eine gültige Antwort ist immer JSON; alles andere (z. B. Anmeldeseite, WLAN-Portal) zählt nicht als gespeichert
    x.onload = () => ok({ status: x.status === 200 && !(x.getResponseHeader("content-type") || "").includes("json") ? 0 : x.status, text: x.responseText });
    x.onerror = x.ontimeout = x.onabort = () => ok({ status: 0, text: "" });
    x.send(f);
  });

  const ereignis = (name, detail) => document.dispatchEvent(new CustomEvent("care:" + name, { detail }));
  let laeuft = false, nochmal = false, warten = null;
  const leeren = async () => {
    if (laeuft) { nochmal = true; return; }
    laeuft = true; clearTimeout(warten);
    let zustand = "ok", gesendet = [];
    const arbeit = async () => {
      for (let e; (e = (await alle())[0]);) {
        ereignis("sendet", e);
        const r = await sende(e, e.art === "foto" ? (p) => ereignis("fortschritt", { e, p }) : null);
        if (r.status >= 200 && r.status < 300) { await entferne(e); gesendet.push(e); ereignis("gesendet", e); }
        else if (r.status === 401) { zustand = "anmelden"; break; }
        else if (r.status === 0 || r.status >= 500 || r.status === 408 || r.status === 429) { zustand = "offline"; break; }
        else {
          // Dauerhaft abgelehnt: nicht endlos wiederholen, sondern sagen, was nicht stimmt
          const grund = r.status === 400 && r.text && r.text.length < 300 && !r.text.includes("<") ? r.text : T("Eine Änderung konnte nicht gespeichert werden. Bitte die Seite neu laden.");
          if (r.status === 400 && !r.text) { zustand = "anmelden"; break; } // Sicherheitsschlüssel der Seite abgelaufen
          await entferne(e); ereignis("abgelehnt", { e, grund }); melden(grund);
        }
      }
    };
    try {
      // Zwei offene Tabs sollen nicht dasselbe senden
      if (navigator.locks) await navigator.locks.request("care-ausgang", arbeit); else await arbeit();
    } catch { zustand = "offline"; }
    laeuft = false;
    ereignis("stand", { zustand, gesendet });
    if (nochmal) { nochmal = false; leeren(); }
    else if (zustand === "offline") warten = setTimeout(leeren, 15000);
  };
  window.addEventListener("online", leeren);
  document.addEventListener("visibilitychange", () => { if (!document.hidden) leeren(); });

  // ------------------------------------------------------------------ Fotos verkleinern (entfernt auch GPS-Daten)
  const verkleinern = async (datei) => {
    let bild;
    try { bild = await createImageBitmap(datei, { imageOrientation: "from-image" }); }
    catch {
      bild = await new Promise((ok, nein) => { const i = new Image(); i.onload = () => ok(i); i.onerror = nein; i.src = URL.createObjectURL(datei); });
    }
    const f = Math.min(1, 2000 / Math.max(bild.width, bild.height));
    const c = document.createElement("canvas");
    c.width = Math.round(bild.width * f); c.height = Math.round(bild.height * f);
    c.getContext("2d").drawImage(bild, 0, 0, c.width, c.height);
    if (bild.close) bild.close();
    return new Promise((ok, nein) => c.toBlob((b) => (b ? ok(b) : nein(new Error("leer"))), "image/jpeg", 0.84));
  };

  // Titelbild am Objekt
  $$("[data-titelbild]").forEach((i) => i.addEventListener("change", async () => {
    if (!i.files[0]) return;
    try {
      const r = await sende({ url: i.dataset.titelbild, felder: [["datei", await verkleinern(i.files[0]), "titelbild.jpg"]] });
      if (r.status === 200) location.reload(); else melden(r.status === 400 && r.text ? r.text : T("Das Foto konnte nicht gespeichert werden."));
    } catch { melden(T("Dieses Bild kann nicht gelesen werden.")); }
  }));

  const root = $("[data-bericht]");
  if (!root) { leeren(); return; }

  // ================================================================== Bericht bearbeiten
  const id = root.dataset.bericht, basis = `/care/berichte/${id}/`;
  const status = $("[data-status]");
  let zustand = "ok";
  const speichere = async (key, weg, felder, art = "feld", mehr = {}) => {
    try { await legeAb({ key: `${id}:${key}`, bericht: id, url: basis + weg, felder, art, ...mehr }); }
    catch {
      // Kein Gerätespeicher (z. B. voll oder privater Modus): direkt senden
      const r = await sende({ url: basis + weg, felder });
      if (r.status !== 200) melden(r.status === 400 && r.text ? r.text : T("Nicht gespeichert: keine Verbindung und kein Speicher auf dem Gerät."));
      else ereignis("gesendet", { key: `${id}:${key}`, bericht: id, art, ...mehr });
      return;
    }
    anzeigen(); leeren();
  };

  const anzeigen = async () => {
    let n = 0;
    try { n = (await alle()).filter((e) => e.bericht === id).length; } catch { /* kein Gerätespeicher */ }
    status.classList.toggle("wartet", n > 0 && zustand !== "ok");
    status.innerHTML = zustand === "anmelden" ? `${icon("lock")}<a href="">${T("Bitte neu anmelden")}</a>`
      : n === 0 ? `${icon("check")}<span>${T("Gespeichert")}</span>`
      : zustand === "offline" ? `${icon("upload")}<span>${T("Kein Empfang, {0} auf dem Gerät", n)}</span>`
      : `${icon("upload")}<span>${T("Wird gespeichert")}</span>`;
    const fehlt = +($("[data-vorschau] [data-fehlt]") || { dataset: { fehlt: 0 } }).dataset.fehlt;
    $$("[data-veroeffentlichen]").forEach((b) => { b.disabled = n > 0 || fehlt > 0; b.title = n > 0 ? T("Es wird noch gespeichert") : fehlt > 0 ? T("Es fehlt noch etwas, siehe Vorschau") : ""; });
    return n;
  };
  status.addEventListener("click", (e) => { if (e.target.closest("a")) { e.preventDefault(); location.reload(); } });

  const vorschauLaden = async () => {
    try {
      const r = await fetch(basis + "vorschau", { headers: { "X-Requested-With": "fetch" } });
      if (r.ok) $("[data-vorschau]").innerHTML = await r.text();
    } catch { /* ohne Empfang bleibt die alte Vorschau stehen */ }
    anzeigen();
  };
  document.addEventListener("care:stand", (e) => {
    zustand = e.detail.zustand;
    if (e.detail.gesendet.some((x) => x.bericht === id)) vorschauLaden(); else anzeigen();
  });

  // ---------- Schritte am Telefon (alles auf einer Seite, damit es ohne Empfang weitergeht)
  const zurueck = $("[data-zurueck]");
  const sicht = () => {
    const s = location.hash.slice(1);
    root.dataset.sicht = ["fotos", "punkte", "zaehler", "hinweise", "zusammenfassung", "vorschau"].includes(s) ? s : "start";
    const start = root.dataset.sicht === "start";
    zurueck.href = start ? "/care" : "#";
    $("span", zurueck).textContent = T(start ? "Heute" : "Bericht");
    if (matchMedia("(max-width: 1100px)").matches) window.scrollTo(0, 0);
    stand();
  };
  window.addEventListener("hashchange", sicht);

  // ---------- Stand der Abschnitte
  const setzeStand = (teil, text, ton, bild) => {
    const z = $(`[data-stand="${teil}"]`); if (!z) return;
    $("[data-stand-text]", z).textContent = text;
    const i = $("[data-stand-icon]", z); i.className = "punkt-stand " + ton; i.innerHTML = icon(bild);
  };
  const stand = () => {
    const fotos = $$("[data-foto]"), offeneFotos = fotos.filter((f) => !$(".foto-status", f).classList.contains("ok")).length;
    const n = fotos.length;
    $("[data-foto-stand]").textContent = n === 0 ? "" : offeneFotos ? T("{0} gesichert, {1} auf dem Gerät", n - offeneFotos, offeneFotos) : T("{0} gesichert", n);
    setzeStand("fotos", n === 0 ? T("noch keine") : `${n} ${T(n === 1 ? "Foto" : "Fotos")}${offeneFotos ? T(", {0} auf dem Gerät", offeneFotos) : ""}`, n === 0 ? "" : offeneFotos ? "teil" : "ok", offeneFotos ? "clock" : "check");
    const p = $$("[data-punkt][data-zustand]"), g = p.filter((x) => x.dataset.zustand !== "offen").length, m = p.filter((x) => x.dataset.zustand === "mangel").length;
    const pt = T("{0} von {1} geprüft", g, p.length) + (m ? T(", {0} auffällig", m) : "");
    $("[data-punkt-stand]").textContent = pt;
    $("[data-punkt-balken]").style.width = (p.length ? (g / p.length) * 100 : 0) + "%";
    setzeStand("punkte", pt, g === 0 ? "" : g < p.length ? "teil" : "ok", g < p.length ? "clock" : "check");
    const z = $$("[data-zaehler]"), zg = z.filter((x) => $("input", x).value.trim()).length;
    setzeStand("zaehler", T("{0} von {1} erfasst", zg, z.length), zg === 0 ? "" : zg < z.length ? "teil" : "ok", zg < z.length ? "clock" : "check");
    const h = hinweise.length;
    setzeStand("hinweise", h === 0 ? T("keine") : h === 1 ? T("1 Hinweis") : T("{0} Hinweise", h), h ? "warn" : "", h ? "alert" : "check");
    const s = $('[data-feld="Zusammenfassung"]').value.trim();
    setzeStand("zusammenfassung", s || T("noch leer"), s ? "ok" : "", "check");
  };

  // ---------- Einfache Felder
  $$("[data-feld]").forEach((f) => {
    let t;
    const los = () => { clearTimeout(t); if (f.value !== f.dataset.alt) { f.dataset.alt = f.value; speichere("feld-" + f.dataset.feld, "feld", [["name", f.dataset.feld], ["wert", f.value]]); } };
    f.dataset.alt = f.value;
    if (f.matches("textarea")) f.addEventListener("input", () => { clearTimeout(t); t = setTimeout(los, 800); stand(); });
    f.addEventListener("change", los);
    f.addEventListener("blur", los);
  });
  $$("[data-aufgabe]").forEach((c) => c.addEventListener("change", () => speichere("aufgabe-" + c.dataset.aufgabe, "aufgabe", [["aufgabe", c.dataset.aufgabe], ["erledigt", c.checked]])));

  // ---------- Zählerstände
  const zahl = (s) => {
    s = s.replace(/[\s\u00a0]/g, ""); if (!s) return null;
    if (s.includes(",")) s = s.replace(/\./g, "").replace(",", "."); else if (/^\d{1,3}(\.\d{3})+$/.test(s)) s = s.replace(/\./g, "");
    return /^\d+(\.\d+)?$/.test(s) ? parseFloat(s) : NaN;
  };
  const de = (n) => n.toLocaleString("de-DE", { maximumFractionDigits: 2 });
  $$("[data-zaehler]").forEach((z) => {
    const feld = $("input", z), text = $("[data-zl-text]", z);
    const pruefe = () => {
      const w = zahl(feld.value), alt = parseFloat(z.dataset.zuletzt), ueblich = parseFloat(z.dataset.ueblich);
      text.classList.remove("warnung"); text.textContent = "";
      const warne = (t) => { text.textContent = t; text.classList.add("warnung"); };
      if (w === null) return true;
      if (Number.isNaN(w)) { warne(T("Das ist keine gültige Zahl.")); return false; }
      if (Number.isNaN(alt)) return true;
      const d = w - alt;
      if (d < 0) warne(T("Niedriger als beim letzten Besuch. Bitte prüfen."));
      else if (ueblich > 0 && d > ueblich * 3) warne(T("+{0}, deutlich mehr als sonst (+{1}). Bitte prüfen.", de(d), de(ueblich)));
      else text.textContent = T("+{0} seit dem letzten Besuch", de(d));
      return true;
    };
    feld.addEventListener("input", pruefe);
    feld.addEventListener("change", () => { if (pruefe()) speichere("zaehler-" + z.dataset.zaehler, "zaehler", [["art", z.dataset.zaehler], ["wert", feld.value]]); stand(); });
    pruefe();
  });

  // ---------- Fotos
  const galerie = $("[data-fotos]"), ablage = $("[data-ablage]");
  const uhr = (ms) => new Date(ms).toLocaleTimeString("de-DE", { hour: "2-digit", minute: "2-digit" });
  let raum = "";
  const filter = () => $$("[data-foto]").forEach((f) => { f.hidden = raum !== "" && f.dataset.raum !== raum; });
  $$("[data-raeume] [data-raum]").forEach((b) => b.addEventListener("click", () => {
    raum = b.dataset.raum;
    $$("[data-raeume] [data-raum]").forEach((x) => x.classList.toggle("chip-on", x === b));
    filter();
  }));
  const fotoStatus = (f, art, text) => { const s = $(".foto-status", f); s.className = "foto-status " + art; s.innerHTML = icon(art === "ok" ? "check" : art === "laedt" ? "upload" : "clock"); s.append(text); };
  const kachel = (cid, blob, r, zeit, punkt) => {
    const f = document.createElement("figure"), url = URL.createObjectURL(blob);
    f.className = "foto"; f.dataset.foto = cid; f.dataset.raum = r; f.dataset.punkt = punkt || "";
    f.innerHTML = `<a target="_blank" rel="noopener"><img alt=""></a><span class="foto-status"></span><button type="button" class="foto-weg" data-foto-weg aria-label="${T("Foto löschen")}">${icon("x")}</button><figcaption><input maxlength="120" data-foto-raum aria-label="${T("Bezeichnung")}" list="raeume"><time></time></figcaption>`;
    $("img", f).src = url; $("a", f).href = url; $("input", f).value = r; $("time", f).textContent = uhr(zeit);
    fotoStatus(f, "", T("Wartet"));
    galerie.insertBefore(f, ablage);
    return f;
  };
  const fotoAblegen = (cid, blob, r, zeit, punkt) =>
    speichere("foto-" + cid, "foto", [["clientId", cid], ["raum", r], ["zeit", zeit], ["punkt", punkt || null], ["datei", blob, "foto.jpg"]], "foto", { cid, raum: r, zeit, punkt: punkt || null });
  const aufnehmen = async (dateien, r, punkt) => {
    const neu = [];
    for (const d of dateien) {
      try {
        const blob = await verkleinern(d), cid = crypto.randomUUID();
        const zeit = d.lastModified && d.lastModified <= Date.now() ? d.lastModified : Date.now();
        kachel(cid, blob, r || "Foto", zeit, punkt); neu.push(blob);
        await fotoAblegen(cid, blob, r || "Foto", zeit, punkt);
      } catch { melden(T("{0} kann nicht gelesen werden.", d.name || T("Das Bild"))); }
    }
    filter(); stand();
    return neu;
  };
  $$("[data-foto-wahl]").forEach((i) => i.addEventListener("change", async () => {
    const d = Array.from(i.files); i.value = "";
    if (d.length && root.dataset.sicht === "start" && matchMedia("(max-width: 1100px)").matches) location.hash = "fotos";
    await aufnehmen(d, raum);
  }));
  ["dragover", "dragleave", "drop"].forEach((n) => ablage.addEventListener(n, (e) => {
    e.preventDefault(); ablage.classList.toggle("over", n === "dragover");
    if (n === "drop") aufnehmen(Array.from(e.dataTransfer.files).filter((f) => f.type.startsWith("image/")), raum);
  }));
  galerie.addEventListener("change", async (e) => {
    if (!e.target.matches("[data-foto-raum]")) return;
    const f = e.target.closest("[data-foto]"), cid = f.dataset.foto;
    f.dataset.raum = e.target.value.trim() || "Foto"; e.target.value = f.dataset.raum;
    speichere("raum-" + cid, "foto/raum", [["clientId", cid], ["raum", f.dataset.raum]]);
  });
  galerie.addEventListener("click", async (e) => {
    if (!e.target.closest("[data-foto-weg]")) return;
    const f = e.target.closest("[data-foto]"), cid = f.dataset.foto;
    if (!confirm(T("Dieses Foto löschen?"))) return;
    f.remove(); stand();
    try { await verwerfe(`${id}:foto-${cid}`); await verwerfe(`${id}:raum-${cid}`); } catch { /* kein Gerätespeicher */ }
    speichere("fotoweg-" + cid, "foto/loeschen", [["clientId", cid]]);
  });
  const fotoVon = (e) => e.art === "foto" && e.bericht === id && $(`[data-foto="${e.cid}"]`);
  document.addEventListener("care:sendet", (x) => { const f = fotoVon(x.detail); if (f) fotoStatus(f, "laedt", T("Lädt")); });
  document.addEventListener("care:fortschritt", (x) => { const f = fotoVon(x.detail.e); if (f) fotoStatus(f, "laedt", T("Lädt {0} %", x.detail.p)); });
  document.addEventListener("care:gesendet", (x) => { const f = fotoVon(x.detail); if (f) { fotoStatus(f, "ok", T("Gesichert")); stand(); } });
  document.addEventListener("care:abgelehnt", (x) => { const f = fotoVon(x.detail.e); if (f) { f.remove(); stand(); } });
  document.addEventListener("care:stand", (x) => { if (x.detail.zustand !== "ok") $$(".foto-status.laedt").forEach((s) => fotoStatus(s.closest("[data-foto]"), "", T("Auf dem Gerät"))); });

  // ---------- Dialoge
  const dialoge = Object.fromEntries($$("[data-dialog]").map((d) => [d.dataset.dialog, d]));
  Object.values(dialoge).forEach((d) => $("[data-zu]", d).addEventListener("click", () => d.close("")));

  // ---------- Prüfpunkte
  let punkt = null;
  const punktSpeichern = (p) => {
    const e = $("[data-ergebnis]", p);
    speichere("punkt-" + p.dataset.punkt, "punkt", [["punkt", p.dataset.punkt], ["zustand", p.dataset.zustand], ["ergebnis", e.value]]);
    stand();
  };
  const name = (p) => $("[data-name]", p).dataset.name;
  $$("[data-punkt][data-zustand]").forEach((p) => {
    const erg = $("[data-ergebnis]", p);
    $('[data-setze="ok"]', p).addEventListener("click", () => {
      const war = p.dataset.zustand;
      p.dataset.zustand = war === "ok" ? "offen" : "ok";
      erg.value = war === "ok" ? "" : p.dataset.okText;
      punktSpeichern(p);
    });
    $('[data-setze="mangel"]', p).addEventListener("click", () => {
      punkt = p;
      const d = dialoge.mangel, f = $("form", d);
      f.reset(); $("[data-titel]", d).textContent = $("[data-name]", p).textContent;
      f.ergebnis.value = p.dataset.zustand === "mangel" ? erg.value : "";
      f.hinweis.closest("label").hidden = hinweise.some((h) => String(h.punktId) === p.dataset.punkt);
      const box = $("[data-mangel-fotos]", d); box.innerHTML = "";
      $$(`[data-foto][data-punkt="${p.dataset.punkt}"] img`).forEach((i) => box.append(i.cloneNode()));
      d.returnValue = ""; d.showModal();
    });
    erg.addEventListener("change", () => { if (!erg.value.trim()) erg.value = p.dataset.zustand === "ok" ? p.dataset.okText : "auffällig"; punktSpeichern(p); });
  });
  $$("[data-wort]").forEach((b) => b.addEventListener("click", () => {
    const t = $("form", dialoge.mangel).ergebnis;
    t.value = (t.value.trim() ? t.value.trim() + ", " : "") + b.dataset.wort; t.focus();
  }));
  $("[data-mangel-foto]").addEventListener("change", async (e) => {
    const d = Array.from(e.target.files), p = punkt; e.target.value = "";
    (await aufnehmen(d, name(p), p.dataset.punkt)).forEach((b) => { const i = new Image(); i.src = URL.createObjectURL(b); $("[data-mangel-fotos]").append(i); });
  });
  dialoge.mangel.addEventListener("close", () => {
    if (dialoge.mangel.returnValue !== "ok" || !punkt) return;
    const f = $("form", dialoge.mangel), text = f.ergebnis.value.trim();
    punkt.dataset.zustand = "mangel"; $("[data-ergebnis]", punkt).value = text;
    punktSpeichern(punkt);
    if (f.hinweis.checked) hinweisOeffnen({ clientId: null, titel: name(punkt), text, empfehlung: true, punktId: +punkt.dataset.punkt });
  });

  // ---------- Hinweise
  const liste = $("[data-hinweise]");
  let hinweise = JSON.parse(liste.dataset.hinweise), aktuell = null;
  const hinweiseZeigen = () => {
    liste.innerHTML = "";
    hinweise.forEach((h) => {
      const b = document.createElement("button");
      b.type = "button"; b.className = "mrow mrow-btn";
      b.innerHTML = `<span class="row-main"><span class="row-title"></span><span class="row-sub"></span></span><span class="tag ${h.empfehlung ? "tag-amber" : "tag-gray"}">${h.empfehlung ? T("Empfehlung") : T("Beobachtung")}</span>${icon("edit")}`;
      $(".row-title", b).textContent = h.titel;
      $(".row-sub", b).textContent = [h.empfehlung && h.betrag ? T("Angebot {0} €", h.betrag) : "", h.empfehlung ? h.von : "", h.empfehlung && h.pdf ? "PDF" : ""].filter(Boolean).join(" · ") || h.text;
      b.addEventListener("click", () => hinweisOeffnen(h));
      liste.append(b);
    });
  };
  const artWechsel = () => { const f = $("form", dialoge.hinweis); $("[data-angebot]", f).hidden = f.art.value !== "true"; };
  const hinweisOeffnen = (h) => {
    aktuell = h;
    const d = dialoge.hinweis, f = $("form", d);
    f.reset(); f.titel.value = h.titel || ""; f.text.value = h.text || ""; f.betrag.value = h.betrag || ""; f.von.value = h.von || "";
    f.art.value = String(!!h.empfehlung); artWechsel();
    $("[data-pdf-name]", f).textContent = h.pdf || T("Angebot als PDF");
    $("[data-hinweis-weg]", f).hidden = !h.clientId;
    d.returnValue = ""; d.showModal();
  };
  $$('input[name="art"]', dialoge.hinweis).forEach((r) => r.addEventListener("change", artWechsel));
  $('input[name="pdf"]', dialoge.hinweis).addEventListener("change", (e) => { if (e.target.files[0]) $("[data-pdf-name]", dialoge.hinweis).textContent = e.target.files[0].name; });
  $("[data-hinweis-neu]").addEventListener("click", () => hinweisOeffnen({ clientId: null, empfehlung: false }));
  dialoge.hinweis.addEventListener("close", async () => {
    if (dialoge.hinweis.returnValue !== "ok" || !aktuell) return;
    const f = $("form", dialoge.hinweis), h = aktuell, neu = !h.clientId;
    const key = () => `${id}:hinweis-${h.clientId}`;
    h.clientId ??= crypto.randomUUID();
    h.titel = f.titel.value.trim(); h.text = f.text.value.trim(); h.empfehlung = f.art.value === "true"; h.betrag = f.betrag.value.trim(); h.von = f.von.value.trim();
    let pdf = f.pdf.files[0] || null, pdfName = pdf && pdf.name;
    if (pdf) h.pdf = pdf.name;
    // Noch nicht gesendetes PDF beim erneuten Speichern nicht verlieren
    if (!pdf) try { const alt = (await alle()).find((e) => e.key === key()); const x = alt && alt.felder.find((y) => y[0] === "pdf" && y[1]); if (x) [, pdf, pdfName] = x; } catch { /* kein Gerätespeicher */ }
    if (!h.empfehlung) { h.pdf = null; pdf = null; }
    if (neu) hinweise.push(h);
    hinweiseZeigen(); stand();
    speichere("hinweis-" + h.clientId, "hinweis", [["clientId", h.clientId], ["titel", h.titel], ["text", h.text], ["empfehlung", h.empfehlung], ["betrag", h.betrag], ["von", h.von], ["punkt", h.punktId || null], ["pdf", pdf, pdfName]], "hinweis");
  });
  $("[data-hinweis-weg]").addEventListener("click", async () => {
    if (!confirm(T("Diesen Hinweis löschen?"))) return;
    const h = aktuell; dialoge.hinweis.close("");
    hinweise = hinweise.filter((x) => x !== h); hinweiseZeigen(); stand();
    try { await verwerfe(`${id}:hinweis-${h.clientId}`); } catch { /* kein Gerätespeicher */ }
    speichere("hinweisweg-" + h.clientId, "hinweis/loeschen", [["clientId", h.clientId]]);
  });
  // Abgelehnte Eingabe: Hinweis wieder öffnen, damit der Text nicht verloren geht
  document.addEventListener("care:abgelehnt", (x) => {
    if (x.detail.e.art !== "hinweis" || x.detail.e.bericht !== id) return;
    const h = hinweise.find((y) => x.detail.e.key.endsWith(y.clientId));
    if (h && !$("dialog[open]")) hinweisOeffnen(h);
  });

  // ---------- Laufzeit
  const zeit = $("[data-laeuft]");
  if (zeit) setInterval(() => { zeit.textContent = Math.max(0, Math.floor((Date.now() - +zeit.dataset.laeuft) / 60000)); }, 20000);

  // ---------- Start: Reste vom letzten Mal nachsenden, dann den Stand vom Server zeigen
  (async () => {
    hinweiseZeigen();
    let reste = [];
    try { reste = (await alle()).filter((e) => e.bericht === id); } catch { /* kein Gerätespeicher */ }
    reste.filter((e) => e.art === "foto" && !$(`[data-foto="${e.cid}"]`)).forEach((e) => kachel(e.cid, e.felder.find((f) => f[0] === "datei")[1], e.raum, e.zeit, e.punkt));
    sicht(); anzeigen();
    await leeren();
    if (reste.some((e) => e.art !== "foto") && zustand === "ok" && (await anzeigen()) === 0) location.reload();
  })();
  // Nicht versehentlich schließen, solange der Gerätespeicher fehlt und noch gesendet wird
  window.addEventListener("beforeunload", (e) => { if (laeuft && !dbP) e.preventDefault(); });
})();
