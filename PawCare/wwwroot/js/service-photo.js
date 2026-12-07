// Click a service thumbnail -> show the bigger photo in a native dialog.
// Same pattern as the 3D preview: document-level delegation, so it keeps
// working after an AJAX refresh of #serviceList.
(function () {
    function init() {
        var dialog = document.getElementById('photoDialog');
        if (!dialog) return;

        var box = dialog.querySelector('#photoBox');
        var title = dialog.querySelector('[data-photo-title]');

        document.addEventListener('click', function (e) {
            var btn = e.target.closest('.service-photo');
            if (btn) {
                var id = btn.getAttribute('data-photo');
                if (!id) return;

                box.src = '/images/services/' + id + '.jpg';
                box.alt = btn.getAttribute('data-title') || '';
                title.textContent = btn.getAttribute('data-title') || '';
                dialog.showModal();
                return;
            }

            if (e.target.closest('[data-photo-close]')) {
                dialog.close();
                return;
            }

            // click on the dark backdrop = close
            if (e.target === dialog) dialog.close();
        });

        // clear the image on close so nothing stays cached in the DOM
        dialog.addEventListener('close', function () {
            box.removeAttribute('src');
            box.alt = '';
        });
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
    else init();
})();
