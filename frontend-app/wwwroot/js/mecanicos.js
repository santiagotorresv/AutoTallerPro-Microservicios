document.addEventListener("DOMContentLoaded", () => {
    // La expresión Unicode de .NET necesita la bandera u en el navegador.
    if (window.jQuery?.validator) {
        window.jQuery.validator.addMethod("nombremecanico", function (valor, campo) {
            return this.optional(campo) || /^[\p{L} ]+$/u.test(valor.trim());
        }, "Solo se permiten letras y espacios.");
        document.querySelectorAll("[data-mecanico-nombre]").forEach(campo => {
            window.jQuery.validator.unobtrusive.parse(campo.form);
            window.jQuery(campo).rules("remove", "regex");
            window.jQuery(campo).rules("add", { nombremecanico: true, messages: { nombremecanico: campo.dataset.valRegex } });
        });
    }
    const buscador = document.getElementById("mecanicos-autocompletado");
    const formularioBusqueda = document.getElementById("mecanicos-busqueda");
    buscador?.addEventListener("autocompletado:seleccion", () => {
        if (formularioBusqueda instanceof HTMLFormElement) {
            formularioBusqueda.requestSubmit();
        }
    });

    const formDialog = document.getElementById("mecanico-form-dialog");
    const deleteDialog = document.getElementById("mecanico-delete-dialog");

    if (!(formDialog instanceof HTMLDialogElement) ||
        !(deleteDialog instanceof HTMLDialogElement)) {
        return;
    }

    const form = document.getElementById("mecanico-form");
    const mecanicoId = document.getElementById("MecanicoId");
    const ci = document.getElementById("MecanicoInput_Ci");
    const complementoCi = document.getElementById("MecanicoInput_ComplementoCi");
    const nombres = document.getElementById("MecanicoInput_Nombres");
    const primerApellido = document.getElementById("MecanicoInput_PrimerApellido");
    const segundoApellido = document.getElementById("MecanicoInput_SegundoApellido");
    const genero = document.getElementById("MecanicoInput_Genero");
    const especialidad = document.getElementById("MecanicoInput_Especialidad");
    const celular = document.getElementById("MecanicoInput_Celular");
    const formTitle = document.getElementById("mecanico-form-title");
    const formDescription = document.getElementById("mecanico-form-description");
    const createSubmit = document.getElementById("guardar-nuevo-mecanico");
    const editSubmit = document.getElementById("guardar-edicion-mecanico");
    const deleteId = document.getElementById("mecanico-eliminar-id");
    const deleteName = document.getElementById("mecanico-eliminar-nombre");

    const formElementsExist =
        form instanceof HTMLFormElement &&
        mecanicoId instanceof HTMLInputElement &&
        ci instanceof HTMLInputElement &&
        complementoCi instanceof HTMLInputElement &&
        nombres instanceof HTMLInputElement &&
        primerApellido instanceof HTMLInputElement &&
        segundoApellido instanceof HTMLInputElement &&
        genero instanceof HTMLSelectElement &&
        especialidad instanceof HTMLSelectElement &&
        celular instanceof HTMLInputElement &&
        formTitle &&
        formDescription &&
        createSubmit instanceof HTMLButtonElement &&
        editSubmit instanceof HTMLButtonElement;

    if (!formElementsExist ||
        !(deleteId instanceof HTMLInputElement) ||
        !deleteName) {
        return;
    }

    complementoCi.addEventListener("input", () => { complementoCi.value = complementoCi.value.toUpperCase(); });

    celular.addEventListener("input", () => {
        const posicion = celular.selectionStart ?? celular.value.length;
        const posicionNumerica = celular.value.slice(0, posicion).replace(/[^0-9]/g, "").length;
        const digitos = celular.value.replace(/[^0-9]/g, "").slice(0, celular.maxLength);
        if (celular.value !== digitos) {
            celular.value = digitos;
            const nuevaPosicion = Math.min(posicionNumerica, digitos.length);
            celular.setSelectionRange(nuevaPosicion, nuevaPosicion);
        }
    });

    celular.addEventListener("paste", evento => {
        if (!evento.clipboardData) return;
        evento.preventDefault();
        const inicio = celular.selectionStart ?? celular.value.length;
        const fin = celular.selectionEnd ?? inicio;
        const espacioDisponible = Math.max(0, celular.maxLength - celular.value.length + fin - inicio);
        const digitos = evento.clipboardData.getData("text").replace(/[^0-9]/g, "");
        if (!digitos) return;
        celular.setRangeText(digitos.slice(0, espacioDisponible), inicio, fin, "end");
        celular.dispatchEvent(new Event("input", { bubbles: true }));
    });

    const configurarFormulario = (modo, datos = null, conservarValores = false) => {
        const esEdicion = modo === "editar";

        if (!conservarValores) {
            form.reset();
            mecanicoId.value = esEdicion && datos ? datos.id : "";
            window.jQuery?.(form).validate().resetForm();
            form.querySelectorAll(".input-validation-error").forEach(campo => campo.classList.remove("input-validation-error"));
            ci.value = esEdicion && datos ? datos.ci : "";
            complementoCi.value = esEdicion && datos ? datos.complementoCi : "";
            nombres.value = esEdicion && datos ? datos.nombres : "";
            primerApellido.value = esEdicion && datos ? datos.primerApellido : "";
            segundoApellido.value = esEdicion && datos ? datos.segundoApellido : "";
            genero.value = esEdicion && datos ? datos.genero : "";
            especialidad.value = esEdicion && datos ? datos.especialidad : "";
            celular.value = esEdicion && datos ? datos.celular : "";
        }

        document.getElementById("mecanico-datos-anteriores").hidden = !(esEdicion && !genero.value);
        especialidad.querySelectorAll("[data-especialidad-anterior]").forEach(opcion => { opcion.hidden = opcion.value !== especialidad.value; });
        formTitle.textContent = esEdicion ? "Editar Mecánico" : "Nuevo Mecánico";
        formDescription.textContent = esEdicion
            ? "Actualiza la información del mecánico seleccionado."
            : "Completa los datos para registrar un mecánico.";
        createSubmit.hidden = esEdicion;
        editSubmit.hidden = !esEdicion;
    };

    document.getElementById("abrir-crear-mecanico")?.addEventListener("click", () => {
        configurarFormulario("crear");
        formDialog.showModal();
    });

    document.querySelectorAll("[data-editar-mecanico]").forEach(button => {
        button.addEventListener("click", () => {
            configurarFormulario("editar", {
                id: button.dataset.id ?? "0",
                ci: button.dataset.ci ?? "",
                complementoCi: button.dataset.complementoCi ?? "",
                nombres: button.dataset.nombres ?? "",
                primerApellido: button.dataset.primerApellido ?? "",
                segundoApellido: button.dataset.segundoApellido ?? "",
                genero: button.dataset.genero ?? "",
                especialidad: button.dataset.especialidad ?? "",
                celular: button.dataset.celular ?? ""
            });
            formDialog.showModal();
        });
    });

    document.querySelectorAll("[data-eliminar-mecanico]").forEach(button => {
        button.addEventListener("click", () => {
            deleteId.value = button.dataset.id ?? "0";
            const nombreMecanico = [
                button.dataset.nombres,
                button.dataset.primerApellido,
                button.dataset.segundoApellido
            ]
                .filter(Boolean)
                .join(" ");

            deleteName.textContent = nombreMecanico || "este mecánico";
            deleteDialog.showModal();
        });
    });

    document.querySelectorAll("[data-close-dialog]").forEach(button => {
        button.addEventListener("click", () => {
            const dialog = button.closest("dialog");
            if (dialog instanceof HTMLDialogElement) {
                dialog.close();
            }
        });
    });

    form.addEventListener("submit", evento => {
        if (window.jQuery && !window.jQuery(form).valid()) { evento.preventDefault(); return; }
        if (form.dataset.guardando) { evento.preventDefault(); return; }
        form.dataset.guardando = "true";
    });

    const modoInicial = formDialog.dataset.openMode;
    if (modoInicial === "crear" || modoInicial === "editar") {
        configurarFormulario(modoInicial, null, true);
        formDialog.showModal();
    }
});
