(() => {
    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    const phoneRegex = /^\+?[0-9() -]{10,20}$/;

    const toastNotice = document.querySelector("[data-validation-toast]");
    const toastMessage = toastNotice?.getAttribute("data-validation-toast");
    if (toastMessage && typeof window.mdmsToast === "function") {
        window.mdmsToast(toastMessage);
    }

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
        const resolved = fields
            .map((f) => ({
                ...f,
                input: document.getElementById(f.inputId),
                errorEl: document.getElementById(f.errorId),
            }))
            .filter((f) => f.input instanceof HTMLInputElement);

        resolved.forEach((f) => {
            f.input.addEventListener("input", () => {
                if (hasSubmitted || f.input.getAttribute("aria-invalid") === "true") {
                    setFieldError(f.input, f.errorEl, null);
                }
            });
        });

        form.addEventListener("submit", (event) => {
            hasSubmitted = true;
            let firstInvalid = null;

            resolved.forEach((f) => {
                const message = f.validate(f.input);
                setFieldError(f.input, f.errorEl, message);
                if (message && !firstInvalid) {
                    firstInvalid = f.input;
                }
            });

            if (firstInvalid) {
                event.preventDefault();
                firstInvalid.focus();
            }
        });
    };

    bindFormValidation("profile-details-form", [
        {
            inputId: "profile-name",
            errorId: "profile-name-error",
            validate: (input) => (!input.value.trim() ? "Full name is required." : null),
        },
        {
            inputId: "profile-email",
            errorId: "profile-email-error",
            validate: (input) => {
                const val = input.value.trim();
                if (!val) return "Email address is required.";
                if (!emailRegex.test(val)) return "Please enter a valid email address.";
                return null;
            },
        },
        {
            inputId: "profile-phone",
            errorId: "profile-phone-error",
            validate: (input) => {
                const val = input.value.trim();
                if (!val) return "Phone number is required.";
                if (!phoneRegex.test(val)) return "Enter a valid phone number (10 digits, or +91 followed by 10 digits).";
                const digits = val.replace(/\D/g, "");
                if (val.startsWith("+91")) {
                    if (digits.length !== 12) return "Phone numbers starting with +91 must have 10 digits after +91.";
                } else if (digits.length < 10 || digits.length > 15) {
                    return "Enter a valid phone number with 10 to 15 digits.";
                }
                return null;
            },
        },
    ]);

    bindFormValidation("profile-security-form", [
        {
            inputId: "current-password",
            errorId: "current-password-error",
            validate: (input) => (!input.value ? "Current password is required." : null),
        },
        {
            inputId: "new-password",
            errorId: "new-password-error",
            validate: (input) => {
                if (!input.value) return "New password is required.";
                if (input.value.length < 8) return "New password must be at least 8 characters.";
                return null;
            },
        },
        {
            inputId: "confirm-password",
            errorId: "confirm-password-error",
            validate: (input) => {
                const newPass = document.getElementById("new-password");
                if (!input.value) return "Confirm new password is required.";
                if (newPass instanceof HTMLInputElement && input.value !== newPass.value) {
                    return "New password and confirmation do not match.";
                }
                return null;
            },
        },
    ]);
})();
