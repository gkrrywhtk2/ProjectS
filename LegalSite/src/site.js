"use strict";

document.querySelectorAll("[data-language-switcher]").forEach((selector) => {
  selector.addEventListener("change", () => {
    const locale = selector.value;
    const kind = selector.dataset.kind;
    const target = kind === "home" ? `/${locale}/` : `/${locale}/${kind}/`;
    window.location.assign(target);
  });
});
