(() => {
  "use strict";
  const form = document.querySelector("[data-mm-auth-form]");
  if (!form) return;

  document.querySelectorAll("[data-mm-password-toggle]").forEach((button) => {
    const input = document.getElementById(button.getAttribute("aria-controls"));
    if (!input) return;
    button.addEventListener("click", () => {
      const reveal = input.type === "password";
      input.type = reveal ? "text" : "password";
      button.textContent = reveal ? "Hide" : "Show";
      button.setAttribute("aria-label", reveal ? "Hide password" : "Show password");
      button.setAttribute("aria-pressed", String(reveal));
      input.focus({preventScroll:true});
    });
  });

  // A visible in-progress label prevents repeat clicks without interfering
  // with the native form submission or anti-forgery token.
  form.addEventListener("submit", () => {
    if (!form.checkValidity()) return;
    const submit = form.querySelector('button[type="submit"]');
    if (!submit) return;
    submit.setAttribute("aria-busy", "true");
    const text = submit.firstChild;
    if (text && text.nodeType === Node.TEXT_NODE)
      text.textContent = form.action.endsWith("/register") ? "Creating account " : "Signing in ";
  });
})();

