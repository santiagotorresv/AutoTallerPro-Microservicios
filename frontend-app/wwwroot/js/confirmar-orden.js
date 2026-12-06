(() => {
    "use strict";

    const formulario = document.getElementById("formulario-orden");
    const dialogo = document.getElementById("confirmar-orden-dialog");
    if (!formulario || !dialogo) return;

    const revisar = document.getElementById("orden-revisar");
    const mensaje = document.getElementById("orden-confirmacion-error");
    const confirmado = formulario.querySelector("[data-orden-confirmado]");
    let confirmada = false;

    formulario.addEventListener("submit", evento => {
        if (evento.submitter?.matches("[data-alta-vehiculo]")) return;
        if (revisar.disabled) {
            evento.preventDefault();
            return;
        }

        if (confirmada) {
            confirmado.value = "true";
            revisar.disabled = true;
            return;
        }

        evento.preventDefault();
        if (!formulario.querySelector("[data-servicio-seleccionado]")) {
            mensaje.textContent = formulario.dataset.serviciosObligatorios;
            document.querySelector("#orden-servicio [data-autocompletado-texto]").focus();
            return;
        }

        const seleccion = [
            { id: "orden-vehiculo", error: "Selecciona el vehículo de la orden." },
            { id: "orden-mecanico", error: "Selecciona el mecánico responsable." }
        ].find(campo => !document.getElementById(campo.id).querySelector("[data-autocompletado-id]").value);
        if (seleccion) {
            mensaje.textContent = seleccion.error;
            document.getElementById(seleccion.id).querySelector("[data-autocompletado-texto]").focus();
            return;
        }

        mensaje.textContent = "";
        dialogo.showModal();
    });

    dialogo.querySelector("[data-cancelar-confirmacion]").addEventListener("click", () => dialogo.close());
    dialogo.querySelector("[data-confirmar-orden]").addEventListener("click", () => {
        dialogo.close();
        confirmada = true;
        formulario.requestSubmit(revisar);
        confirmada = false;
    });

    window.addEventListener("pageshow", evento => {
        if (!evento.persisted) return;
        confirmado.value = "false";
        revisar.disabled = formulario.dataset.envioBloqueado === "true";
    });
})();
