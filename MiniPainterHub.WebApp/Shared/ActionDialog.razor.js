export function show(dialog) {
    // Native modal focus containment. Escape and platform back take the same safe path as Cancel.
    dialog.addEventListener("cancel", event => {
        event.preventDefault();
        dialog.querySelector("[data-dialog-cancel]")?.click();
    });
    dialog.showModal();
}
