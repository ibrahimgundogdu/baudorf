// baudorf.de: Bausteine für alle Formulare des Arbeitsbereichs (Texteditor, Foto verkleinern, Mediathek).
window.Web = (() => {
  "use strict";
  // Rückfrage vor dem Löschen. Läuft vor den Prüfungen der einzelnen Seiten.
  document.querySelectorAll("form[data-frage]").forEach((f) => f.addEventListener("submit", (e) => { if (confirm(f.dataset.frage)) schutz.aus(); else e.preventDefault(); }));

  // Warnung beim Verlassen mit ungespeicherten Eingaben
  const schutz = { offen: false, an() { this.offen = true; }, aus() { this.offen = false; } };
  window.addEventListener("beforeunload", (e) => { if (schutz.offen) e.preventDefault(); });
  const beobachten = (form) => { ["input", "change"].forEach((n) => form.addEventListener(n, () => schutz.an())); form.addEventListener("submit", () => schutz.aus()); };

  // Das Textfeld bleibt unberührt, solange niemand im Editor tippt
  const editor = (text, platz) => {
    if (!window.Quill) return;
    const q = new Quill(platz, { theme: "snow", modules: { toolbar: [[{ header: [2, 3, false] }], ["bold", "italic", "underline"], [{ list: "ordered" }, { list: "bullet" }], ["link"], ["clean"]] } });
    q.clipboard.dangerouslyPasteHTML(text.value, "silent");
    q.root.setAttribute("aria-labelledby", text.getAttribute("aria-labelledby"));
    text.hidden = true;
    q.on("text-change", (_a, _b, quelle) => {
      if (quelle !== "user") return;
      text.value = q.getText().trim() || q.root.querySelector("img") ? q.root.innerHTML : "";
      schutz.an();
    });
  };

  const laden = async (d) => {
    try { return await createImageBitmap(d, { imageOrientation: "from-image" }); }
    catch { return new Promise((ok, nein) => { const i = new Image(); i.onload = () => ok(i); i.onerror = nein; i.src = URL.createObjectURL(d); }); }
  };
  // typ leer = JPEG, bei durchsichtigen Stellen (Logos) PNG
  const alsBild = async (datei, typ) => {
    const bild = await laden(datei);
    const f = Math.min(1, 2400 / Math.max(bild.width, bild.height)), c = document.createElement("canvas");
    c.width = Math.round(bild.width * f); c.height = Math.round(bild.height * f);
    const x = c.getContext("2d"); x.imageSmoothingQuality = "high";
    x.drawImage(bild, 0, 0, c.width, c.height);
    if (!typ) typ = /jpe?g$/.test(datei.type) || !x.getImageData(0, 0, c.width, c.height).data.some((w, i) => i % 4 === 3 && w < 250) ? "image/jpeg" : "image/png";
    if (typ === "image/jpeg") { x.globalCompositeOperation = "destination-over"; x.fillStyle = "#fff"; x.fillRect(0, 0, c.width, c.height); }
    return new Promise((ok, nein) => c.toBlob((b) => (b ? ok(b) : nein(new Error())), typ, 0.85));
  };
  const alsJpeg = (datei) => alsBild(datei, "image/jpeg");

  // fetch kennt keinen Fortschritt beim Hochladen
  const mitFortschritt = (url, daten, fortschritt) => new Promise((ok, nein) => {
    const x = new XMLHttpRequest();
    x.open("POST", url); x.setRequestHeader("X-Requested-With", "fetch");
    x.upload.addEventListener("progress", (e) => fortschritt(e.loaded / e.total));
    x.addEventListener("load", () => ok({ ok: x.status >= 200 && x.status < 300, status: x.status, redirected: x.responseURL !== new URL(url, location).href, text: async () => x.responseText }));
    x.addEventListener("error", nein); x.addEventListener("abort", nein);
    x.send(daten);
  });

  // Schickt ein Formular und liefert den Text der Antwort; Fehler kommen als verständlicher Satz
  const senden = async (url, daten, token, fortschritt) => {
    daten.append("__RequestVerificationToken", token);
    let r;
    try { r = await (fortschritt ? mitFortschritt(url, daten, fortschritt) : fetch(url, { method: "POST", body: daten, headers: { "X-Requested-With": "fetch" } })); }
    catch { throw new Error(T("Keine Verbindung. Bitte noch einmal versuchen.")); }
    const antwort = await r.text();
    if (r.ok && !r.redirected) return antwort;
    throw new Error(r.status === 401 || r.redirected || (r.status === 400 && !antwort) ? T("Die Anmeldung ist abgelaufen. Bitte die Seite neu laden und noch einmal anmelden.")
      : r.status === 400 && antwort.length < 300 && !antwort.includes("<") ? antwort : T("Das hat nicht geklappt. Bitte noch einmal versuchen."));
  };

  // Ein Foto (verkleinert) oder Video (unverändert) hochladen; melden() bekommt den Stand als Text
  let laeuft = 0;
  window.addEventListener("beforeunload", (e) => { if (laeuft) e.preventDefault(); });
  const hochladen = async (d, { url = "/web/mediathek", token, typ, melden }) => {
    const video = d.type.startsWith("video/") || /\.(mp4|m4v|mov|webm)$/i.test(d.name), f = new FormData();
    if (typ && video !== typ.startsWith("video/")) throw new Error(T("Die neue Datei muss dasselbe Format haben wie die alte."));
    laeuft++;
    try {
      if (video) {
        if (d.size > 80 * 1024 * 1024) throw new Error(T("„{0}“ ist größer als 80 MB. Bitte das Video kürzen oder kleiner speichern.", d.name));
        f.append("foto", d, d.name);
      } else {
        melden(T("Foto wird vorbereitet …"));
        let blob;
        try { blob = await alsBild(d, typ); } catch { throw new Error(T("„{0}“ kann nicht gelesen werden. Bitte JPG oder PNG verwenden.", d.name)); }
        f.append("foto", blob, d.name.replace(/\.[^.]*$/, "") + (blob.type === "image/png" ? ".png" : ".jpg"));
      }
      return await senden(url, f, token, (n) => melden(n < 1 ? T("Lädt {0} %", Math.floor(n * 100)) : T("Wird gespeichert …")));
    } finally { laeuft--; }
  };

  // Auswahl aus der Mediathek: öffnen() → fertig([{ id, url, bild }])
  const mediathek = ({ einzeln = false, videos = !einzeln, fertig, fehler }) => {
    const dialog = document.querySelector("[data-mediathek-dialog]"), raster = dialog.querySelector("[data-mediathek-raster]"), suche = dialog.querySelector("[data-mediathek-suche]");
    const mehr = dialog.querySelector("[data-mediathek-mehr]"), leer = dialog.querySelector("[data-mediathek-leer]"), ok = dialog.querySelector("[data-mediathek-ok]");
    let gewaehlt = new Map(), abfrage = 0, ab = 0, warten, offen = false; // mehrere Felder teilen sich den Dialog
    const zeigeWahl = () => { ok.disabled = gewaehlt.size === 0; ok.textContent = einzeln ? T("Übernehmen") : gewaehlt.size ? T("{0} hinzufügen", gewaehlt.size) : T("Hinzufügen"); };
    const holen = async (neu) => {
      const nr = ++abfrage;
      if (neu) ab = 0;
      try {
        const r = await fetch(`/web/mediathek?ab=${ab}&bilder=${!videos}&q=${encodeURIComponent(suche.value)}`);
        const daten = await r.json();
        if (nr !== abfrage) return;
        if (neu) raster.textContent = "";
        ab += daten.medien.length;
        daten.medien.forEach((m) => {
          const l = document.createElement("label"), c = document.createElement("input");
          l.title = m.name; c.type = einzeln ? "radio" : "checkbox"; if (einzeln) c.name = "medium"; c.checked = gewaehlt.has(m.id); c.setAttribute("aria-label", m.name || T("Foto"));
          c.addEventListener("change", () => { if (einzeln) gewaehlt.clear(); if (c.checked) gewaehlt.set(m.id, m); else gewaehlt.delete(m.id); zeigeWahl(); });
          l.append(c);
          if (m.video) { const s = document.createElement("span"); s.className = "banner-leer"; s.textContent = "Video"; l.append(s); }
          else { const i = document.createElement("img"); i.loading = "lazy"; i.alt = ""; i.src = m.bild; l.append(i); }
          raster.append(l);
        });
        mehr.hidden = !daten.mehr; leer.hidden = raster.childElementCount > 0;
      } catch { if (nr === abfrage) { dialog.close(""); fehler(T("Die Mediathek konnte nicht geladen werden. Bitte die Seite neu laden.")); } }
    };
    suche.addEventListener("input", () => { if (!offen) return; clearTimeout(warten); warten = setTimeout(() => holen(true), 250); });
    suche.addEventListener("keydown", (e) => { if (e.key === "Enter") e.preventDefault(); });
    mehr.addEventListener("click", () => { if (offen) holen(false); });
    dialog.addEventListener("close", () => { if (!offen) return; offen = false; abfrage++; if (dialog.returnValue === "ok" && gewaehlt.size) fertig(Array.from(gewaehlt.values())); });
    return () => { offen = true; gewaehlt = new Map(); suche.value = ""; zeigeWahl(); dialog.returnValue = ""; dialog.showModal(); holen(true); };
  };

  // Ein Bildfeld (_WebBild): das Bild kommt sofort in die Mediathek und gilt erst nach dem Speichern
  const bildfeld = (platz, { token, knopf }) => {
    const suche = (n) => platz.querySelector(`[data-${n}]`);
    const feld = suche("bild-url"), bild = suche("bild"), video = suche("video"), weg = suche("bild-weg"), fehler = suche("foto-fehler"), datei = suche("foto-datei"), fotoText = suche("foto-text"), textVorher = fotoText.textContent;
    const setzen = (url, anzeige, istVideo) => {
      feld.value = url; weg.hidden = !url; bild.hidden = !url || istVideo; if (url && !istVideo) bild.src = anzeige;
      if (video) { video.hidden = !istVideo; if (istVideo) video.src = anzeige; else video.removeAttribute("src"); }
      fehler.textContent = ""; schutz.an();
    };
    weg.addEventListener("click", () => setzen("", "", false));
    datei.addEventListener("change", async () => {
      const d = datei.files[0]; datei.value = "";
      if (!d || knopf.disabled) return;
      fehler.textContent = ""; knopf.disabled = true;
      try {
        const m = JSON.parse(await hochladen(d, { token, typ: video ? undefined : "image/jpeg", melden: (t) => { fotoText.textContent = t; } })); setzen(m.url, m.bild, m.video);
      } catch (e) { fehler.textContent = e.message; }
      fotoText.textContent = textVorher; knopf.disabled = false;
    });
    suche("mediathek").addEventListener("click", mediathek({ einzeln: true, videos: !!video, fehler: (t) => { fehler.textContent = t; }, fertig: ([m]) => setzen(m.url, m.bild, m.video) }));
  };

  return { schutz, beobachten, editor, alsJpeg, senden, hochladen, mediathek, bildfeld };
})();
