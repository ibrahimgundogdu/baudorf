// baudorf.de: Formular mit Warnung bei ungespeicherten Eingaben und, wenn vorhanden, Texteditor und Bild.
(() => {
  "use strict";
  const form = document.querySelector("[data-web-formular]");
  if (!form) return;
  Web.beobachten(form);
  if (form.querySelector("[data-editor]")) Web.editor(form.querySelector("[data-text]"), form.querySelector("[data-editor]"));
  if (form.querySelector("[data-bild-url]")) Web.bildfeld(form, { token: form.elements.__RequestVerificationToken.value, knopf: form.querySelector("[data-speichern]") });
})();
