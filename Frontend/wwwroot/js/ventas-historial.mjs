export function protegerDobleEnvioAnulacion(formulario) {
  let enProceso = false;
  const boton = formulario.querySelector("[data-anular-submit]");

  formulario.addEventListener("submit", evento => {
    if (enProceso) {
      evento.preventDefault();
      return;
    }

    enProceso = true;
    if (boton) boton.disabled = true;
    formulario.setAttribute("aria-busy", "true");
  });
}

export function iniciarProteccionDobleEnvio(documento) {
  documento.querySelectorAll("[data-anular-form]").forEach(protegerDobleEnvioAnulacion);
}

if (typeof document !== "undefined") {
  document.addEventListener("DOMContentLoaded", () => iniciarProteccionDobleEnvio(document));
}
