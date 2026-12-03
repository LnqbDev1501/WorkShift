/**
 * Global image error handler: Replaces broken / 404 images with a clean vector SVG icon fallback.
 * Prevents broken image icons and avoids infinite error loops.
 */
(function() {
    var svgAvatar = "data:image/svg+xml;charset=utf-8,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 100 100'%3E%3Crect width='100' height='100' rx='28' fill='%23E2E8F0'/%3E%3Ccircle cx='50' cy='38' r='18' fill='%2394A3B8'/%3E%3Cpath d='M18,84 C18,66 32,58 50,58 C68,58 82,66 82,84 Z' fill='%2394A3B8'/%3E%3C/svg%3E";

    function applyFallback(img) {
        if (!img || img.dataset.fallbackApplied) return;
        img.dataset.fallbackApplied = 'true';
        img.src = svgAvatar;
        img.classList.add('fallback-avatar-icon');
    }

    // Capture error in bubble/capture phase
    window.addEventListener('error', function (event) {
        var target = event.target;
        if (target && target.tagName === 'IMG') {
            applyFallback(target);
        }
    }, true);

    // Also scan existing broken images when DOM is ready
    document.addEventListener('DOMContentLoaded', function() {
        var images = document.querySelectorAll('img');
        images.forEach(function(img) {
            if (img.complete && img.naturalWidth === 0) {
                applyFallback(img);
            }
        });
    });
})();

