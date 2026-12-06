const form = document.getElementById("kc-form-login");
const username = form.elements.namedItem("username");
const password = form.elements.namedItem("password");
const errorTemplate = document.getElementById("autotaller-login-field-error");
const rejection = document.getElementById("autotaller-login-rejection");
const maxUsernameLength = 255;

password.closest(".pf-v5-c-input-group").after(document.getElementById("input-error-container-password"));

function showError(input, message) {
    const container = document.getElementById("input-error-container-" + input.name);
    input.setAttribute("aria-invalid", String(Boolean(message)));
    input.closest(".pf-v5-c-form-control").classList.toggle("pf-m-error", Boolean(message));
    container.replaceChildren();

    if (message) {
        const alert = errorTemplate.content.cloneNode(true);
        alert.querySelector("[data-field-message]").textContent = message;
        container.append(alert);
        input.setAttribute("aria-describedby", container.id);
    } else {
        input.removeAttribute("aria-describedby");
    }
}

form.addEventListener("submit", event => {
    const trimmedUsername = username?.value.replace(/^[\u0000-\u0020]+|[\u0000-\u0020]+$/g, "");
    let usernameError = "";
    if (username && !trimmedUsername) {
        usernameError = form.dataset.usernameRequired;
    } else if (trimmedUsername?.length > maxUsernameLength) {
        usernameError = form.dataset.usernameTooLong;
    }
    const passwordError = password.value ? "" : form.dataset.passwordRequired;

    if (username) showError(username, usernameError);
    showError(password, passwordError);
    if (usernameError || passwordError) {
        event.preventDefault();
        event.stopImmediatePropagation();
        rejection?.remove();
        (usernameError ? username : password).focus();
    }
}, { capture: true });

form.addEventListener("input", event => {
    const input = event.target;
    if (input !== username && input !== password) return;

    rejection?.remove();
    if (input.getAttribute("aria-invalid") === "true") showError(input, "");
});
