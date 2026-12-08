import { contieneCaracteresNoPermitidos } from "./validacion-texto.mjs";

export function recortarTexto(valor) {
  return (valor ?? "").trim().replace(/\s+/gu, " ");
}

export function validarBusqueda(texto) {
  if (typeof texto !== "string" || texto.trim() === "") {
    return "Ingrese un término de búsqueda.";
  }
  if (contieneCaracteresNoPermitidos(texto)) {
    return "La búsqueda contiene caracteres no permitidos.";
  }
  if (recortarTexto(texto).length > 150) {
    return "La búsqueda admite hasta 150 caracteres.";
  }
  return "";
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

export function superaStock(cantidad, stock) {
  return Number.isSafeInteger(stock) && Number(cantidad) > stock;
}

export function mensajeStockInsuficiente(descripcion, stock) {
  if (stock <= 0) return `${descripcion} está agotado.`;
  const disponibles = stock === 1 ? "1 unidad disponible" : `${stock} unidades disponibles`;
  return `Solo hay ${disponibles} de ${descripcion}.`;
}

export function validarCantidad(texto, stock, descripcion, entradaIlegible = false) {
  const rechazar = (mensaje, cantidad = 0) => ({ cantidad, mensaje });
  if (entradaIlegible) return rechazar("La cantidad debe ser un número entero.");

  const limpio = String(texto ?? "").trim();
  if (limpio === "") return rechazar("Ingrese la cantidad.");

  const numero = Number(limpio);
  if (!Number.isFinite(numero)) return rechazar("La cantidad debe ser un número entero.");
  if (numero <= 0) return rechazar("La cantidad debe ser mayor que cero.");
  if (!Number.isInteger(numero)) return rechazar("La cantidad debe ser un número entero, sin decimales.");
  if (superaStock(numero, stock)) return rechazar(mensajeStockInsuficiente(descripcion, stock), numero);
  if (numero > 2147483647) return rechazar("La cantidad supera el máximo permitido.");
  return { cantidad: numero, mensaje: "" };
}

export function etiquetaDescuento(cliente) {
  if (!cliente) return "Descuento: seleccione un cliente";
  return cliente.esGenerico
    ? "Sin descuento (cliente genérico)"
    : `Descuento: cliente registrado (${PORCENTAJE_DESCUENTO} %)`;
}

export function calcularCambio(pago, total) {
  const texto = String(pago ?? "").trim();
  if (texto === "") return { mensaje: "", falta: false };

  const monto = Number(texto);
  if (!Number.isFinite(monto) || monto < 0) return { mensaje: "Ingrese un monto válido.", falta: true };

  const diferencia = (Math.round(monto * 100) - Math.round(total * 100)) / 100;
  return diferencia < 0
    ? { mensaje: `Faltan ${formatearMoneda(-diferencia)}.`, falta: true }
    : { mensaje: `Cambio a devolver: ${formatearMoneda(diferencia)}`, falta: false };
}

export const PORCENTAJE_DESCUENTO = 5;

export function estimarTotales(lineas, cliente) {
  const subtotal = calcularSubtotalVenta(lineas);
  const centavos = Math.round(subtotal * 100);
  const aplicaDescuento = Boolean(cliente) && !cliente.esGenerico;
  const descuentoCentavos = aplicaDescuento ? Math.round((centavos * PORCENTAJE_DESCUENTO) / 100) : 0;
  const unidades = (lineas ?? []).reduce((total, linea) => total + (Number(linea.cantidad) || 0), 0);
  return {
    productos: (lineas ?? []).length,
    unidades,
    subtotal,
    descuento: descuentoCentavos / 100,
    total: (centavos - descuentoCentavos) / 100
  };
}

export function describirItems({ productos, unidades }) {
  const textoUnidades = unidades === 1 ? "1 unidad" : `${unidades} unidades`;
  const textoProductos = productos === 1 ? "1 producto" : `${productos} productos`;
  return `${textoUnidades} en ${textoProductos}`;
}

export function validarVentaAntesDeEnviar({ cliente, lineas }) {
  if (!cliente || !Number.isSafeInteger(Number(cliente.id)) || Number(cliente.id) <= 0 || Number(cliente.id) > 2147483647) {
    return "Seleccione un cliente antes de registrar la venta.";
  }
  if (!Array.isArray(lineas) || lineas.length === 0) {
    return "Agregue al menos un producto a la venta.";
  }
  for (const linea of lineas) {
    if (!linea || typeof linea !== "object") {
      return "Revise los datos de cada producto en la venta.";
    }
    const descripcionOriginal = String(linea.descripcion ?? "");
    const descripcion = recortarTexto(descripcionOriginal);
    if (!Number.isSafeInteger(Number(linea.productoId)) || Number(linea.productoId) <= 0 || Number(linea.productoId) > 2147483647
      || !descripcion || descripcion.length > 150 || contieneCaracteresNoPermitidos(descripcionOriginal)
      || !Number.isFinite(Number(linea.precioUnitario))
      || Number(linea.precioUnitario) < 0) {
      return "Revise los datos de cada producto en la venta.";
    }
    if (!Number.isSafeInteger(linea.cantidad) || linea.cantidad <= 0 || linea.cantidad > 2147483647) {
      return `La cantidad de "${linea.descripcion}" debe ser un número entero mayor que cero.`;
    }
    if (superaStock(linea.cantidad, linea.stock)) {
      return mensajeStockInsuficiente(linea.descripcion, linea.stock);
    }
  }
  return "";
}

export function debeMantenerVentaBloqueada(estado) {
  return typeof estado !== "string" || estado.trim().toLowerCase() !== "cancelada";
}

export function formatearMoneda(monto) {
  const num = Number(monto ?? 0);
  if (!Number.isFinite(num)) return "—";
  return `Bs. ${num.toLocaleString("es-BO", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
}