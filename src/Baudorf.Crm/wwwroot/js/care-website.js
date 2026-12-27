// baudorf-propertycare.de: Formulare der Website-Inhalte. Nutzt web-gemeinsam.js (Editor, Warnung, Senden).
// Fotos werden im Browser in drei Größen verkleinert (entfernt auch GPS-Daten), sofort hochgeladen und gelten erst nach dem Speichern.
(() => {
  "use strict";
  const GROESSEN = [480, 960, 1600], MIN = 700;
  const laden = async (d) => {
    try { return await createImageBitmap(d, { imageOrientation: "from-image" }); }
    catch { return new Promise((ok, nein) => { const i = new Image(); i.onload = () => ok(i); i.onerror = nein; i.src = URL.createObjectURL(d); }); }
  };
  const alsJpeg = (bild, breite) => {
    const c = document.createElement("canvas");
    c.width = breite; c.height = Math.round(bild.height * breite / bild.width);
    const x = c.getContext("2d"); x.fillStyle = "#fff"; x.fillRect(0, 0, c.width, c.height); x.imageSmoothingQuality = "high";
    x.drawImage(bild, 0, 0, c.width, c.height);
    return new Promise((ok, nein) => c.toBlob((b) => (b ? ok(b) : nein(new Error())), "image/jpeg", 0.84));
  };

  document.querySelectorAll("[data-care-formular]").forEach((form) => {
    Web.beobachten(form);
    form.querySelectorAll("[data-editor]").forEach((e) => Web.editor(e.parentElement.querySelector("[data-text]"), e));
    const feld = form.querySelector("[data-foto-feld]");
    if (!feld) return;
    const suche = (n) => feld.querySelector(`[data-foto-${n}]`), knopf = form.querySelector("[data-speichern]");
    const id = suche("id"), bild = suche("bild"), weg = suche("weg"), datei = suche("datei"), text = suche("text"), fehler = suche("fehler");
    const setzen = (wert, url) => { id.value = wert; bild.src = url; weg.hidden = !wert; knopf.disabled = false; Web.schutz.an(); };
    weg.addEventListener("click", () => { fehler.textContent = ""; text.textContent = T("Foto hochladen"); setzen("", feld.dataset.standard); });
    datei.addEventListener("change", async (e) => {
      e.stopPropagation();
      const d = datei.files[0]; datei.value = "";
      if (!d || feld.hasAttribute("aria-busy")) return;
      const vorher = text.textContent, gesperrt = knopf.disabled;
      fehler.textContent = ""; feld.setAttribute("aria-busy", "true"); knopf.disabled = true; text.textContent = T("Foto wird vorbereitet …");
      try {
        let b;
        try { b = await laden(d); } catch { throw new Error(T("Dieses Bild kann nicht gelesen werden. Bitte JPG oder PNG verwenden.")); }
        if (b.width < MIN) throw new Error(T("Das Foto ist nur {0} Pixel breit. Es muss mindestens {1} Pixel breit sein.", b.width, MIN));
        const f = new FormData();
        f.append("breite", Math.min(GROESSEN[2], b.width));
        for (const g of GROESSEN) f.append("bild" + g, await alsJpeg(b, Math.min(g, b.width)), g + ".jpg");
        text.textContent = T("Wird gespeichert …");
        const r = JSON.parse(await Web.senden("/care/fotos/hochladen", f, form.elements.__RequestVerificationToken.value));
        setzen(r.id, r.url); text.textContent = T("Anderes Foto wählen");
      } catch (x) { fehler.textContent = x.message; text.textContent = vorher; knopf.disabled = gesperrt; }
      feld.removeAttribute("aria-busy");
    });
  });
})();
