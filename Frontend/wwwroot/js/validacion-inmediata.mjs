// Validación debajo de cada campo: aparece al salir del campo, o al escribir después de haberlo tocado.
export function validarAlInstante(formulario, campos, mensajeDe, dependencias = {}) {
  const tocados = new Set();
  formulario.noValidate = true;

  const mensajeEn = campo => formulario.querySelector(`[data-valmsg-for="${campo.name}"]`);

  function revisar(campo, mostrar) {
    const mensaje = mensajeDe(campo.name);
    campo.setCustomValidity(mensaje);
    if (!mostrar) return !mensaje;
    campo.classList.toggle("is-invalid", Boolean(mensaje));
    campo.setAttribute("aria-invalid", String(Boolean(mensaje)));
    const destino = mensajeEn(campo);
    if (destino) destino.textContent = mensaje;
    return !mensaje;
  }

  function alEscribir(campo) {
    // Un error que ya vino del servidor también cuenta como campo tocado.
    const mostrar = tocados.has(campo.name) || Boolean(mensajeEn(campo)?.textContent);
    revisar(campo, mostrar);
    for (const nombre of dependencias[campo.name] ?? []) {
      const otro = campos.find(c => c.name === nombre);
      if (otro) revisar(otro, tocados.has(otro.name) || Boolean(otro.value));
    }
  }

  for (const campo of campos) {
    revisar(campo, false);
    campo.addEventListener("input", () => alEscribir(campo));
    campo.addEventListener("change", () => alEscribir(campo));
    campo.addEventListener("blur", evento => {
      if (evento?.relatedTarget?.closest?.("[data-bs-dismiss]")) return;
      tocados.add(campo.name);
      revisar(campo, true);
    });
  }

  formulario.addEventListener("submit", evento => {
    const invalidos = campos.filter(campo => {
      tocados.add(campo.name);
      return !revisar(campo, true);
    });
    if (invalidos.length === 0) return;
    evento.preventDefault();
    invalidos[0].focus();
  });
}
