// 3D preview dialog. The product list is redrawn by AJAX, so the click
// handler sits on document instead of on each product name.
(function () {
    var dialog = document.getElementById('viewerDialog');
    var mv = document.getElementById('viewerMv');
    var nameEl = document.getElementById('viewerName');
    if (!dialog || !mv || !nameEl) return;

    function closeDialog() {
        if (dialog.open) dialog.close();
        else dialog.removeAttribute('open');
    }

    document.addEventListener('click', function (e) {
        var btn = e.target.closest('.js-view-3d');
        if (btn) {
            var id = btn.getAttribute('data-id');
            nameEl.textContent = btn.getAttribute('data-name') || id;
            mv.setAttribute('src', '/models/' + id + '.glb');
            if (typeof dialog.showModal === 'function') dialog.showModal();
            else dialog.setAttribute('open', '');
            return;
        }

        // click the X, or click the dark backdrop
        if (e.target.closest('[data-close]') || e.target === dialog) closeDialog();
    });

    // free the model file when the dialog is closed
    dialog.addEventListener('close', function () {
        mv.removeAttribute('src');
    });
})();
