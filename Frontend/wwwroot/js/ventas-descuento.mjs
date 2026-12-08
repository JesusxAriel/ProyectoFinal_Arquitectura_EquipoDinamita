// Pide a Ventas el descuento del subtotal actual, esperando un momento entre cambios.
export function crearEstimadorDeDescuento({ consultar, mostrar, espera = 300,
  esperar = setTimeout, cancelarEspera = clearTimeout }) {
  let subtotalActual = null;
  let temporizador;
  let controlador;
  let estado = { pendiente: false, descuento: null };

  function publicar(nuevo) {
    estado = nuevo;
    mostrar(estado);
  }

  return {
    get estado() { return estado; },
    actualizar(subtotal) {
      // Sin cambios no se repite la consulta, salvo que la anterior haya fallado.
      if (subtotal === subtotalActual && (estado.pendiente || estado.descuento)) return mostrar(estado);
      subtotalActual = subtotal;
      cancelarEspera(temporizador);
      controlador?.abort();
      publicar({ pendiente: true, descuento: null });
      temporizador = esperar(async () => {
        const propio = new AbortController();
        controlador = propio;
        let descuento = null;
        try {
          descuento = await consultar(subtotal, propio.signal);
        } catch {
          // Sin respuesta: Ventas aplicará el descuento al registrar.
        }
        if (!propio.signal.aborted && subtotal === subtotalActual) publicar({ pendiente: false, descuento });
      }, espera);
    }
  };
}

export function textosDeDescuento({ pendiente, descuento }, formatear) {
  if (descuento) {
    return { etiqueta: descuento.etiqueta, pista: descuento.pista ?? "", total: formatear(descuento.total) };
  }
  return {
    etiqueta: pendiente ? "Calculando descuento…" : "No se pudo calcular el descuento; se aplicará al registrar.",
    pista: "",
    total: "—"
  };
}
