(() => {
    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

    document.querySelectorAll("[data-password-toggle]").forEach((button) => {
        button.addEventListener("click", () => {
            const targetId = button.dataset.passwordToggle;
            const input = targetId ? document.getElementById(targetId) : null;
            if (!(input instanceof HTMLInputElement)) return;

            const reveal = input.type === "password";
            input.type = reveal ? "text" : "password";
            button.setAttribute("aria-pressed", String(reveal));
            button.setAttribute("aria-label", reveal ? "Hide password" : "Show password");

            button.querySelector("[data-icon-show]")?.classList.toggle("d-none", reveal);
            button.querySelector("[data-icon-hide]")?.classList.toggle("d-none", !reveal);
        });
    });

    document.querySelectorAll("[data-history-back]").forEach((button) => {
        button.addEventListener("click", () => {
            const fallbackUrl = button.dataset.historyBack || "/login";
            if (window.history.length > 1) {
                window.history.back();
            } else {
                window.location.assign(fallbackUrl);
            }
        });
    });

    document.querySelectorAll("[data-page-reload]").forEach((button) => {
        button.addEventListener("click", () => {
            window.location.reload();
        });
    });

    const setFieldError = (input, errorEl, message) => {
        const hasError = Boolean(message);
        input.classList.toggle("is-input-error", hasError);
        input.setAttribute("aria-invalid", hasError ? "true" : "false");

        if (errorEl) {
            errorEl.textContent = message ?? "";
            errorEl.classList.toggle("d-none", !hasError);
            if (hasError && errorEl.id) {
                input.setAttribute("aria-describedby", errorEl.id);
            } else {
                input.removeAttribute("aria-describedby");
            }
        }
    };

    const bindFormValidation = (formId, fields) => {
        const form = document.getElementById(formId);
        if (!(form instanceof HTMLFormElement)) return;

        let hasSubmitted = false;
        const resolvedFields = fields
            .map((field) => ({
                ...field,
                input: document.getElementById(field.inputId),
                errorEl: document.getElementById(field.errorId),
            }))
            .filter((field) => field.input instanceof HTMLInputElement);

        resolvedFields.forEach((field) => {
            field.input.addEventListener("input", () => {
                if (hasSubmitted || field.input.getAttribute("aria-invalid") === "true") {
                    setFieldError(field.input, field.errorEl, null);
                }
            });
        });

        form.addEventListener("submit", (event) => {
            hasSubmitted = true;
            let firstInvalid = null;

            resolvedFields.forEach((field) => {
                const message = field.validate(field.input);
                setFieldError(field.input, field.errorEl, message);
                if (message && !firstInvalid) {
                    firstInvalid = field.input;
                }
            });

            if (firstInvalid) {
                event.preventDefault();
                firstInvalid.focus();
            }
        });
    };

    const validateEmailValue = (value) => {
        const trimmed = value.trim();
        if (!trimmed) return "Email address is required.";
        if (!emailRegex.test(trimmed)) return "Please enter a valid email address.";
        return null;
    };

    document.querySelectorAll("[data-dev-seed-email]").forEach((button) => {
        button.addEventListener("click", () => {
            const email = button.dataset.devSeedEmail;
            const emailInput = document.getElementById("login-email");
            const emailError = document.getElementById("login-email-error");
            if (!(emailInput instanceof HTMLInputElement) || !email) return;

            emailInput.value = email;
            setFieldError(emailInput, emailError, null);
            emailInput.focus();
        });
    });

    bindFormValidation("login-form", [
        {
            inputId: "login-email",
            errorId: "login-email-error",
            validate: (input) => validateEmailValue(input.value),
        },
        {
            inputId: "login-password",
            errorId: "login-password-error",
            validate: (input) => {
                if (!input.value) return "Password is required.";
                if (input.value.length < 6) return "Password must be at least 6 characters.";
                return null;
            },
        },
    ]);

    bindFormValidation("forgot-password-form", [
        {
            inputId: "forgot-email",
            errorId: "forgot-email-error",
            validate: (input) => validateEmailValue(input.value),
        },
    ]);

    bindFormValidation("reset-password-form", [
        {
            inputId: "reset-new-password",
            errorId: "reset-new-password-error",
            validate: (input) => {
                if (!input.value) return "New password is required.";
                if (input.value.length < 8) return "Password must be at least 8 characters long.";
                return null;
            },
        },
        {
            inputId: "reset-confirm-password",
            errorId: "reset-confirm-password-error",
            validate: (input) => {
                const newPassword = document.getElementById("reset-new-password");
                if (!input.value) return "Confirm password is required.";
                if (newPassword instanceof HTMLInputElement && input.value !== newPassword.value) {
                    return "Passwords do not match.";
                }
                return null;
            },
        },
    ]);
})();
