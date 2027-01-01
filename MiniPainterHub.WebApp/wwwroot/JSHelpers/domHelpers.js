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

// Remember only post links opened in this tab. Direct visits use the feed.
window.postNavigation = (() => {
    let source;
    document.addEventListener("click", event => {
        const link = event.target.closest("a[href]");
        if (!link || event.defaultPrevented || event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
        source = null;
        if (link.origin !== location.origin || !/^\/posts\/\d+$/.test(link.pathname)) return;
        const path = location.pathname;
        const names = { "/": "feed", "/feed/following": "Following", "/posts/mine": "My posts", "/search": "search results" };
        const name = names[path] || (/^\/(projects|users)\//.test(path) && document.querySelector("main h1")?.textContent.trim());
        if (name) source = { name, post: link.pathname, from: location.href, y: scrollY };
    }, true);

    return {
        origin: () => source?.post === location.pathname ? source.name : null,
        focusComposer: () => document.querySelector("#comments textarea, #comments a")?.focus(),
        back() {
            if (source?.post !== location.pathname) return false;
            const { from, y } = source;
            source = null;
            addEventListener("popstate", () => {
                if (location.href !== from || !y) return;
                const observer = new ResizeObserver(() => {
                    if (location.href !== from) return observer.disconnect();
                    window.scrollTo(0, y);
                    if (scrollY >= y - 1) observer.disconnect();
                });
                observer.observe(document.body);
                setTimeout(() => observer.disconnect(), 5000);
            }, { once: true });
            history.back();
            return true;
        }
    };
})();

window.domHelpers.wideInbox = () => window.matchMedia("(min-width: 992px)").matches;
window.domHelpers.latestMessage = thread => {
  if (thread) thread.scrollTop = thread.scrollHeight;
};
