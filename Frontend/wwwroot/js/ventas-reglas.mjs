export function recortarTexto(valor) {
  return (valor ?? "").trim().replace(/\s+/gu, " ");
}

export function calcularSubtotalLinea(cantidad, precioUnitario) {
  const cant = Number(cantidad);
  const precio = Number(precioUnitario);
  if (!Number.isSafeInteger(cant) || cant <= 0 || cant > 2147483647 || !Number.isFinite(precio) || precio < 0) {
    return 0;
  }
  return Math.round(cant * precio * 100) / 100;
}

export function calcularSubtotalVenta(lineas) {
  const total = (lineas ?? []).reduce(
    (acc, linea) => acc + calcularSubtotalLinea(linea.cantidad, linea.precioUnitario),
    0
  );
  return Math.round(total * 100) / 100;
}

export function validarVentaAntesDeEnviar({ cliente, lineas }) {
  if (!cliente || !Number.isSafeInteger(Number(cliente.id)) || Number(cliente.id) <= 0 || Number(cliente.id) > 2147483647) {
    return "Seleccione un cliente antes de registrar la venta.";
  }
  if (!Array.isArray(lineas) || lineas.length === 0) {
    return "Agregue al menos un producto a la venta.";
  }
  for (const linea of lineas) {
    if (!Number.isSafeInteger(Number(linea.productoId)) || Number(linea.productoId) <= 0 || Number(linea.productoId) > 2147483647
      || !recortarTexto(linea.descripcion) || !Number.isFinite(Number(linea.precioUnitario))
      || Number(linea.precioUnitario) < 0) {
      return "Revise los datos de cada producto en la venta.";
    }
    if (!Number.isSafeInteger(linea.cantidad) || linea.cantidad <= 0 || linea.cantidad > 2147483647) {
      return `La cantidad de "${linea.descripcion}" debe ser un número entero mayor que cero.`;
    }
  }
  return "";
}

export function formatearMoneda(monto) {
  const num = Number(monto ?? 0);
  if (!Number.isFinite(num)) return "—";
  return `Bs. ${num.toLocaleString("es-BO", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
}