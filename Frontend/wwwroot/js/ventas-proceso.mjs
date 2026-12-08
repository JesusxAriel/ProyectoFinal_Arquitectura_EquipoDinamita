// Seguimiento de una venta recién registrada hasta que la saga la confirma o la cancela.
export const INTERVALO_CONSULTA_MS = 1000;
export const LIMITE_CONSULTA_MS = 30000;

const ESTADOS_FINALES = { confirmada: "Confirmada", cancelada: "Cancelada", anulada: "Anulada" };

// consultar() devuelve { venta } o { sinPermiso: mensaje }; cualquier otra cosa se reintenta.
export function seguirVenta({
  consultar,
  alTerminar,
  esperar = (accion, ms) => setTimeout(accion, ms),
  cancelarEspera = id => clearTimeout(id),
  intervalo = INTERVALO_CONSULTA_MS,
  limite = LIMITE_CONSULTA_MS
}) {
  let terminado = false;
  let siguiente;

  function detener() {
    terminado = true;
    cancelarEspera(siguiente);
    cancelarEspera(plazo);
  }

  function terminar(resultado) {
    if (terminado) return;
    detener();
    alTerminar(resultado);
  }

  async function paso() {
    let respuesta = null;
    try {
      respuesta = await consultar();
    } catch {
      // Un fallo de conexión no corta el seguimiento: se vuelve a consultar.
    }
    if (terminado) return;
    if (respuesta?.sinPermiso) {
      terminar({ estado: "SinConsulta", mensaje: respuesta.sinPermiso });
      return;
    }
    const estado = ESTADOS_FINALES[String(respuesta?.venta?.estado ?? "").trim().toLowerCase()];
    if (estado) {
      terminar({ estado, venta: respuesta.venta });
      return;
    }
    siguiente = esperar(paso, intervalo);
  }

  const plazo = esperar(() => terminar({ estado: "EnProceso" }), limite);
  siguiente = esperar(paso, intervalo);
  return { detener };
}

export function motivoLegible(motivo, lineas = []) {
  let texto = String(motivo ?? "").trim();
  if (!texto) return "No se indicó el motivo.";
  texto = texto.replace(/^El producto (\d+) no existe/u, (original, id) => {
    const linea = lineas.find(item => item.productoId === Number(id));
    return linea ? `El producto «${linea.descripcion}» no existe` : original;
  });
  return /[.!?…]$/u.test(texto) ? texto : `${texto}.`;
}

export function vistaDelProceso(resultado, { numero = "", lineas = [], formatear = String } = {}) {
  const venta = resultado.venta ?? {};
  const referencia = numero ? `Venta ${numero}` : "La venta";
  const vista = {
    procesando: false, titulo: "", mensaje: "", icono: "", tono: "",
    comprobante: "", historial: false, nueva: false, reintentar: false
  };

  switch (resultado.estado) {
    case "Procesando":
      return { ...vista, procesando: true, titulo: "Procesando venta…",
        mensaje: `${referencia} registrada. Esperando la confirmación del inventario.` };
    case "Confirmada": {
      const total = typeof venta.total === "number" ? ` Total: ${formatear(venta.total)}.` : "";
      const sinEnlace = venta.urlComprobante ? "" : " El comprobante está disponible en el historial.";
      return { ...vista, titulo: "Venta confirmada", mensaje: `Número: ${numero}.${total}${sinEnlace}`,
        icono: "bi-check-circle-fill", tono: "success", comprobante: venta.urlComprobante ?? "", nueva: true };
    }
    case "Cancelada":
      return { ...vista, titulo: "Venta cancelada", mensaje: motivoLegible(venta.motivoAnulacion, lineas),
        icono: "bi-x-circle-fill", tono: "danger", reintentar: true };
    case "Anulada":
      return { ...vista, titulo: "Venta anulada", mensaje: `${referencia} fue anulada.`,
        icono: "bi-slash-circle", tono: "warning", historial: true, nueva: true };
    default: {
      const aviso = resultado.mensaje ? `${resultado.mensaje} ` : "";
      return { ...vista, titulo: referencia,
        mensaje: `${aviso}La venta sigue en proceso. Puede revisarla en el historial.`,
        icono: "bi-hourglass-split", tono: "warning", historial: true, nueva: true };
    }
  }
}
