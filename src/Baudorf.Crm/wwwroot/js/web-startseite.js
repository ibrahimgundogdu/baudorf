// baudorf.de: ein Abschnitt der Startseite. Einträge hinzufügen, verschieben und entfernen gilt erst nach dem Speichern.
(() => {
  "use strict";
  const form = document.querySelector("[data-abschnitt]");
  if (!form) return;
  const feld = { token: form.elements.__RequestVerificationToken.value, knopf: form.querySelector("[data-speichern]") };
  Web.beobachten(form);
  const kopfbild = form.querySelector("[data-kopfbild]");
  if (kopfbild) Web.bildfeld(kopfbild, feld);

  const liste = form.querySelector("[data-eintraege]");
  if (!liste) return;
  const plus = form.querySelector("[data-eintrag-neu]"), vorlage = form.querySelector("[data-eintrag-vorlage]"), hoechstens = Number(liste.dataset.eintraege);
  const ordnen = () => {
    const alle = [...liste.children];
    alle.forEach((e, i) => {
      e.querySelector("[data-eintrag-nr]").textContent = i + 1;
      e.querySelector("[data-hoch]").disabled = i === 0; e.querySelector("[data-runter]").disabled = i === alle.length - 1;
    });
    plus.hidden = alle.length >= hoechstens;
  };
  const einrichten = (e) => {
    if (e.querySelector("[data-bild-url]")) Web.bildfeld(e, feld);
    const schieben = (knopf, tun) => e.querySelector(knopf).addEventListener("click", (k) => {
      tun(); ordnen(); Web.schutz.an();
      const ziel = k.currentTarget.disabled ? e.querySelector("[data-hoch]:enabled, [data-runter]:enabled") : k.currentTarget;
      if (ziel) ziel.focus(); e.scrollIntoView({ block: "nearest" });
    });
    schieben("[data-hoch]", () => e.previousElementSibling.before(e));
    schieben("[data-runter]", () => e.nextElementSibling.after(e));
    e.querySelector("[data-eintrag-weg]").addEventListener("click", () => { e.remove(); ordnen(); Web.schutz.an(); plus.focus(); });
  };
  let nr = 0;
  plus.addEventListener("click", () => {
    const neu = vorlage.content.firstElementChild.cloneNode(true);
    neu.innerHTML = neu.innerHTML.replaceAll("__nr__", `n${++nr}`);
    liste.append(neu); einrichten(neu); ordnen();
    neu.querySelector("input:not([type=hidden]):not([type=file]), textarea").focus();
  });
  [...liste.children].forEach(einrichten); ordnen();
})();
