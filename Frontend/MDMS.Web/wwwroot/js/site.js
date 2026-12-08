// Global auto-dismiss behavior for dismissible action feedback banners (5 seconds).
document.addEventListener('DOMContentLoaded', function () {
    const alerts = document.querySelectorAll('.alert.alert-dismissible:not([data-no-autohide])');
    alerts.forEach(function (alertEl) {
        alertEl.classList.add('mdms-autohide-alert');
        setTimeout(function () {
            if (!document.body.contains(alertEl)) return;
            alertEl.style.maxHeight = alertEl.scrollHeight + 'px';
            requestAnimationFrame(function () {
                alertEl.classList.add('mdms-alert-fading');
            });
            setTimeout(function () {
                if (!document.body.contains(alertEl)) return;
                if (window.bootstrap && window.bootstrap.Alert) {
                    window.bootstrap.Alert.getOrCreateInstance(alertEl).close();
                } else {
                    alertEl.remove();
                }
            }, 350);
        }, 5000);
    });
});
