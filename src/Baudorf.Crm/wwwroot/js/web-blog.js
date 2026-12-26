// baudorf.de: Blogbeitrag bearbeiten. Das Titelbild kommt sofort in die Mediathek und gilt für den Beitrag erst nach dem Speichern.
(() => {
  "use strict";
  const form = document.querySelector("[data-beitrag]");
  if (!form) return;
  const el = form.elements, token = el.__RequestVerificationToken.value;
  Web.beobachten(form);
  Web.editor(el.Body, form.querySelector("[data-editor]"));

  const bild = form.querySelector("[data-bild]"), weg = form.querySelector("[data-bild-weg]"), fehler = form.querySelector("[data-foto-fehler]");
  const datei = form.querySelector("[data-foto-datei]"), fotoText = form.querySelector("[data-foto-text]"), knopf = form.querySelector("[data-speichern]"), textVorher = fotoText.textContent;
  const setzen = (url, anzeige) => { el.CoverUrl.value = url; bild.hidden = weg.hidden = !url; if (url) bild.src = anzeige; Web.schutz.an(); };
  weg.addEventListener("click", () => setzen("", ""));
  datei.addEventListener("change", async () => {
    const d = datei.files[0]; datei.value = "";
    if (!d || knopf.disabled) return;
    fehler.textContent = ""; knopf.disabled = true; fotoText.textContent = T("Foto wird vorbereitet …");
    try {
      let blob;
      try { blob = await Web.alsJpeg(d); } catch { throw new Error(T("„{0}“ kann nicht gelesen werden. Bitte JPG oder PNG verwenden.", d.name)); }
      const f = new FormData(); f.append("foto", blob, d.name.replace(/\.[^.]*$/, "") + ".jpg");
      const m = JSON.parse(await Web.senden("/web/mediathek", f, token)); setzen(m.url, m.bild);
    } catch (e) { fehler.textContent = e.message; }
    fotoText.textContent = textVorher; knopf.disabled = false;
  });
  form.querySelector("[data-mediathek]").addEventListener("click", Web.mediathek({ einzeln: true, fehler: (t) => { fehler.textContent = t; }, fertig: ([m]) => setzen(m.url, m.bild) }));
})();
