// @ts-nocheck
// Shows the newly chosen profile photo before it is saved.
(function () {
    var input = document.getElementById("photoInput");
    var preview = document.getElementById("photoPreview");
    if (!input || !preview) return;

    input.addEventListener("change", function () {
        var file = input.files && input.files[0];
        if (file) {
            preview.src = URL.createObjectURL(file);
        }
    });
})();
