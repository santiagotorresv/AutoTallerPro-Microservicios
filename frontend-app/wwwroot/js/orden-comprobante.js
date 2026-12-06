(() => {
    const pagina = document.querySelector("[data-comprobante-pagina]");
    const dialogo = document.getElementById("orden-comprobante-dialog");
    const visor = (pagina || dialogo)?.querySelector("[data-comprobante-visor]");
    if (!visor) return;

    const estado = visor.querySelector("[data-comprobante-estado]");
    const marco = visor.querySelector("[data-comprobante-marco]");
    const acciones = visor.querySelector("[data-comprobante-acciones]");
    const abrir = visor.querySelector("[data-comprobante-abrir]");
    const descargar = visor.querySelector("[data-comprobante-descargar]");
    let solicitud;
    let pdf;

    function limpiar() {
        solicitud?.abort();
        marco.hidden = true;
        marco.removeAttribute("src");
        acciones.hidden = true;
        abrir.removeAttribute("href");
        descargar.removeAttribute("href");
        if (pdf) URL.revokeObjectURL(pdf);
        pdf = null;
        visor.setAttribute("aria-busy", "false");
    }

    async function cargar(ruta) {
        limpiar();
        const actual = new AbortController();
        solicitud = actual;
        visor.setAttribute("aria-busy", "true");
        estado.textContent = "Consultando comprobante…";

        try {
            const url = new URL(ruta, window.location.origin);
            const respuesta = await fetch(url, { signal: actual.signal, cache: "no-store", redirect: "manual" });
            if (actual.signal.aborted) return;

            if (respuesta.status === 200 && respuesta.headers.get("Content-Type")?.split(";")[0] === "application/pdf") {
                const documento = await respuesta.blob();
                if (actual.signal.aborted) return;

                pdf = URL.createObjectURL(documento);
                marco.src = pdf;
                abrir.href = url.href;
                url.searchParams.set("descargar", "true");
                descargar.href = url.href;
                marco.hidden = false;
                acciones.hidden = false;
                estado.textContent = "Comprobante disponible.";
            } else if (respuesta.status === 202) {
                estado.textContent = "El comprobante está pendiente de generación.";
            } else if (respuesta.status === 404) {
                estado.textContent = "No existe un comprobante para esta orden.";
            } else if (respuesta.type === "opaqueredirect" || respuesta.status === 401 || respuesta.status === 403) {
                estado.textContent = "Tu sesión no permite consultar este comprobante.";
            } else {
                estado.textContent = "El servicio de comprobantes no está disponible en este momento.";
            }
        } catch {
            if (!actual.signal.aborted) estado.textContent = "El servicio de comprobantes no está disponible en este momento.";
        } finally {
            if (!actual.signal.aborted) visor.setAttribute("aria-busy", "false");
        }
    }

    if (pagina) cargar(pagina.dataset.archivoUrl);
    if (dialogo && typeof dialogo.showModal === "function") {
        document.addEventListener("click", evento => {
            const enlace = evento.target.closest("[data-ver-comprobante]");
            if (!enlace || evento.defaultPrevented || evento.ctrlKey || evento.metaKey || evento.shiftKey || evento.altKey) return;
            evento.preventDefault();
            dialogo.showModal();
            cargar(enlace.dataset.archivoUrl);
        });
        dialogo.querySelector("[data-cerrar-comprobante]").addEventListener("click", () => dialogo.close());
        dialogo.addEventListener("close", limpiar);
    }
})();
