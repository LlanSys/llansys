// Loads Cloudflare Turnstile only on pages that contain a widget, and renders widgets again after Blazor's
// enhanced navigation or enhanced form posts (which replace page content without running new <script> tags).
(function () {
    const scriptUrl = "https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit";
    let loading = null;

    function load() {
        if (window.turnstile) {
            return Promise.resolve();
        }

        if (!loading) {
            loading = new Promise(function (resolve, reject) {
                const script = document.createElement("script");
                script.src = scriptUrl;
                script.async = true;
                script.onload = resolve;
                script.onerror = reject;
                document.head.appendChild(script);
            });
        }

        return loading;
    }

    function renderAll() {
        const widgets = document.querySelectorAll(".cf-turnstile:not([data-rendered])");
        if (widgets.length === 0) {
            return;
        }

        load().then(function () {
            widgets.forEach(function (el) {
                el.setAttribute("data-rendered", "true");
                window.turnstile.render(el, { sitekey: el.dataset.sitekey, theme: el.dataset.theme, size: el.dataset.size });
            });
        }).catch(function () {
            widgets.forEach(function (el) {
                el.textContent = "The security check could not load. Please refresh the page, or email us instead.";
            });
        });
    }

    document.addEventListener("DOMContentLoaded", renderAll);
    if (window.Blazor && window.Blazor.addEventListener) {
        window.Blazor.addEventListener("enhancedload", renderAll);
    } else {
        document.addEventListener("DOMContentLoaded", function () {
            if (window.Blazor && window.Blazor.addEventListener) {
                window.Blazor.addEventListener("enhancedload", renderAll);
            }
        });
    }
})();
