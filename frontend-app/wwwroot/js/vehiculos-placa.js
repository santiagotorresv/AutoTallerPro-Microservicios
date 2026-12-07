(() => {
    "use strict";

    if (window.jQuery?.validator) {
        window.jQuery.validator.addMethod("placavehiculo", function (valor, campo) {
            if (this.optional(campo)) return true;
            const extranjera = campo.form.querySelector("[data-placa-extranjera]")?.checked;
            return (extranjera ? /^[A-Z0-9]{2,15}$/ : /^[0-9]{3,4}[A-Z]{3}$/).test(valor.replace(/[\s-]/g, "").toUpperCase());
        }, function (_, campo) {
            return campo.form.querySelector("[data-placa-extranjera]")?.checked
                ? "La placa extranjera debe contener entre 2 y 15 letras o números, en cualquier orden."
                : "La placa debe contener 3 o 4 números y 3 letras. Ejemplos: 123ABC o 1234ABC.";
        });
    }
    // Ajusta el campo de placa al modo nacional o extranjero. El servidor valida el formato.
    function inicializar(raiz) {
        raiz.querySelectorAll("[data-placa-extranjera]").forEach(interruptor => {
            if (interruptor.dataset.placaInicializada) return;
            interruptor.dataset.placaInicializada = "true";
            const formulario = interruptor.closest("form");
            const placa = formulario?.querySelector("[data-placa-input]");
            const ayuda = formulario?.querySelector("[data-placa-ayuda]");
            if (!placa) {
                return;
            }

            const actualizar = () => {
                const extranjera = interruptor.checked;
                placa.maxLength = extranjera ? 15 : 7;
                placa.placeholder = extranjera ? "Ej. AB123CD" : "Ej. 123ABC o 1234ABC";
                if (ayuda) {
                    ayuda.textContent = extranjera ? "Entre 2 y 15 letras o números." : "3 o 4 números y 3 letras.";
                }
            };

            if (window.jQuery?.validator) {
                window.jQuery.validator.unobtrusive.parse(formulario);
                window.jQuery(placa).rules("add", { placavehiculo: true });
            }
            placa.addEventListener("input", () => { placa.value = placa.value.toUpperCase(); });
            interruptor.addEventListener("change", () => { actualizar(); if (placa.value) window.jQuery?.(placa).valid(); });
            actualizar();
        });
    }
    inicializar(document);
    document.addEventListener("grupo-uno:formulario", evento => inicializar(evento.detail));
})();
