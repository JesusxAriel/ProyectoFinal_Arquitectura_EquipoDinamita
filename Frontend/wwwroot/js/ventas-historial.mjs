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

export function filtrarAlElegir(selector) {
  selector.addEventListener("change", () => selector.form.requestSubmit());
}

export function iniciarProteccionDobleEnvio(documento) {
  documento.querySelectorAll("[data-anular-form]").forEach(protegerDobleEnvioAnulacion);
}

export const INTERVALO_REFRESCO_MS = 3000;

// Repite la actualización solo mientras quede alguna venta pendiente.
export function mantenerActualizado({ hayPendientes, actualizar,
  esperar = (accion, ms) => setTimeout(accion, ms), intervalo = INTERVALO_REFRESCO_MS }) {
  async function paso() {
    let seguir = true;
    try {
      seguir = await actualizar() !== false;
    } catch {
      // Un fallo de conexión se reintenta en la siguiente vuelta.
    }
    if (seguir && hayPendientes()) esperar(paso, intervalo);
  }
  if (hayPendientes()) esperar(paso, intervalo);
}

// Cambia solo filas, contador y paginación: el filtro y los modales no se tocan.
export function reemplazarLista(actual, nuevo) {
  const filas = nuevo.querySelector("[data-historial-filas]");
  if (!filas) return false;
  if (filas.dataset.historialFilas !== "ok") return true;

  for (const selector of ["[data-historial-filas]", "[data-historial-conteo]", "[data-historial-pie]"]) {
    const anterior = actual.querySelector(selector);
    const reciente = nuevo.querySelector(selector);
    if (anterior && reciente && anterior.textContent !== reciente.textContent) {
      anterior.replaceChildren(...reciente.childNodes);
    }
  }
  return true;
}

export function aplicarEstadoDetalle(modal, { estado, motivo }) {
  modal.dataset.detalleEstado = estado;
  modal.querySelector("[data-detalle-texto-estado]").textContent = estado;
  modal.querySelector("[data-detalle-comprobante]")
    .classList.toggle("d-none", estado !== "Confirmada" && estado !== "Anulada");
  if (estado === "Cancelada" && motivo) {
    const texto = modal.querySelector("[data-detalle-texto-motivo]");
    if (texto) texto.textContent = motivo;
    modal.querySelectorAll("[data-detalle-motivo]").forEach(parte => parte.classList.remove("d-none"));
  }
}

export function iniciarActualizacionAutomatica(contenedor, {
  pedir = (url, opciones) => fetch(url, opciones),
  analizar = html => new DOMParser().parseFromString(html, "text/html"),
  esperar
} = {}) {
  const detalle = contenedor.querySelector("[data-detalle-estado]");
  const detallePendiente = () => detalle?.dataset.detalleEstado === "Pendiente";
  const listaPendiente = () => Boolean(contenedor.querySelector('tr[data-estado="Pendiente"]'));

  mantenerActualizado({
    esperar,
    hayPendientes: () => listaPendiente() || detallePendiente(),
    async actualizar() {
      if (detallePendiente()) {
        const url = new URL(contenedor.dataset.urlEstado, "http://local");
        url.searchParams.set("id", detalle.dataset.detalleId);
        const resp = await pedir(url.pathname + url.search, { cache: "no-store" });
        const data = await resp.json();
        if (data.ok) aplicarEstadoDetalle(detalle, data);
      }
      if (!listaPendiente()) return true;
      const resp = await pedir(contenedor.dataset.urlLista, { cache: "no-store" });
      // Si ya no llega el historial (por ejemplo, sesión vencida), se deja de consultar.
      return reemplazarLista(contenedor, analizar(await resp.text()));
    }
  });
}

if (typeof document !== "undefined") {
  document.addEventListener("DOMContentLoaded", () => {
    iniciarProteccionDobleEnvio(document);
    document.querySelectorAll("[data-filtro-automatico]").forEach(filtrarAlElegir);
    const historial = document.querySelector("[data-historial]");
    if (historial) iniciarActualizacionAutomatica(historial);
  });
}
