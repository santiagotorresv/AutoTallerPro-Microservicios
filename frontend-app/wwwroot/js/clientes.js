(() => {
    "use strict";
    if (window.jQuery?.validator) {
        window.jQuery.validator.addMethod("nombrepersona", function (valor, campo) {
            return this.optional(campo) || /^[\p{L} ]+$/u.test(valor.trim());
        }, "Solo se permiten letras y espacios.");
    }
    function inicializar(raiz) {
        raiz.querySelectorAll("[data-nombre-persona]").forEach(campo => {
            if (!window.jQuery?.validator || campo.dataset.nombreInicializado) return;
            campo.dataset.nombreInicializado = "true";
            window.jQuery.validator.unobtrusive.parse(campo.form);
            window.jQuery(campo).rules("remove", "regex");
            window.jQuery(campo).rules("add", { nombrepersona: true });
        });
    }
    inicializar(document);
    document.addEventListener("grupo-uno:formulario", e => inicializar(e.detail));
    document.addEventListener("input", e => {
        if (e.target.matches("[data-cliente-complemento]")) e.target.value = e.target.value.toUpperCase();
    });
    const buscador = document.getElementById("clientes-autocompletado");
    buscador?.addEventListener("autocompletado:seleccion", () => buscador.closest("form").requestSubmit());
})();
