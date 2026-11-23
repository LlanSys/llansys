// "Print or save as PDF" button on printable legal pages (no inline script, so the CSP stays strict).
document.addEventListener('click', e => {
    if (e.target.closest('[data-print]')) {
        window.print();
    }
});
