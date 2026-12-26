/* Übernimmt das Aussehen der Anmeldeseite: Die echte Seite wird unsichtbar geladen, danach werden ihre
   Stile, Klassen, Kopfzeile und der Hintergrund hierher kopiert. Damit folgt jede Seite dem aktiven Theme,
   egal ob es aus einem Theme-Plugin, eigenem CSS oder Jellyfin selbst kommt. */
(function () {
    'use strict';
    var root = document.documentElement;
    var finished = false;
    var frame = document.createElement('iframe');

    function finish(themed) {
        if (finished) { return; }
        finished = true;
        if (!themed) { root.classList.add('jsu-fallback'); }
        root.setAttribute('data-jsu-theme', themed ? 'login' : 'fallback');
        root.classList.remove('jsu-loading');
        if (frame.parentNode) { frame.parentNode.removeChild(frame); }
    }

    // Relative Adressen aus eingebettetem CSS gelten im Original relativ zu /web/.
    function absolute(css, base) {
        return css.replace(/url\(\s*(["']?)(?!data:|https?:|blob:|\/|#)([^"')]+)\1\s*\)/g, function (all, q, url) {
            try { return 'url("' + new URL(url, base).href + '")'; } catch (e) { return all; }
        });
    }

    function copyStyles(doc) {
        var waits = [];
        doc.querySelectorAll('link[rel="stylesheet"], style').forEach(function (node) {
            var copy;
            if (node.tagName === 'LINK') {
                copy = document.createElement('link');
                copy.rel = 'stylesheet';
                waits.push(new Promise(function (resolve) { copy.onload = copy.onerror = resolve; }));
                copy.href = node.href;
            } else {
                var css = '';
                try {
                    // Manche Stile existieren nur als Regeln im Speicher, nicht als Text.
                    Array.prototype.forEach.call(node.sheet.cssRules, function (r) { css += r.cssText + '\n'; });
                } catch (e) { css = node.textContent; }
                copy = document.createElement('style');
                copy.textContent = absolute(css, doc.baseURI);
            }
            copy.setAttribute('data-jsu', 'theme');
            document.head.appendChild(copy);
        });
        return Promise.all(waits);
    }

    function copyAttributes(from, to) {
        Array.prototype.forEach.call(from.attributes, function (a) {
            if (a.name === 'class') {
                a.value.split(/\s+/).forEach(function (c) { if (c && c !== 'preload') { to.classList.add(c); } });
            } else if (a.name === 'style' || a.name === 'dir' || a.name.indexOf('data-') === 0) {
                to.setAttribute(a.name, a.value);
            }
        });
    }

    function copyChrome(doc) {
        var background = doc.querySelector('.backgroundContainer');
        var own = document.querySelector('.backgroundContainer');
        if (background && own) {
            own.className = background.className;
            if (background.getAttribute('style')) { own.setAttribute('style', background.getAttribute('style')); }
        }
        var header = doc.querySelector('.skinHeader') || doc.querySelector('header.MuiAppBar-root');
        if (header) {
            var clone = document.importNode(header, true);
            clone.classList.add('jsu-header');
            clone.setAttribute('aria-hidden', 'true');
            document.body.insertBefore(clone, document.getElementById('reactRoot'));
        }
    }

    function harvest(doc) {
        try {
            copyAttributes(doc.documentElement, root);
            copyAttributes(doc.body, document.body);
            var waits = copyStyles(doc);
            copyChrome(doc);
            // Eigene Regeln zur Anordnung nach dem Theme laden.
            document.head.appendChild(document.getElementById('jsuLayout'));
            var timeout = new Promise(function (resolve) { setTimeout(resolve, 4000); });
            Promise.race([waits, timeout]).then(function () { finish(true); });
        } catch (e) {
            finish(false);
        }
    }

    var started = Date.now();
    var lastCount = -1;
    var stable = 0;
    function poll() {
        if (finished) { return; }
        var doc = null;
        try { doc = frame.contentDocument; } catch (e) { finish(false); return; }
        var waited = Date.now() - started;
        var page = doc && doc.querySelector('#loginPage');
        var count = doc ? doc.styleSheets.length : 0;
        stable = count === lastCount && count > 0 ? stable + 1 : 0;
        lastCount = count;
        // Fertig, wenn die Anmeldeseite steht und keine Stile mehr nachkommen. Wer schon angemeldet ist,
        // landet auf der Startseite: dann nach kurzer Zeit die dortigen Stile nehmen.
        if ((page && stable >= 4) || (waited > 7000 && count > 0)) {
            harvest(doc);
        } else if (waited > 12000) {
            finish(false);
        } else {
            setTimeout(poll, 200);
        }
    }

    frame.className = 'jsu-probe';
    frame.setAttribute('aria-hidden', 'true');
    frame.tabIndex = -1;
    frame.src = '../web/index.html#/login';
    document.body.appendChild(frame);
    setTimeout(poll, 300);
}());
