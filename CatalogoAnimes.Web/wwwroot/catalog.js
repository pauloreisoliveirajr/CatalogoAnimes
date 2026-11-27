window.catalogCopy = async (path) => {
    if (navigator.clipboard && window.isSecureContext) {
        try {
            await navigator.clipboard.writeText(path);
            return true;
        } catch {}
    }

    const input = document.createElement("textarea");
    const previous = document.activeElement;
    input.value = path;
    input.readOnly = true;
    input.style.position = "fixed";
    input.style.opacity = "0";
    document.body.appendChild(input);
    input.select();
    try {
        return document.execCommand("copy");
    } finally {
        input.remove();
        previous?.focus();
    }
};

window.catalogOpenFolder = async (formId) => {
    const form = document.getElementById(formId);
    if (!form) return 0;

    try {
        const response = await fetch(form.action, {
            method: "POST",
            body: new FormData(form)
        });
        return response.status;
    } catch {
        return 0;
    }
};

document.addEventListener("error", ({ target }) => {
    if (target instanceof HTMLImageElement && target.classList.contains("anime-poster-image")) {
        target.hidden = true;
    }
}, true);

for (const poster of document.querySelectorAll(".anime-poster-image")) {
    if (poster.complete && poster.naturalWidth === 0) {
        poster.hidden = true;
    }
}
