// Quill 2 rich text editor for admin pages. Quill is served from this site (wwwroot/lib) so the
// Content-Security-Policy stays "self" only. The server sanitises everything again before saving.
let loading = null;

function loadQuill() {
    if (window.Quill) {
        return Promise.resolve();
    }

    if (!loading) {
        loading = new Promise(function (resolve, reject) {
            const css = document.createElement("link");
            css.rel = "stylesheet";
            css.href = "/lib/quill/2.0.3/quill.snow.css";
            document.head.appendChild(css);

            const script = document.createElement("script");
            script.src = "/lib/quill/2.0.3/quill.js";
            script.onload = resolve;
            script.onerror = reject;
            document.head.appendChild(script);
        });
    }

    return loading;
}

export async function create(host, html, dotnet) {
    await loadQuill();
    const quill = new window.Quill(host, {
        theme: "snow",
        modules: {
            toolbar: [
                [{ header: [2, 3, false] }],
                ["bold", "italic", "underline"],
                [{ list: "ordered" }, { list: "bullet" }],
                ["blockquote", "link"],
                ["clean"]
            ]
        },
        // Only formats the server keeps; anything else pasted in is dropped here too.
        formats: ["header", "bold", "italic", "underline", "list", "blockquote", "link"]
    });

    if (html) {
        quill.clipboard.dangerouslyPasteHTML(html, "silent");
    }

    let timer = null;
    quill.on("text-change", function () {
        clearTimeout(timer);
        timer = setTimeout(function () {
            dotnet.invokeMethodAsync("Changed", quill.getSemanticHTML());
        }, 250);
    });

    host.__quill = quill;
}

export function dispose(host) {
    if (host) {
        host.__quill = null;
    }
}
