// Bottom-right chat helper. It calls /Bot/Reply with $.getJSON and renders
// the answer as plain text (textContent) so nothing from the server can run as HTML.
(function () {
    var launcher = document.getElementById('botLauncher');
    var panel = document.getElementById('botPanel');
    var closeBtn = document.getElementById('botClose');
    var form = document.getElementById('botForm');
    var input = document.getElementById('botInput');
    var log = document.getElementById('botLog');
    if (!launcher || !panel || !form || !input || !log) return;

    function setOpen(open) {
        panel.hidden = !open;
        launcher.setAttribute('aria-expanded', open ? 'true' : 'false');
        if (open) input.focus();
    }

    function addBubble(text, from) {
        var div = document.createElement('div');
        div.className = 'bot-bubble ' + (from === 'me' ? 'bot-from-me' : 'bot-from-bot');
        div.textContent = text;
        log.appendChild(div);
        log.scrollTop = log.scrollHeight;
        return div;
    }

    launcher.addEventListener('click', function () {
        setOpen(panel.hidden);
    });
    if (closeBtn) closeBtn.addEventListener('click', function () { setOpen(false); });

    form.addEventListener('submit', function (e) {
        e.preventDefault();
        var text = input.value.trim();
        if (!text) return;

        addBubble(text, 'me');
        input.value = '';
        var waiting = addBubble('...', 'bot');

        $.getJSON('/Bot/Reply', { message: text })
            .done(function (data) {
                waiting.textContent = (data && data.reply) ? data.reply
                    : 'Sorry, I did not get that.';
            })
            .fail(function () {
                waiting.textContent = 'Sorry, the helper is not available right now.';
            })
            .always(function () {
                log.scrollTop = log.scrollHeight;
            });
    });
})();
