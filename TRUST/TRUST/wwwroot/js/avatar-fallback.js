(function () {
    /** @param {HTMLImageElement} img */
    function dropBroken(img) {
        if (img.closest('.chat-avatar')) img.remove();
    }

    
    document.addEventListener('error', function (e) {
        if (e.target instanceof HTMLImageElement) dropBroken(e.target);
    }, true);

   
    document.querySelectorAll('.chat-avatar img').forEach(function (el) {
        var img = /** @type {HTMLImageElement} */ (el);
        if (img.complete && img.naturalWidth === 0) dropBroken(img);
    });
})();