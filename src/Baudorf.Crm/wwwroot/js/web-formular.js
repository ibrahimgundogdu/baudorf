// baudorf.de: Formular mit Texteditor und einem Bild (Blog, Leistungen, Team).
(() => {
  "use strict";
  const form = document.querySelector("[data-web-formular]");
  if (!form) return;
  Web.beobachten(form);
  Web.editor(form.querySelector("[data-text]"), form.querySelector("[data-editor]"));
  Web.bildfeld(form, { token: form.elements.__RequestVerificationToken.value, knopf: form.querySelector("[data-speichern]") });
})();
