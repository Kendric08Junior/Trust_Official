// @ts-nocheck
// Explore page: the sort box reloads the results as soon as it changes.
(function () {
    document.querySelectorAll("select[data-autosubmit]").forEach(function (select) {
        select.addEventListener("change", function () {
            if (select.form) select.form.submit();
        });
    });
})();
