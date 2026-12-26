// baudorf.de: Mediathek. Mehrere Fotos und Videos hochladen, eine Datei ersetzen.
(() => {
  "use strict";
  const form = document.querySelector("[data-hochladen], [data-ersetzen]");
  if (!form) return;
  const datei = form.querySelector("[data-foto-datei]"), text = form.querySelector("[data-foto-text]"), fehler = document.querySelector("[data-foto-fehler]");
  const vorher = text.textContent, token = form.elements.__RequestVerificationToken.value;
  let laeuft = false;
  const tun = async (arbeit) => {
    if (laeuft) return;
    laeuft = true; fehler.textContent = ""; datei.disabled = true; form.setAttribute("aria-busy", "true");
    try { await arbeit(); } catch (e) { fehler.textContent = e.message; }
    laeuft = false; datei.disabled = false; form.removeAttribute("aria-busy"); text.textContent = vorher;
  };
  const gewaehlt = (tat) => datei.addEventListener("change", () => { const d = [...datei.files]; datei.value = ""; if (d.length) tat(d); });

  if (form.dataset.ersetzen) {
    gewaehlt(([d]) => { if (confirm(form.dataset.frageErsetzen)) tun(async () => {
      await Web.hochladen(d, { url: form.dataset.ersetzen, token, typ: form.dataset.mime, melden: (t) => { text.textContent = t; } });
      location.reload();
    }); });
    return;
  }

  const hochladen = (dateien) => tun(async () => {
    const probleme = []; let fertig = 0;
    for (const [i, d] of dateien.entries()) {
      try { await Web.hochladen(d, { token, melden: (t) => { text.textContent = dateien.length > 1 ? `${i + 1}/${dateien.length}: ${t}` : t; } }); fertig++; }
      catch (e) { probleme.push(e.message.includes(d.name) ? e.message : `${d.name}: ${e.message}`); }
    }
    if (fertig && !probleme.length) { location.assign("/web/medien"); return; }
    if (fertig) {
      const neu = new DOMParser().parseFromString(await (await fetch("/web/medien")).text(), "text/html").querySelector("[data-medien]");
      if (neu) { document.querySelector("[data-medien]").replaceWith(neu); history.replaceState(null, "", "/web/medien"); }
    }
    throw new Error(probleme.join("\n"));
  });
  gewaehlt(hochladen);
  // Dateien vom Computer direkt auf die Seite ziehen
  addEventListener("dragover", (e) => { if (e.dataTransfer.types.includes("Files")) e.preventDefault(); });
  addEventListener("drop", (e) => { if (e.dataTransfer.files.length) { e.preventDefault(); hochladen([...e.dataTransfer.files]); } });
})();
