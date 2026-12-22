// Baudorf ID — kleine Helfer ohne Framework (progressive Verbesserung: alles funktioniert auch ohne JS).
(function () {
  'use strict';

  // 6-stellige Code-Eingabe: eine echte <input> (Autofill/Einfügen funktionieren nativ),
  // darüber sechs dekorative Felder.
  document.querySelectorAll('[data-otp]').forEach(function (wrap) {
    var input = wrap.querySelector('input');
    if (!input) return;
    var boxes = document.createElement('div');
    boxes.className = 'otp__boxes';
    boxes.setAttribute('aria-hidden', 'true');
    var cells = [];
    for (var i = 0; i < 6; i++) {
      if (i === 3) { var d = document.createElement('span'); d.className = 'otp__dash'; d.textContent = '–'; boxes.appendChild(d); }
      var c = document.createElement('span'); c.className = 'otp__box'; cells.push(c); boxes.appendChild(c);
    }
    wrap.appendChild(boxes);
    wrap.classList.add('is-enhanced');

    function render() {
      var v = input.value.replace(/\D/g, '').slice(0, 6);
      if (v !== input.value) input.value = v;
      var focused = document.activeElement === input;
      cells.forEach(function (cell, idx) {
        cell.textContent = v[idx] || '';
        cell.classList.toggle('is-active', focused && idx === Math.min(v.length, 5));
      });
      if (v.length === 6 && wrap.hasAttribute('data-autosubmit') && !wrap.dataset.sent) {
        wrap.dataset.sent = '1';
        var form = input.form;
        if (form) (form.requestSubmit ? form.requestSubmit() : form.submit());
      }
      if (v.length < 6) delete wrap.dataset.sent;
    }
    ['input', 'focus', 'blur', 'keyup'].forEach(function (e) { input.addEventListener(e, render); });
    render();
  });

  // Countdown für "Code erneut senden".
  document.querySelectorAll('[data-countdown]').forEach(function (btn) {
    var left = parseInt(btn.getAttribute('data-countdown'), 10) || 0;
    var label = btn.textContent;
    var target = btn.getAttribute('data-countdown-target');
    var note = target ? document.querySelector(target) : null;
    function tick() {
      if (left <= 0) { btn.disabled = false; btn.textContent = label; if (note) note.textContent = ''; return; }
      btn.disabled = true;
      var m = Math.floor(left / 60), s = ('0' + (left % 60)).slice(-2);
      if (note) note.textContent = 'Erneut möglich in ' + m + ':' + s; else btn.textContent = label + ' (' + m + ':' + s + ')';
      left--; setTimeout(tick, 1000);
    }
    tick();
  });

  // In die Zwischenablage kopieren.
  document.querySelectorAll('[data-copy]').forEach(function (btn) {
    btn.addEventListener('click', function () {
      var src = document.querySelector(btn.getAttribute('data-copy'));
      var text = src ? (src.getAttribute('data-value') || src.innerText) : '';
      if (!navigator.clipboard) return;
      navigator.clipboard.writeText(text.trim()).then(function () {
        var old = btn.textContent; btn.textContent = 'Kopiert';
        setTimeout(function () { btn.textContent = old; }, 1600);
      });
    });
  });

  // Bestätigungsdialog für destruktive Aktionen.
  document.querySelectorAll('form[data-confirm]').forEach(function (form) {
    form.addEventListener('submit', function (e) {
      if (!window.confirm(form.getAttribute('data-confirm'))) e.preventDefault();
    });
  });
  // Doppeltes Absenden verhindern (Auto-Submit bei 6 Ziffern + Enter/Klick → zweiter POST
  // überschreibt die erfolgreiche Weiterleitung mit einer Fehlerseite).
  document.addEventListener('submit', function (e) {
    var form = e.target;
    if (e.defaultPrevented || !(form instanceof HTMLFormElement)) return;
    if (form.dataset.submitting) { e.preventDefault(); return; }
    form.dataset.submitting = '1';
    form.querySelectorAll('button[type=submit], button:not([type])').forEach(function (b) { b.setAttribute('aria-busy', 'true'); });
    // Zurück-Navigation (bfcache) darf das Formular nicht dauerhaft sperren.
    window.addEventListener('pageshow', function () { delete form.dataset.submitting; }, { once: true });
  });

  // Nach Front-Channel-Logout automatisch weiter (wartet kurz auf die Abmelde-Frames).
  var redirect = document.querySelector('[data-redirect]');
  var target = redirect ? redirect.getAttribute('data-redirect') : '';
  if (target) {
    var frames = Array.prototype.slice.call(document.querySelectorAll('iframe'));
    var pending = frames.length, done = false;
    var go = function () { if (!done) { done = true; window.location.assign(target); } };
    frames.forEach(function (f) { f.addEventListener('load', function () { if (--pending <= 0) setTimeout(go, 300); }); });
    setTimeout(go, pending ? 3000 : 600);
  }
})();
