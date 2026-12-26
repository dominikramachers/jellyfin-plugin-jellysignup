(function () {
    var params = new URLSearchParams(location.hash.slice(1));
    var code = params.get('code');
    var token = params.get('token');
    // Code und Token nicht in der Adresszeile stehen lassen.
    if (location.hash) { history.replaceState(null, '', location.pathname); }

    var result = document.getElementById('result');
    function show(text, ok) {
        result.textContent = text;
        result.className = ok ? 'ok' : 'err';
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

    var form = document.getElementById('signup');
    if (form) {
        if (code) { form.elements.Code.value = code; }
        form.addEventListener('submit', function (e) {
            e.preventDefault();
            var data = {};
            ['Code', 'Username', 'Email', 'Password', 'DisplayName', 'Message'].forEach(function (k) { data[k] = form.elements[k].value; });
            if (data.Password !== form.elements.Password2.value) { show('Die Passwörter stimmen nicht überein.', false); return; }
            var button = form.querySelector('button');
            button.disabled = true;
            show('Wird gesendet …', true);
            post('Register', data).then(function (r) {
                show(r.message, r.ok);
                if (r.ok) { form.hidden = true; } else { button.disabled = false; }
            });
        });
    }

    var confirmButton = document.getElementById('confirm');
    if (confirmButton) {
        if (!token) { confirmButton.hidden = true; show('Der Link ist unvollständig. Bitte öffne ihn erneut aus der E-Mail.', false); }
        confirmButton.addEventListener('click', function () {
            confirmButton.disabled = true;
            post('Confirm', { Token: token }).then(function (r) {
                show(r.message, r.ok);
                confirmButton.hidden = r.ok;
                confirmButton.disabled = false;
            });
        });
    }
})();
