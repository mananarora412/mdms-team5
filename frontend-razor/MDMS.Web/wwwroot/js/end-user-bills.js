(() => {
    document.querySelectorAll("[data-auto-submit]").forEach((select) => {
        select.addEventListener("change", () => {
            select.closest("form")?.submit();
        });
    });

    document.querySelectorAll("[data-pay-preview]").forEach((button) => {
        button.addEventListener("click", () => {
            const month = button.dataset.payPreview;
            const message = month
                ? `Online payment for ${month} is not available in Phase 1 (read-only preview).`
                : "Payments are not part of Phase 1 (read-only preview).";
            if (typeof window.mdmsToast === "function") {
                window.mdmsToast(message);
            }
        });
    });

    document.querySelectorAll("[data-print-bill]").forEach((button) => {
        button.addEventListener("click", () => {
            window.print();
        });
    });
})();
