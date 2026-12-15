
(function () {
    var btn = document.getElementById("downloadBtn");
    if (!btn) return;

    btn.addEventListener("click", function () {
        var userAgent = navigator.userAgent || navigator.vendor || "";

        if (/android/i.test(userAgent)) {
            window.location.href = "https://play.google.com";
        } else if (/iPad|iPhone|iPod/.test(userAgent)) {
            window.location.href = "https://www.apple.com/app-store/";
        } else {
            alert("Choose your platform below 👇");
        }
    });
})();
