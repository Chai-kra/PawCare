// Type in the search box, stop for 300ms, then submit the same form.
// jQuery Unobtrusive AJAX still handles the request, so the server sees a
// normal data-ajax submit and answers with the partial view.
document.addEventListener('DOMContentLoaded', function () {
    document.querySelectorAll('form[data-search-form]').forEach(function (form) {
        var input = form.querySelector('input[type="search"]');
        if (!input) return;

        var timer = null;
        input.addEventListener('input', function () {
            clearTimeout(timer);
            timer = setTimeout(function () {
                form.requestSubmit();
            }, 300);
        });
    });
});
