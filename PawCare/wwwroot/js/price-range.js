// Two-thumb price slider (min + max) built from two native range inputs.
// No external library: the inputs sit on top of each other and only their
// thumbs take the mouse, so both handles can be dragged.
(function () {
    function ready() {
        var wrap = document.querySelector('[data-price-range]');
        if (!wrap) return;

        var form = wrap.closest('form');
        var minEl = form.querySelector('input[name="minPrice"]');
        var maxEl = form.querySelector('input[name="maxPrice"]');
        var fill = wrap.querySelector('.price-fill');
        var minLabel = form.querySelector('[data-price-min-label]');
        var maxLabel = form.querySelector('[data-price-max-label]');
        var searchForm = document.querySelector('form.search-bar');
        if (!minEl || !maxEl || !fill) return;

        var floor = parseInt(wrap.getAttribute('data-floor'), 10) || 0;
        var ceil = parseInt(wrap.getAttribute('data-ceil'), 10) || 50;

        function lo() { return parseInt(minEl.value, 10); }
        function hi() { return parseInt(maxEl.value, 10); }

        function paint() {
            var span = ceil - floor || 1;
            var a = (lo() - floor) / span * 100;
            var b = (hi() - floor) / span * 100;
            fill.style.left = a + '%';
            fill.style.right = (100 - b) + '%';

            if (minLabel) minLabel.textContent = lo();
            if (maxLabel) maxLabel.textContent = hi();

            // keep the search form in sync, so typing a name keeps the price range
            if (searchForm) {
                var hMin = searchForm.querySelector('input[name="minPrice"]');
                var hMax = searchForm.querySelector('input[name="maxPrice"]');
                if (hMin) hMin.value = lo();
                if (hMax) hMax.value = hi();
            }
        }

        function clampPair() {
            if (lo() > hi() - 1) minEl.value = hi() - 1;
            if (hi() < lo() + 1) maxEl.value = lo() + 1;
        }

        minEl.addEventListener('input', function () { clampPair(); paint(); });
        maxEl.addEventListener('input', function () { clampPair(); paint(); });

        // release the thumb -> run the filter (the form is data-ajax, no page reload)
        [minEl, maxEl].forEach(function (el) {
            el.addEventListener('change', function () {
                clampPair();
                paint();

                var searchQ = document.querySelector('form.search-bar input[name="q"]');
                var hiddenQ = form.querySelector('input[name="q"]');
                if (searchQ && hiddenQ) hiddenQ.value = searchQ.value;

                if (form.requestSubmit) form.requestSubmit();
                else form.submit();
            });
        });

        paint();
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', ready);
    else ready();
})();
