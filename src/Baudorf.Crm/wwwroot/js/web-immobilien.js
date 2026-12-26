// baudorf.de: Immobilien bearbeiten. Fotos werden im Browser verkleinert und einzeln als JPEG geschickt
// (entfernt auch GPS-Daten); der Server antwortet immer mit der neu gezeichneten Galerie.
(() => {
  "use strict";
  const form = document.querySelector("[data-inserat]");
  if (!form) return;
  Web.beobachten(form);
  let laeuft = false;
  window.addEventListener("beforeunload", (e) => { if (laeuft) e.preventDefault(); });

  // ---------- Status Off-Market: Details sind immer gesperrt (der Server erzwingt es ebenfalls)
  const el = form.elements, hinweis = form.querySelector("[data-offmarket-hinweis]");
  const sperre = form.querySelector('input[type=checkbox][name="IstOffMarket"]');
  let gewaehlt = sperre.checked;
  const pruefe = () => {
    const fest = el.Status.value === "OffMarket";
    sperre.checked = fest || gewaehlt;
    sperre.setAttribute("aria-disabled", fest);
    hinweis.hidden = !fest;
  };
  sperre.addEventListener("change", () => { if (el.Status.value !== "OffMarket") gewaehlt = sperre.checked; pruefe(); });
  el.Status.addEventListener("change", pruefe); pruefe();

  Web.editor(el.Beschreibung, form.querySelector("[data-editor]"));

  // ---------- Fotos
  const bereich = document.querySelector("[data-fotos]");
  if (!bereich) return;
  const basis = bereich.dataset.fotos, galerie = bereich.querySelector("[data-galerie]"), fehler = bereich.querySelector("[data-foto-fehler]");
  const datei = bereich.querySelector("[data-foto-datei]"), fotoText = bereich.querySelector("[data-foto-text]"), textVorher = fotoText.textContent;

  const senden = async (weg, daten = new FormData()) => { galerie.innerHTML = await Web.senden(basis + weg, daten, el.__RequestVerificationToken.value); };
  const tun = async (arbeit) => {
    if (laeuft) return;
    laeuft = true; fehler.textContent = ""; bereich.setAttribute("aria-busy", "true");
    try { await arbeit(); } catch (e) { fehler.textContent = e.message; }
    laeuft = false; bereich.removeAttribute("aria-busy");
  };

  const hochladen = (dateien) => tun(async () => {
    const probleme = [];
    for (let i = 0; i < dateien.length; i++) {
      fotoText.textContent = T("Foto {0} von {1} …", i + 1, dateien.length);
      let blob;
      try { blob = await Web.alsJpeg(dateien[i]); }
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
  bereich.querySelector("[data-mediathek]").addEventListener("click", Web.mediathek({
    fehler: (t) => { fehler.textContent = t; },
    fertig: (medien) => { const d = new FormData(); medien.forEach((m) => d.append("medium", m.id)); tun(() => senden("/mediathek", d)); },
  }));
})();
