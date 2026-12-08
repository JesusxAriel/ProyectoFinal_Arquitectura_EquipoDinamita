import { validarAlInstante } from "./validacion-inmediata.mjs";

function validarImporte(texto, articulo) {
  if (texto === "") return `Ingrese ${articulo}.`;
  const sujeto = articulo.charAt(0).toUpperCase() + articulo.slice(1);
  if (!Number.isFinite(Number(texto)) || Number(texto) <= 0) return `${sujeto} debe ser mayor que cero.`;
  return /^\d{1,10}(\.\d{1,2})?$/.test(texto) ? "" : `${sujeto} admite hasta 2 decimales.`;
}

export function validarCampoProducto(nombre, valores, precioOriginal = null) {
  const valor = String(valores[nombre] ?? "").trim();
  switch (nombre) {
    case "Nombre":
      if (!valor) return "Ingrese el nombre.";
      return valor.length > 150 ? "El nombre admite hasta 150 caracteres." : "";
    case "Costo":
      return validarImporte(valor, "el costo");
    case "PrecioVenta": {
      const error = validarImporte(valor, "el precio de venta");
      if (error) return error;
      const costo = Number(valores.Costo);
      return costo > 0 && Number(valor) < costo ? "El precio de venta no puede ser menor que el costo." : "";
    }
    case "StockInicial":
      if (!valor) return "Ingrese el stock inicial.";
      return /^\d+$/.test(valor) && Number(valor) <= 2147483647 ? "" : "El stock inicial debe ser un número entero, cero o mayor.";
    case "CategoriaId":
      return valor && valor !== "0" ? "" : "Seleccione una categoría.";
    case "EmpaqueId":
      return valor && valor !== "0" ? "" : "Seleccione un empaque.";
    case "ProveedorId":
      return valor ? "" : "Seleccione un proveedor.";
    case "MotivoCambioPrecio": {
      const cambio = precioOriginal !== null && Number(valores.PrecioVenta) !== precioOriginal;
      return cambio && !valor ? "Indique el motivo del cambio de precio de venta." : "";
    }
    default:
      return "";
  }
}

if (typeof document !== "undefined") {
  document.addEventListener("DOMContentLoaded", () => {
    const formulario = document.querySelector("#productoModal form");
    if (!formulario) return;

    const campos = [...formulario.querySelectorAll('[name^="Form."]')].filter(c => c.type !== "hidden" && !c.readOnly);
    const original = formulario.querySelector("[data-precio-original]")?.dataset.precioOriginal;
    const precioOriginal = original ? Number(original) : null;
    // Un número ilegible (por ejemplo «1e») deja el valor vacío en el navegador.
    const valores = () => Object.fromEntries(campos.map(c => [c.name.slice(5), c.value]));

    validarAlInstante(formulario, campos,
      nombre => validarCampoProducto(nombre.slice(5), valores(), precioOriginal),
      { "Form.Costo": ["Form.PrecioVenta"], "Form.PrecioVenta": ["Form.MotivoCambioPrecio"] });
  });
}
