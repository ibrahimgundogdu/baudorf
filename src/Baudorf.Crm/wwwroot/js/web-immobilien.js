// baudorf.de: Immobilien bearbeiten. Fotos werden im Browser verkleinert und einzeln als JPEG geschickt
// (entfernt auch GPS-Daten); der Server antwortet immer mit der neu gezeichneten Galerie.
(() => {
  "use strict";
  let geaendert = false;
  document.querySelectorAll("form[data-frage]").forEach((f) => f.addEventListener("submit", (e) => { if (confirm(f.dataset.frage)) geaendert = false; else e.preventDefault(); }));

  const form = document.querySelector("[data-inserat]");
  if (!form) return;
  form.addEventListener("input", () => { geaendert = true; });
  form.addEventListener("change", () => { geaendert = true; });
  form.addEventListener("submit", () => { geaendert = false; });
  let laeuft = false;
  window.addEventListener("beforeunload", (e) => { if (geaendert || laeuft) e.preventDefault(); });

  // ---------- Hinweis: Status Off-Market, aber Details offen
  const el = form.elements, hinweis = form.querySelector("[data-offmarket-hinweis]");
  const schalter = (n) => form.querySelector(`input[type=checkbox][name="${n}"]`).checked;
  const pruefe = () => { hinweis.hidden = !(el.Status.value === "OffMarket" && schalter("IstVeroeffentlicht") && !schalter("IstOffMarket")); };
  form.addEventListener("change", pruefe); pruefe();

  // ---------- Beschreibung: das Textfeld bleibt unberührt, solange niemand im Editor tippt
  const text = el.Beschreibung, platz = form.querySelector("[data-editor]");
  if (window.Quill) {
    const q = new Quill(platz, { theme: "snow", modules: { toolbar: [[{ header: [2, 3, false] }], ["bold", "italic", "underline"], [{ list: "ordered" }, { list: "bullet" }], ["link"], ["clean"]] } });
    q.clipboard.dangerouslyPasteHTML(text.value, "silent");
    q.root.setAttribute("aria-labelledby", "beschreibung");
    text.hidden = true;
    q.on("text-change", (_a, _b, quelle) => {
      if (quelle !== "user") return;
      text.value = q.getText().trim() || q.root.querySelector("img") ? q.root.innerHTML : "";
      geaendert = true;
    });
  }

  // ---------- Fotos
  const bereich = document.querySelector("[data-fotos]");
  if (!bereich) return;
  const basis = bereich.dataset.fotos, galerie = bereich.querySelector("[data-galerie]"), fehler = bereich.querySelector("[data-foto-fehler]");
  const datei = bereich.querySelector("[data-foto-datei]"), fotoText = bereich.querySelector("[data-foto-text]"), textVorher = fotoText.textContent;

  const senden = async (weg, daten = new FormData()) => {
    daten.append("__RequestVerificationToken", el.__RequestVerificationToken.value);
    let r;
    try { r = await fetch(basis + weg, { method: "POST", body: daten, headers: { "X-Requested-With": "fetch" } }); }
    catch { throw new Error(T("Keine Verbindung. Bitte noch einmal versuchen.")); }
    const antwort = await r.text();
    if (r.ok && !r.redirected) { galerie.innerHTML = antwort; return; }
    throw new Error(r.status === 401 || r.redirected || (r.status === 400 && !antwort) ? T("Die Anmeldung ist abgelaufen. Bitte die Seite neu laden und noch einmal anmelden.")
      : r.status === 400 && antwort.length < 300 && !antwort.includes("<") ? antwort : T("Das hat nicht geklappt. Bitte noch einmal versuchen."));
  };
  const tun = async (arbeit) => {
    if (laeuft) return;
    laeuft = true; fehler.textContent = ""; bereich.setAttribute("aria-busy", "true");
    try { await arbeit(); } catch (e) { fehler.textContent = e.message; }
    laeuft = false; bereich.removeAttribute("aria-busy");
  };

  const laden = async (d) => {
    try { return await createImageBitmap(d, { imageOrientation: "from-image" }); }
    catch { return new Promise((ok, nein) => { const i = new Image(); i.onload = () => ok(i); i.onerror = nein; i.src = URL.createObjectURL(d); }); }
  };
  const alsJpeg = (bild) => {
    const f = Math.min(1, 2400 / Math.max(bild.width, bild.height)), c = document.createElement("canvas");
    c.width = Math.round(bild.width * f); c.height = Math.round(bild.height * f);
    const x = c.getContext("2d"); x.fillStyle = "#fff"; x.fillRect(0, 0, c.width, c.height); x.imageSmoothingQuality = "high";
    x.drawImage(bild, 0, 0, c.width, c.height);
    return new Promise((ok, nein) => c.toBlob((b) => (b ? ok(b) : nein(new Error())), "image/jpeg", 0.85));
  };
  const hochladen = (dateien) => tun(async () => {
    const probleme = [];
    for (let i = 0; i < dateien.length; i++) {
      fotoText.textContent = T("Foto {0} von {1} …", i + 1, dateien.length);
      let blob;
      try { blob = await alsJpeg(await laden(dateien[i])); }
      catch { probleme.push(T("„{0}“ kann nicht gelesen werden. Bitte JPG oder PNG verwenden.", dateien[i].name)); continue; }
      const d = new FormData(); d.append("foto", blob, dateien[i].name.replace(/\.[^.]*$/, "") + ".jpg");
      try { await senden("", d); } catch (e) { probleme.push(`${dateien[i].name}: ${e.message}`); break; }
    }
    fotoText.textContent = textVorher;
    if (probleme.length) throw new Error(probleme.join(" "));
  });
  datei.addEventListener("change", () => { const d = Array.from(datei.files); datei.value = ""; if (d.length) hochladen(d); });

  const ordnen = () => tun(async () => {
    const d = new FormData(); galerie.querySelectorAll("[data-id]").forEach((f) => d.append("medium", f.dataset.id));
    await senden("/reihenfolge", d);
  });
  galerie.addEventListener("click", (e) => {
    const b = e.target.closest("button"), f = e.target.closest("[data-id]");
    if (!b || laeuft) return;
    if (b.dataset.schieben) { if (b.dataset.schieben === "1") f.nextElementSibling.after(f); else f.previousElementSibling.before(f); ordnen(); }
    else if (b.dataset.aktion) tun(() => senden(`/${f.dataset.id}/${b.dataset.aktion}`));
  });
  let gezogen = null;
  galerie.addEventListener("dragstart", (e) => { gezogen = laeuft ? null : e.target.closest("[data-id]"); if (gezogen) { e.dataTransfer.effectAllowed = "move"; gezogen.classList.add("zieht"); } });
  galerie.addEventListener("dragover", (e) => {
    if (!gezogen) return;
    e.preventDefault();
    const ziel = e.target.closest("[data-id]");
    if (!ziel || ziel === gezogen) return;
    const r = ziel.getBoundingClientRect();
    if (e.clientX > r.left + r.width / 2) ziel.after(gezogen); else ziel.before(gezogen);
  });
  galerie.addEventListener("drop", (e) => e.preventDefault());
  galerie.addEventListener("dragend", () => { if (gezogen) { gezogen.classList.remove("zieht"); gezogen = null; ordnen(); } });
  // Dateien vom Computer direkt auf den Bereich ziehen
  bereich.addEventListener("dragover", (e) => { if (e.dataTransfer.types.includes("Files")) e.preventDefault(); });
  bereich.addEventListener("drop", (e) => { if (e.dataTransfer.files.length) { e.preventDefault(); hochladen(Array.from(e.dataTransfer.files)); } });

  // ---------- Mediathek
  const dialog = document.querySelector("[data-mediathek-dialog]"), raster = dialog.querySelector("[data-mediathek-raster]"), suche = dialog.querySelector("[data-mediathek-suche]");
  const mehr = dialog.querySelector("[data-mediathek-mehr]"), leer = dialog.querySelector("[data-mediathek-leer]"), ok = dialog.querySelector("[data-mediathek-ok]");
  let gewaehlt = new Set(), abfrage = 0;
  const zeigeWahl = () => { ok.disabled = gewaehlt.size === 0; ok.textContent = gewaehlt.size ? T("{0} hinzufügen", gewaehlt.size) : T("Hinzufügen"); };
  const holen = async (neu) => {
    const nr = ++abfrage;
    try {
      const r = await fetch(`/web/immobilien/mediathek?ab=${neu ? 0 : raster.childElementCount}&q=${encodeURIComponent(suche.value)}`);
      const daten = await r.json();
      if (nr !== abfrage) return;
      if (neu) raster.textContent = "";
      daten.medien.forEach((m) => {
        const l = document.createElement("label"), c = document.createElement("input");
        l.title = m.name; c.type = "checkbox"; c.checked = gewaehlt.has(m.id); c.setAttribute("aria-label", m.name || T("Foto"));
        c.addEventListener("change", () => { if (c.checked) gewaehlt.add(m.id); else gewaehlt.delete(m.id); zeigeWahl(); });
        l.append(c);
        if (m.video) { const s = document.createElement("span"); s.className = "banner-leer"; s.textContent = "Video"; l.append(s); }
        else { const i = document.createElement("img"); i.loading = "lazy"; i.alt = ""; i.src = m.bild; l.append(i); }
        raster.append(l);
      });
      mehr.hidden = !daten.mehr; leer.hidden = raster.childElementCount > 0;
    } catch { if (nr === abfrage) { dialog.close(""); fehler.textContent = T("Die Mediathek konnte nicht geladen werden. Bitte die Seite neu laden."); } }
  };
  bereich.querySelector("[data-mediathek]").addEventListener("click", () => { gewaehlt = new Set(); suche.value = ""; zeigeWahl(); dialog.returnValue = ""; dialog.showModal(); holen(true); });
  let warten; suche.addEventListener("input", () => { clearTimeout(warten); warten = setTimeout(() => holen(true), 250); });
  suche.addEventListener("keydown", (e) => { if (e.key === "Enter") e.preventDefault(); });
  mehr.addEventListener("click", () => holen(false));
  dialog.addEventListener("close", () => {
    if (dialog.returnValue !== "ok" || !gewaehlt.size) return;
    const d = new FormData(); gewaehlt.forEach((i) => d.append("medium", i));
    tun(() => senden("/mediathek", d));
  });
})();
