(function () {
    'use strict';
    var params = new URLSearchParams(location.hash.slice(1));
    var code = params.get('code');
    var token = params.get('token');
    // Code und Token nicht in der Adresszeile stehen lassen.
    if (location.hash) { history.replaceState(null, '', location.pathname); }

    var result = document.getElementById('result');
    function show(text, ok) {
        result.textContent = text;
        result.className = 'jsu-result ' + (ok ? 'ok' : 'err');
    }
    function post(url, body) {
        return fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })
            .then(function (r) {
                return r.json().catch(function () { return {}; }).then(function (d) {
                    return { ok: r.ok, message: d.Message || d.message || 'Fehler ' + r.status };
                });
            })
            .catch(function () { return { ok: false, message: 'Der Server ist nicht erreichbar.' }; });
    }
    // Formular absenden, Knopf sperren, Antwort zeigen und bei Erfolg ausblenden.
    function submit(form, url, collect) {
        form.addEventListener('submit', function (e) {
            e.preventDefault();
            var data = collect(form);
            if (!data) { return; }
            var button = form.querySelector('button');
            button.disabled = true;
            show('Wird gesendet …', true);
            post(url, data).then(function (r) {
                show(r.message, r.ok);
                if (r.ok) { form.hidden = true; } else { button.disabled = false; }
            });
        });
    }
    function samePasswords(form) {
        if (form.elements.Password.value === form.elements.Password2.value) { return true; }
        show('Die Passwörter stimmen nicht überein.', false);
        return false;
    }

    var signup = document.getElementById('signup');
    if (signup) {
        if (code) { signup.elements.Code.value = code; }
        submit(signup, 'Register', function (form) {
            if (!samePasswords(form)) { return null; }
            var data = {};
            ['Code', 'Username', 'Email', 'Password', 'DisplayName', 'Message'].forEach(function (k) { data[k] = form.elements[k].value; });
            return data;
        });
        fetch('Info').then(function (r) { return r.json(); }).then(function (info) {
            var note = info.PrivacyNote || info.privacyNote;
            if (note) { document.getElementById('privacy').textContent = note; }
        }).catch(function () { /* Standardtext bleibt stehen */ });
    }

    var confirmForm = document.getElementById('confirmForm');
    if (confirmForm) {
        if (!token) { confirmForm.hidden = true; show('Der Link ist unvollständig. Bitte öffne ihn erneut aus der E-Mail.', false); }
        submit(confirmForm, 'Confirm', function () { return { Token: token }; });
    }

    var request = document.getElementById('resetRequest');
    if (request) {
        var set = document.getElementById('resetSet');
        if (token) { request.hidden = true; set.hidden = false; }
        submit(request, 'ResetRequest', function (form) { return { Login: form.elements.Login.value }; });
        submit(set, 'Reset', function (form) {
            return samePasswords(form) ? { Token: token, Password: form.elements.Password.value } : null;
        });
    }
}());
