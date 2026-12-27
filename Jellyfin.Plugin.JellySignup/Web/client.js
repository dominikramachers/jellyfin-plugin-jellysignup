/* JellySignup: Zahl-Badge für Admins am Avatar und am Menüeintrag. Eingetragen über File Transformation. */
(function () {
    'use strict';
    if (window.__jellySignupLoaded) { return; }
    window.__jellySignupLoaded = true;

    var open = 0, lastUser = null, isAdmin = false, lastFetch = 0;
    var TARGETS = '.headerUserButton, button[aria-controls="app-user-menu"], a[href*="configurationpage?name=JellySignup"]';

    // Bietet die Anmeldeseite unseren Reset an, verschwindet Jellyfins eigener Knopf, auch wenn das eigene
    // CSS in diesem Tab noch nicht neu geladen ist. Sonst stünde "Passwort vergessen" doppelt da.
    var style = document.createElement('style');
    style.textContent = '#loginPage#loginPage:has(a[href="../JellySignup/Reset"]) .btnForgotPassword{display:none!important}';
    document.head.appendChild(style);

    // Jellyfin öffnet Links im Anmeldehinweis in einem neuen Tab. Unsere sollen im selben bleiben.
    document.addEventListener('click', function (e) {
        var link = e.target.closest && e.target.closest('a[href^="../JellySignup/"]');
        if (link) { link.target = '_self'; }
    }, true);

    function userId() {
        var c = window.ApiClient;
        try {
            return c && c.accessToken && c.accessToken() ? (c.getCurrentUserId() || null) : null;
        } catch (e) { return null; }
    }

    function render() {
        document.querySelectorAll('.jsu-badge').forEach(function (b) {
            if (!open || !b.parentNode.matches(TARGETS)) { b.remove(); }
        });
        if (!open) { return; }
        document.querySelectorAll(TARGETS).forEach(function (el) {
            var badge = el.querySelector('.jsu-badge');
            if (!badge) {
                badge = document.createElement('span');
                badge.className = 'jsu-badge';
                badge.style.cssText = 'display:inline-block;min-width:1.4em;height:1.4em;line-height:1.4em;border-radius:.7em;padding:0 .3em;' +
                    'background:#d32f2f;color:#fff;font-size:11px;font-weight:700;text-align:center;pointer-events:none;box-sizing:border-box;margin-left:.4em';
                if (el.tagName === 'BUTTON') {
                    el.style.position = 'relative';
                    el.style.overflow = 'visible';
                    badge.style.position = 'absolute';
                    badge.style.top = '0';
                    badge.style.right = '0';
                }
                el.appendChild(badge);
            }
            if (badge.textContent !== String(open)) { badge.textContent = String(open); }
        });
    }

    function fetchCount() {
        var uid = userId();
        if (!uid) { open = 0; lastUser = null; isAdmin = false; return; }
        var c = window.ApiClient;
        if (uid !== lastUser) {
            lastUser = uid; isAdmin = false; open = 0; lastFetch = 0;
            c.getCurrentUser().then(function (u) {
                isAdmin = !!(u && u.Policy && u.Policy.IsAdministrator);
                fetchCount();
            }, function () { lastUser = null; });
            return;
        }
        if (!isAdmin || Date.now() - lastFetch < 30000) { return; }
        lastFetch = Date.now();
        c.ajax({ type: 'GET', url: c.getUrl('JellySignup/Admin/Count'), dataType: 'json' }).then(function (r) {
            open = (r && (r.Open !== undefined ? r.Open : r.open)) || 0;
            render();
        }, function () { /* Plugin fehlt oder Server weg: kein Badge */ });
    }

    window.addEventListener('jellysignup:changed', function () { lastFetch = 0; fetchCount(); });
    setInterval(function () { fetchCount(); render(); }, 2000);
}());
