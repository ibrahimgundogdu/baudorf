// baudorf.de: Formular mit Texteditor und, wenn vorhanden, einem Bild (Blog, Leistungen, Team, Rechtstexte).
(() => {
  "use strict";
  const form = document.querySelector("[data-web-formular]");
  if (!form) return;
  Web.beobachten(form);
  Web.editor(form.querySelector("[data-text]"), form.querySelector("[data-editor]"));
  if (form.querySelector("[data-bild-url]")) Web.bildfeld(form, { token: form.elements.__RequestVerificationToken.value, knopf: form.querySelector("[data-speichern]") });
})();
