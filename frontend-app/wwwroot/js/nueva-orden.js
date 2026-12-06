(() => {
    "use strict";

    const formulario = document.getElementById("formulario-orden");
    if (!formulario) return;

    const contenedor = document.getElementById("orden-servicios-seleccionados");
    const plantilla = document.getElementById("orden-linea-plantilla");
    const botonAgregar = document.getElementById("orden-agregar-servicio");
    const mensaje = document.getElementById("orden-servicio-mensaje");
    const error = document.getElementById("orden-confirmacion-error");
    const resumen = document.getElementById("orden-servicios-resumen-lista");
    const avisoVehiculo = document.getElementById("orden-vehiculo-aviso");
    const formato = new Intl.NumberFormat("es-BO", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    let servicioElegido;
    let consultaVehiculo;
    const idPendiente = formulario.elements.namedItem("Formulario.ServicioPendienteId").value;
    if (idPendiente) {
        const tarjeta = document.getElementById("orden-servicio-elegido");
        servicioElegido = {
            id: idPendiente,
            textoPrincipal: tarjeta.querySelector("[data-elegido-principal]").textContent,
            precioUnitario: Number(tarjeta.dataset.precioUnitario),
            categoria: tarjeta.dataset.categoria
        };
    }

    const monto = importe => `Bs. ${formato.format(importe)}`;
    const filas = () => Array.from(contenedor.querySelectorAll("[data-servicio-seleccionado]"));

    function mostrarResumen() {
        const servicios = filas();
        let total = 0;
        let importesValidos = true;
        resumen.replaceChildren();

        for (const fila of servicios) {
            const campo = fila.querySelector("[data-cantidad-servicio]");
            const cantidad = campo.valueAsNumber;
            const precio = fila.dataset.costo;
            const valido = campo.validity.valid && Number.isInteger(cantidad);
            const importe = valido && precio !== "" ? Number(precio) * cantidad : null;
            campo.setAttribute("aria-invalid", String(!valido));
            if (importe === null) importesValidos = false;
            else total += importe;

            const subtotal = importe === null ? "Sin confirmar" : monto(importe);
            fila.querySelector("[data-servicio-subtotal]").textContent = `Subtotal: ${subtotal}`;
            const item = document.createElement("li");
            const nombre = document.createElement("span");
            nombre.textContent = fila.querySelector("[data-servicio-nombre]").textContent + (valido ? ` · ${cantidad}` : "");
            const valor = document.createElement("strong");
            valor.textContent = subtotal;
            item.append(nombre, valor);
            resumen.append(item);
        }

        document.getElementById("orden-servicios-cantidad").textContent = String(servicios.length);
        document.getElementById("orden-servicios-vacio").hidden = servicios.length > 0;
        document.querySelector("[data-total-estimado]").textContent = importesValidos ? monto(total) : "Sin confirmar";
    }

    function limpiarBuscador(raiz, enfocar = true) {
        const campo = raiz.querySelector("[data-autocompletado-texto]");
        campo.value = "";
        campo.dispatchEvent(new Event("input", { bubbles: true }));
        if (enfocar) campo.focus();
    }

    document.querySelectorAll("[data-cambiar-eleccion]").forEach(boton => {
        boton.addEventListener("click", () => limpiarBuscador(document.getElementById(boton.dataset.cambiarEleccion)));
    });

    for (const raiz of formulario.querySelectorAll("[data-autocompletado]")) {
        const tarjeta = document.getElementById(`${raiz.id}-elegido`);
        raiz.addEventListener("autocompletado:seleccion", evento => {
            const registro = evento.detail.sugerencia;
            tarjeta.hidden = false;
            tarjeta.querySelector("[data-elegido-principal]").textContent = registro.textoPrincipal;
            tarjeta.querySelector("[data-elegido-secundario]").textContent = registro.textoSecundario;
            error.textContent = "";

            if (raiz.id === "orden-servicio") {
                servicioElegido = registro;
                botonAgregar.disabled = !Number.isFinite(registro.precioUnitario);
                mensaje.textContent = "";
            }
            if (raiz.id === "orden-vehiculo") cargarVehiculo(registro.id, tarjeta);
        });
        raiz.addEventListener("autocompletado:invalidacion", () => {
            tarjeta.hidden = true;
            if (raiz.id === "orden-servicio") {
                servicioElegido = undefined;
                botonAgregar.disabled = true;
            }
            if (raiz.id === "orden-vehiculo") {
                consultaVehiculo?.abort();
                avisoVehiculo.textContent = "";
            }
        });
    }

    async function cargarVehiculo(id, tarjeta) {
        consultaVehiculo?.abort();
        const peticion = new AbortController();
        consultaVehiculo = peticion;
        avisoVehiculo.textContent = "Consultando el propietario…";
        try {
            const url = new URL(formulario.dataset.vehiculoUrl, document.baseURI);
            url.searchParams.set("id", id);
            const respuesta = await fetch(url, { cache: "no-store", redirect: "manual", signal: peticion.signal });
            if (peticion.signal.aborted) return;
            if (respuesta.type === "opaqueredirect" || respuesta.status === 401 || respuesta.status === 403) {
                avisoVehiculo.textContent = "Tu sesión venció o no tienes permiso para consultar el propietario.";
                return;
            }
            if (!respuesta.ok) throw new Error();
            const datos = await respuesta.json();
            if (peticion.signal.aborted) return;
            tarjeta.querySelector("[data-elegido-secundario]").textContent = datos.detalle;
            avisoVehiculo.textContent = "";
        } catch {
            if (!peticion.signal.aborted) avisoVehiculo.textContent = "No se pudo confirmar el propietario activo de este vehículo.";
        }
    }

    botonAgregar.addEventListener("click", () => {
        if (!servicioElegido || !Number.isFinite(servicioElegido.precioUnitario)) return;
        const servicio = servicioElegido;
        if (filas().some(fila => fila.dataset.servicioId === servicio.id)) {
            mensaje.textContent = "El servicio ya está incluido. Puedes ajustar su cantidad.";
            return;
        }

        const fila = plantilla.content.firstElementChild.cloneNode(true);
        const campoCantidad = fila.querySelector("[data-cantidad-servicio]");
        fila.dataset.servicioId = servicio.id;
        fila.dataset.costo = String(servicio.precioUnitario);
        fila.querySelector("[data-linea-indice]").value = servicio.id;
        const identificador = fila.querySelector("[data-linea-servicio]");
        identificador.name = `Formulario.Lineas[${servicio.id}].ServicioId`;
        identificador.value = servicio.id;
        campoCantidad.name = `Formulario.Lineas[${servicio.id}].Cantidad`;
        campoCantidad.setAttribute("aria-label", `Cantidad de ${servicio.textoPrincipal}`);
        fila.querySelector("[data-servicio-nombre]").textContent = servicio.textoPrincipal;
        fila.querySelector("[data-servicio-categoria]").textContent = servicio.categoria ?? "";
        fila.querySelector("[data-servicio-precio]").textContent = `Precio unitario: ${monto(servicio.precioUnitario)}`;
        fila.querySelector("[data-quitar-servicio]").setAttribute("aria-label", `Quitar ${servicio.textoPrincipal}`);
        contenedor.append(fila);
        limpiarBuscador(document.getElementById("orden-servicio"), false);
        mensaje.textContent = "Servicio agregado.";
        error.textContent = "";
        mostrarResumen();
        campoCantidad.focus();
    });

    contenedor.addEventListener("input", evento => {
        if (evento.target.matches("[data-cantidad-servicio]")) mostrarResumen();
    });
    contenedor.addEventListener("click", evento => {
        const boton = evento.target.closest("[data-quitar-servicio]");
        if (!boton) return;
        boton.closest("[data-servicio-seleccionado]").remove();
        mostrarResumen();
        document.querySelector("#orden-servicio [data-autocompletado-texto]").focus();
    });

    formulario.addEventListener("submit", () => {
        formulario.querySelector("[data-scroll-y]").value = String(Math.round(window.scrollY));
    });

    const scroll = Number(formulario.dataset.restaurarScroll);
    if (scroll > 0) window.addEventListener("load", () => window.scrollTo(0, scroll), { once: true });
    mostrarResumen();
})();
