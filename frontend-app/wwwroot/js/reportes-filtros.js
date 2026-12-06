(() => {
    const formulario = document.querySelector("[data-reporte-filtros]");
    if (!formulario) return;

    const resultados = document.getElementById(formulario.getAttribute("aria-controls"));
    const estado = document.querySelector("[data-reporte-estado]");
    let solicitud;

    formulario.addEventListener("change", evento => {
        if (evento.target.matches("[data-reporte-orden]")) formulario.requestSubmit();
    });

    formulario.addEventListener("submit", async evento => {
        evento.preventDefault();
        solicitud?.abort();
        const actual = new AbortController();
        solicitud = actual;

        const url = new URL(formulario.action, window.location.origin);
        url.search = new URLSearchParams(new FormData(formulario)).toString();
        history.replaceState(null, "", url);
        url.searchParams.set("handler", "Resultados");
        resultados.hidden = true;
        resultados.setAttribute("aria-busy", "true");
        estado.textContent = "Consultando reporte…";

        try {
            const respuesta = await fetch(url, { signal: actual.signal, redirect: "manual" });
            if (actual.signal.aborted) return;
            if (respuesta.type === "opaqueredirect" || respuesta.status === 401 || respuesta.status === 403) {
                estado.textContent = "Tu sesión ya no permite consultar el reporte. Vuelve a iniciar sesión.";
                return;
            }
            if (!respuesta.ok) throw new Error();
            const contenido = await respuesta.text();
            if (actual.signal.aborted) return;

            resultados.innerHTML = contenido;
            resultados.hidden = false;
            estado.textContent = "";
        } catch {
            if (!actual.signal.aborted) estado.textContent = "El servicio de Reportes no está disponible en este momento.";
        } finally {
            if (!actual.signal.aborted) resultados.setAttribute("aria-busy", "false");
        }
    });
})();
