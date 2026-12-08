import { convieneBuscar } from "./proveedores-busqueda.mjs";

// El listado de usuarios llega completo, así que se filtra en el navegador.
export function normalizar(texto) {
  return texto.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase().trim();
}

export function iniciarBusquedaUsuarios({ doc = document, esperar = setTimeout, cancelarEspera = clearTimeout } = {}) {
  const input = doc.querySelector("[data-usuarios-search]");
  if (!input) return;
  const filas = [...doc.querySelectorAll("[data-usuario-buscable]")];
  const contador = doc.querySelector("[data-usuarios-contador]");
  const sinCoincidencias = doc.querySelector("[data-usuarios-sin-coincidencias]");
  let temporizador;

  function filtrar() {
    const texto = normalizar(input.value);
    let visibles = 0;
    for (const fila of filas) {
      fila.hidden = !normalizar(fila.dataset.usuarioBuscable).includes(texto);
      if (!fila.hidden) visibles++;
    }
    contador.textContent = `${visibles} ${visibles === 1 ? "usuario" : "usuarios"}`;
    sinCoincidencias.hidden = visibles > 0 || filas.length === 0;
  }

  input.addEventListener("input", () => {
    cancelarEspera(temporizador);
    if (convieneBuscar(input.value)) temporizador = esperar(filtrar, 300);
  });
}

if (typeof document !== "undefined") document.addEventListener("DOMContentLoaded", () => iniciarBusquedaUsuarios());
