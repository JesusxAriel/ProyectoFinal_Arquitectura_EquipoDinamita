// Muestra el código sugerido mientras se escribe el nombre; el definitivo lo asigna el servidor al guardar.
export const ESPERA_CODIGO_MS = 300;

export function tieneLetras(nombre) {
  return /[a-z]/i.test(String(nombre ?? "").normalize("NFD"));
}

export function vistaPreviaDeCodigo(destino, origen, {
  pedir = url => fetch(url, { cache: "no-store", headers: { Accept: "application/json" } }),
  esperar = (accion, ms) => setTimeout(accion, ms),
  cancelarEspera = id => clearTimeout(id)
} = {}) {
  let temporizador;
  let consulta = 0;

  async function consultar(nombre, numero) {
    let codigo = "";
    try {
      const url = new URL(destino.dataset.codePreviewUrl, "http://local");
      url.searchParams.set("nombre", nombre);
      const respuesta = await pedir(url.pathname + url.search);
      if (respuesta.ok) codigo = (await respuesta.json()).codigo ?? "";
    } catch {
      // Sin respuesta el campo queda vacío y el servidor asigna el código al guardar.
    }
    if (numero === consulta) destino.value = codigo;
  }

  function actualizar() {
    cancelarEspera(temporizador);
    const numero = ++consulta;
    const nombre = origen.value.trim();
    if (!tieneLetras(nombre)) {
      destino.value = "";
      return;
    }
    temporizador = esperar(() => consultar(nombre, numero), ESPERA_CODIGO_MS);
  }

  origen.addEventListener("input", actualizar);
  // Al reabrir el formulario con errores el nombre ya viene escrito.
  actualizar();
}

if (typeof document !== "undefined") {
  document.addEventListener("DOMContentLoaded", () => {
    document.querySelectorAll("[data-code-preview-url]").forEach(destino => {
      const origen = document.querySelector(destino.dataset.codePreviewSource);
      if (origen) vistaPreviaDeCodigo(destino, origen);
    });
  });
}
