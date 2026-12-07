(() => {
    "use strict";
    function inicializar(raiz) {
        raiz.querySelectorAll("[data-marca-input]").forEach(marca => {
            if (marca.dataset.catalogoInicializado) return;
            marca.dataset.catalogoInicializado = "true";
            const form = marca.form;
            const modelo = form.querySelector("[data-modelo-input]");
            const catalogo = JSON.parse(raiz.querySelector("[data-catalogo-vehiculos]")?.textContent || "{}");
            function actualizar(seleccionado = "") {
                const modelos = Object.hasOwn(catalogo, marca.value) ? catalogo[marca.value] : [];
                modelo.replaceChildren(new Option("Selecciona un modelo", ""));
                modelos.forEach(nombre => modelo.add(new Option(nombre, nombre)));
                modelo.value = modelos.includes(seleccionado) ? seleccionado : "";
                modelo.disabled = modelos.length === 0;
            }
            actualizar(modelo.value);
            marca.addEventListener("change", () => actualizar());
        });
    }
    inicializar(document);
    document.addEventListener("grupo-uno:formulario", e => inicializar(e.detail));
    // El alta alternativa conserva el formulario incompleto antes de navegar a Clientes.
    document.addEventListener("click", e => {
        const boton = e.target.closest("[data-registrar-cliente]");
        if (!boton) return;
        e.preventDefault();
        const form = boton.form;
        form.action = boton.formAction;
        form.removeAttribute("data-crud-form");
        HTMLFormElement.prototype.submit.call(form);
    });
})();
