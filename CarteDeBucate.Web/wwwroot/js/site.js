// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

document.addEventListener("DOMContentLoaded", () => {
    const editableForms = document.querySelectorAll(
        "form[data-track-unsaved-changes='true']");
    const importRecipeForm = document.querySelector(
        "form[data-import-recipe-form='true']");
    const globalSignOutForm = document.querySelector(
        "form[data-global-sign-out-form='true']");
    const passwordChangeForms = document.querySelectorAll(
        "form[data-password-change-form='true']");

    editableForms.forEach((form) => {
        form.dataset.hasUnsavedChanges = "false";

        form.addEventListener("input", markFormAsChanged);
        form.addEventListener("change", markFormAsChanged);
        form.addEventListener("submit", clearChangesBeforeValidSubmit);

        const navigationLinks = form.querySelectorAll(
            "a[data-confirm-unsaved-changes='true']");

        navigationLinks.forEach((link) => {
            link.addEventListener("click", confirmNavigationWithUnsavedChanges);
        });
    });

    if (importRecipeForm !== null) {
        importRecipeForm.addEventListener("submit", showImportLoadingState);
    }

    if (globalSignOutForm !== null) {
        globalSignOutForm.addEventListener("submit", confirmGlobalSignOut);
    }

    document.querySelectorAll("[data-password-toggle]").forEach((button) => {
        button.addEventListener("click", togglePasswordVisibility);
    });

    passwordChangeForms.forEach((form) => {
        form.addEventListener("submit", guardPasswordChangeSubmission);
    });
});

window.addEventListener("beforeunload", (event) => {
    if (!hasUnsavedChanges()) {
        return;
    }

    event.preventDefault();
    event.returnValue = "";
});

function markFormAsChanged(event) {
    if (!isEditableFormField(event.target)) {
        return;
    }

    event.currentTarget.dataset.hasUnsavedChanges = "true";
}

function clearChangesBeforeValidSubmit(event) {
    if (!event.currentTarget.checkValidity()) {
        return;
    }

    event.currentTarget.dataset.hasUnsavedChanges = "false";
}

function confirmNavigationWithUnsavedChanges(event) {
    const form = event.currentTarget.closest(
        "form[data-track-unsaved-changes='true']");

    if (form === null || form.dataset.hasUnsavedChanges !== "true") {
        return;
    }

    const shouldLeave = window.confirm(
        "Ai modificări nesalvate. Dacă părăsești pagina, modificările se vor pierde.");

    if (!shouldLeave) {
        event.preventDefault();
    }
}

function showImportLoadingState(event) {
    const form = event.currentTarget;

    if (!form.checkValidity()) {
        return;
    }

    const submitButton = form.querySelector(
        "button[data-import-submit-button='true']");

    if (submitButton === null) {
        return;
    }

    const submitText = submitButton.querySelector(
        "[data-import-submit-text='true']");
    const spinner = submitButton.querySelector(
        "[data-import-submit-spinner='true']");

    submitButton.disabled = true;

    if (submitText !== null) {
        submitText.textContent = "Se importă...";
    }

    if (spinner !== null) {
        spinner.classList.remove("d-none");
    }
}

function confirmGlobalSignOut(event) {
    const form = event.currentTarget;

    if (!form.checkValidity()) {
        return;
    }

    if (form.dataset.submitted === "true") {
        event.preventDefault();
        return;
    }

    if (!window.confirm(form.dataset.confirmationMessage)) {
        event.preventDefault();
        return;
    }

    const submitButton = form.querySelector(
        "button[data-global-sign-out-submit='true']");
    const submitLabel = form.querySelector(
        "[data-global-sign-out-submit-label='true']");

    form.dataset.submitted = "true";
    form.setAttribute("aria-busy", "true");

    if (submitButton !== null) {
        submitButton.disabled = true;
    }

    if (submitLabel !== null) {
        submitLabel.textContent = form.dataset.submittingLabel;
    }
}

function togglePasswordVisibility(event) {
    const button = event.currentTarget;
    const input = button.closest(".input-group")?.querySelector("input");

    if (input === null || input === undefined) {
        return;
    }

    const showing = input.type === "text";
    input.type = showing ? "password" : "text";
    button.textContent = showing
        ? button.dataset.showLabel
        : button.dataset.hideLabel;
    button.setAttribute("aria-label", button.textContent);
    button.setAttribute("aria-pressed", String(!showing));
}

function guardPasswordChangeSubmission(event) {
    const form = event.currentTarget;

    if (form.dataset.submitted === "true") {
        event.preventDefault();
        return;
    }

    if (!isPasswordChangeFormValid(form)) {
        event.preventDefault();
        return;
    }

    const submitButton = form.querySelector(
        "button[data-password-change-submit='true']");
    const submitLabel = form.querySelector(
        "[data-password-change-submit-label='true']");

    form.dataset.submitted = "true";
    form.setAttribute("aria-busy", "true");

    if (submitButton !== null) {
        submitButton.disabled = true;
    }

    if (submitLabel !== null) {
        submitLabel.textContent = form.dataset.submittingLabel;
    }
}

function isPasswordChangeFormValid(form) {
    if (!form.checkValidity()) {
        return false;
    }

    if (window.jQuery === undefined) {
        return true;
    }

    const jqueryForm = window.jQuery(form);
    const validator = jqueryForm.data("validator");

    return validator === undefined ||
        typeof jqueryForm.valid !== "function" ||
        jqueryForm.valid();
}

function isEditableFormField(element) {
    if (!(element instanceof HTMLElement)) {
        return false;
    }

    const tagName = element.tagName.toLowerCase();

    return tagName === "input"
        || tagName === "textarea"
        || tagName === "select";
}

function hasUnsavedChanges() {
    return document.querySelector(
        "form[data-track-unsaved-changes='true'][data-has-unsaved-changes='true']")
        !== null;
}
