document.addEventListener("DOMContentLoaded", () => {
    const dialog = document.getElementById("orden-detalle-dialog");
    const contenido = document.getElementById("orden-detalle-contenido");
    const estado = document.getElementById("orden-detalle-estado");
    const cerrar = document.querySelector("[data-cerrar-detalle]");

    if (!(dialog instanceof HTMLDialogElement) || !contenido || !estado || !cerrar) return;

    let consultaPendiente = null;
    let botonOrigen = null;

    const abrirDetalle = async boton => {
        consultaPendiente?.abort();
        const consultaActual = new AbortController();
        consultaPendiente = consultaActual;
        botonOrigen = boton;
        contenido.replaceChildren();
        contenido.setAttribute("aria-busy", "true");
        estado.textContent = "Cargando detalles de la orden…";
        estado.hidden = false;
        if (!dialog.open) dialog.showModal();

        try {
            const respuesta = await fetch(boton.dataset.detalleUrl, {
                method: "GET",
                credentials: "same-origin",
                redirect: "manual",
                headers: { "X-Requested-With": "XMLHttpRequest" },
                signal: consultaActual.signal
            });

            if (respuesta.type === "opaqueredirect" || respuesta.status === 401 || respuesta.status === 403) {
                throw new Error("Tu sesión venció o no tienes permiso para consultar órdenes.");
            }
            if (respuesta.status === 404) throw new Error("La orden seleccionada no existe.");
            if (respuesta.status === 400) throw new Error("Selecciona una orden válida.");
            if (!respuesta.ok || !respuesta.headers.get("Content-Type")?.includes("text/html")) {
                throw new Error("No se pudo consultar la orden. Intenta nuevamente.");
            }

            const detalleHtml = await respuesta.text();
            if (consultaPendiente !== consultaActual || !dialog.open) return;

            contenido.innerHTML = detalleHtml;
            estado.textContent = "";
            estado.hidden = true;
        } catch (error) {
            if (consultaActual.signal.aborted || consultaPendiente !== consultaActual || !dialog.open) return;
            estado.textContent = error instanceof TypeError
                ? "No se pudo conectar. Intenta consultar la orden nuevamente."
                : error.message;
        } finally {
            if (consultaPendiente === consultaActual) contenido.setAttribute("aria-busy", "false");
        }
    };

    document.querySelectorAll("[data-ver-orden]").forEach(boton => {
        boton.addEventListener("click", () => abrirDetalle(boton));
    });

    cerrar.addEventListener("click", () => dialog.close());
    dialog.addEventListener("close", () => {
        consultaPendiente?.abort();
        consultaPendiente = null;
        contenido.replaceChildren();
        contenido.setAttribute("aria-busy", "false");
        estado.textContent = "";
        botonOrigen?.focus();
    });
});

(() => {
    const dialogo = document.getElementById("anular-orden-dialog");
    if (!(dialogo instanceof HTMLDialogElement)) return;

    let formularioPendiente = null;
    let botonOrigen = null;

    document.addEventListener("submit", evento => {
        const formulario = evento.target;
        if (!(formulario instanceof HTMLFormElement) || !formulario.matches("[data-confirmar-anulacion]")) return;
        const boton = formulario.querySelector("button[type=submit]");
        if (boton.disabled) {
            evento.preventDefault();
            return;
        }
        if (formulario.elements.namedItem("Confirmado").value === "true") {
            boton.disabled = true;
            return;
        }

        evento.preventDefault();
        formularioPendiente = formulario;
        botonOrigen = boton;
        dialogo.showModal();
    });

    dialogo.querySelector("[data-cancelar-anulacion]").addEventListener("click", () => dialogo.close());
    dialogo.querySelector("[data-ejecutar-anulacion]").addEventListener("click", () => {
        const formulario = formularioPendiente;
        if (!formulario) return;

        formulario.elements.namedItem("Confirmado").value = "true";
        dialogo.close();
        formulario.requestSubmit();
    });

    dialogo.addEventListener("close", () => {
        formularioPendiente = null;
        botonOrigen?.focus();
    });

    window.addEventListener("pageshow", evento => {
        if (!evento.persisted) return;
        document.querySelectorAll("form[data-confirmar-anulacion]").forEach(formulario => {
            const confirmado = formulario.elements.namedItem("Confirmado");
            if (confirmado.value !== "true") return;
            confirmado.value = "false";
            formulario.querySelector("button[type=submit]").disabled = false;
        });
    });
})();
