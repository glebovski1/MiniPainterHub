// JSHelpers/domHelpers.js

window.domHelpers = window.domHelpers || {};

// The old drafts have no owner. Never import them into the next signed-in account.
for (const key of ["minipainterhub.createPostDraft.v1", "minipainterhub.hobbyProjectDraft.v1"]) {
  try {
    localStorage.removeItem(key);
  } catch {
    // Storage may be unavailable. Composers only read account-specific keys.
  }
}

function closeStaleComposer() {
  if (/^\/((posts|projects)\/new|posts\/\d+\/edit)\/?$/i.test(location.pathname)) {
    location.replace("/");
  }
}

window.addEventListener("storage", event => {
  if (event.key === "authToken" || event.key === null) closeStaleComposer();
});
window.addEventListener("pageshow", event => {
  if (event.persisted) closeStaleComposer();
});

window.domHelpers.configureTagEntry = input => {
  // Keep Enter on a tag from implicitly submitting the entire post.
  input.addEventListener("keydown", event => {
    if (event.key === "Enter") event.preventDefault();
  });
};

window.domHelpers.choosePhotos = (input, multiple) => {
  input.multiple = multiple;
  input.click();
};

window.domHelpers.enablePhotoDrop = zone => {
  zone.addEventListener("dragover", event => event.preventDefault());
  zone.addEventListener("drop", event => {
    event.preventDefault();
    const input = zone.querySelector("input[type=file]");
    if (input.disabled || !event.dataTransfer.files.length) return;
    input.multiple = true;
    input.files = event.dataTransfer.files;
    input.dispatchEvent(new Event("change", { bubbles: true }));
  });
};

window.domHelpers.createPhotoPreviews = (input, eligible) =>
  eligible.map((valid, index) => valid ? URL.createObjectURL(input.files[index]) : null);

window.domHelpers.getHeight = (el) => (el ? el.offsetHeight : 0);
window.domHelpers.focus = (el) => {
  try {
    if (el && typeof el.focus === "function") {
      el.focus({ preventScroll: true });
    }
  } catch {
    // no-op
  }
};
