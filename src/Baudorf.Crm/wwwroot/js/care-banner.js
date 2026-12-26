// Property Care: Startseiten-Banner bearbeiten. Live-Vorschau; das Foto wird im Browser in drei
// Größen als JPEG verkleinert (entfernt auch GPS-Daten) und mit den Texten zusammen gespeichert.
(() => {
  "use strict";
  const form = document.querySelector("[data-banner]");
  if (!form) return;
  const vorschau = Array.from(document.querySelectorAll("[data-vorschau]"));
  const fehler = form.querySelector("[data-fehler]"), knopf = form.querySelector("[data-speichern]"), fotoText = form.querySelector("[data-foto-text]");
  let foto = null, geaendert = false;

  const zeichne = () => vorschau.forEach((v) => {
    v.querySelectorAll("[data-v]").forEach((el) => {
      const wert = form.elements[el.dataset.v].value.trim();
      el.textContent = "";
      if (el.dataset.v !== "TitelDe") { el.textContent = wert; return; }
      const zeilen = wert.split("\n").map((z) => z.trim()).filter(Boolean), letzte = zeilen.pop() || "", i = letzte.lastIndexOf(" ");
      zeilen.forEach((z) => el.append(z, document.createElement("br")));
      const gold = document.createElement("em"); gold.textContent = letzte.slice(i + 1);
      el.append(letzte.slice(0, i + 1), gold);
    });
    v.querySelector("img").style.objectPosition = `${form.elements.FokusX.value}% ${form.elements.FokusY.value}%`;
  });
  form.addEventListener("input", () => { geaendert = true; zeichne(); });
  zeichne();

  const laden = async (datei) => {
    try { return await createImageBitmap(datei, { imageOrientation: "from-image" }); }
    catch { return new Promise((ok, nein) => { const i = new Image(); i.onload = () => ok(i); i.onerror = nein; i.src = URL.createObjectURL(datei); }); }
  };
  const alsJpeg = (bild, breite) => {
    const c = document.createElement("canvas");
    c.width = breite; c.height = Math.round(bild.height * breite / bild.width);
    const x = c.getContext("2d"); x.fillStyle = "#111d1a"; x.fillRect(0, 0, c.width, c.height); x.imageSmoothingQuality = "high";
    x.drawImage(bild, 0, 0, c.width, c.height);
    return new Promise((ok, nein) => c.toBlob((b) => (b ? ok(b) : nein(new Error("leer"))), "image/jpeg", 0.82));
  };

  form.querySelector("[data-foto]").addEventListener("change", async (e) => {
    const datei = e.target.files[0]; e.target.value = "";
    if (!datei) return;
    fehler.textContent = ""; knopf.disabled = true;
    const vorher = fotoText.textContent; fotoText.textContent = T("Foto wird vorbereitet …");
    try {
      const bild = await laden(datei);
      if (bild.width < 1280) { fehler.textContent = T("Das Foto ist nur {0} Pixel breit. Es muss mindestens 1280 Pixel breit sein.", bild.width); fotoText.textContent = vorher; return; }
      if (bild.width < bild.height) { fehler.textContent = T("Bitte ein Foto im Querformat wählen."); fotoText.textContent = vorher; return; }
      const breite = Math.min(2000, bild.width);
      foto = { breite, dateien: { bild800: await alsJpeg(bild, 800), bild1280: await alsJpeg(bild, 1280), bild2000: await alsJpeg(bild, breite) } };
      const url = URL.createObjectURL(foto.dateien.bild1280);
      vorschau.forEach((v) => { const i = v.querySelector("img"); i.src = url; i.hidden = false; });
      geaendert = true; fotoText.textContent = T("Anderes Foto wählen");
    } catch { fehler.textContent = T("Dieses Bild kann nicht gelesen werden. Bitte JPG oder PNG verwenden."); fotoText.textContent = vorher; }
    finally { knopf.disabled = false; }
  });

  form.addEventListener("submit", async (e) => {
    e.preventDefault();
    if (knopf.disabled) return;
    fehler.textContent = ""; knopf.disabled = true; knopf.textContent = T("Wird gespeichert …");
    const daten = new FormData(form);
    if (foto) { daten.append("breite", foto.breite); Object.entries(foto.dateien).forEach(([n, b]) => daten.append(n, b, n + ".jpg")); }
    let grund = T("Keine Verbindung. Bitte noch einmal versuchen, Ihre Eingaben bleiben stehen.");
    try {
      const r = await fetch(form.action, { method: "POST", body: daten, headers: { "X-Requested-With": "fetch" } });
      if (r.ok && (r.headers.get("content-type") || "").includes("json")) { geaendert = false; location.href = (await r.json()).url; return; }
      const text = await r.text();
      grund = r.status === 401 || (r.status === 400 && !text) ? T("Die Anmeldung ist abgelaufen. Bitte die Seite neu laden und noch einmal anmelden.")
        : r.status === 400 && text.length < 300 && !text.includes("<") ? text : T("Das Banner konnte nicht gespeichert werden. Bitte noch einmal versuchen.");
    } catch { /* offline */ }
    fehler.textContent = grund; knopf.disabled = false; knopf.textContent = T("Speichern");
  });
  window.addEventListener("beforeunload", (e) => { if (geaendert) e.preventDefault(); });
  document.querySelectorAll("form[data-frage]").forEach((f) => f.addEventListener("submit", (e) => { if (confirm(f.dataset.frage)) geaendert = false; else e.preventDefault(); }));
})();
