import {
  recortarTexto,
  validarBusqueda,
  calcularSubtotalLinea,
  validarVentaAntesDeEnviar,
  formatearMoneda,
  debeMantenerVentaBloqueada,
  resumirLineas,
  describirItems,
  validarCantidad,
  calcularCambio
} from "./ventas-reglas.mjs";
import { crearBusquedaDinamica } from "./proveedores-busqueda.mjs";
import { normalizarRazonSocial, validarCampoCliente } from "./clientes-formulario.mjs";
import { contieneCaracteresNoPermitidos } from "./validacion-texto.mjs";
import { crearEstimadorDeDescuento, textosDeDescuento } from "./ventas-descuento.mjs";

const MAX_INTENTOS_ESTADO = 20;
const INTERVALO_ESTADO_MS = 1500;

function obtenerTokenAntiForgery(contenedor) {
  return contenedor.querySelector('input[name="__RequestVerificationToken"]')?.value ?? "";
}

async function leerJsonRespuesta(resp) {
  const tipoContenido = resp.headers.get("content-type") ?? "";
  if (!tipoContenido.toLowerCase().includes("application/json")
      && !tipoContenido.toLowerCase().includes("application/problem+json")) {
    throw new Error("El servidor devolvió una respuesta con formato no válido.");
  }
  try {
    return await resp.json();
  } catch {
    throw new Error("El servidor devolvió una respuesta JSON no válida.");
  }
}

function mensajeDeRespuesta(data, predeterminado) {
  const errores = Object.values(data?.erroresCampos ?? data?.errors ?? {})
    .flat()
    .filter(error => typeof error === "string" && error.trim());
  return [data?.mensaje ?? data?.detail ?? data?.title, ...errores].filter(Boolean).join(" ") || predeterminado;
}

function estadoVentaCanonico(estado) {
  switch (typeof estado === "string" ? estado.trim().toLowerCase() : "") {
    case "pendiente": return "Pendiente";
    case "confirmada": return "Confirmada";
    case "anulada": return "Anulada";
    case "cancelada": return "Cancelada";
    default: return "";
  }
}

function iniciarNuevaVenta(contenedor = document.querySelector("[data-venta-nueva]")) {
  if (!contenedor) return;

  let clienteSeleccionado = null;
  let lineas = [];
  let registrando = false;
  let edicionBloqueada = false;
  let ventaActual = null;
  let temporizadorEstado = null;

  const errorBox = contenedor.querySelector("[data-venta-error]");
  const estadoBox = contenedor.querySelector("[data-venta-estado]");
  const buscarClienteInput = contenedor.querySelector("[data-buscar-cliente]");
  const errorCliente = contenedor.querySelector("[data-error-cliente]");
  const resultadosCliente = contenedor.querySelector("[data-resultados-cliente]");
  const clienteSelBox = contenedor.querySelector("[data-cliente-seleccionado]");
  const clienteNombreEl = contenedor.querySelector("[data-cliente-nombre]");
  const clienteNitEl = contenedor.querySelector("[data-cliente-nit]");
  const btnLimpiarCliente = contenedor.querySelector("[data-limpiar-cliente]");
  const btnAbrirClienteRapido = contenedor.querySelector("[data-abrir-cliente-rapido]");

  const buscarProductoInput = contenedor.querySelector("[data-buscar-producto]");
  const resultadosProducto = contenedor.querySelector("[data-resultados-producto]");
  const tbody = contenedor.querySelector("[data-lineas-tbody]");

  const itemsEl = contenedor.querySelector("[data-resumen-items]");
  const subtotalEl = contenedor.querySelector("[data-resumen-subtotal]");
  const etiquetaDescuentoEl = contenedor.querySelector("[data-resumen-etiqueta-descuento]");
  const pistaEl = contenedor.querySelector("[data-resumen-pista]");
  const montoPagoInput = contenedor.querySelector("[data-monto-pago]");
  const cambioEl = contenedor.querySelector("[data-cambio]");
  const totalEl = contenedor.querySelector("[data-resumen-total]");
  const btnRegistrar = contenedor.querySelector("[data-btn-registrar]");
  const accionComprobante = contenedor.querySelector("[data-accion-comprobante]");
  const linkComprobante = contenedor.querySelector("[data-link-comprobante]");
  const accionRevisarEstado = contenedor.querySelector("[data-accion-revisar-estado]");
  const btnRevisarEstado = contenedor.querySelector("[data-btn-revisar-estado]");
  const accionNuevaVenta = contenedor.querySelector("[data-accion-nueva-venta]");
  const btnNuevaVenta = contenedor.querySelector("[data-btn-nueva-venta]");

  const modalConfirmarEl = document.querySelector("#confirmarVentaModal");
  const btnConfirmarVenta = modalConfirmarEl?.querySelector("[data-btn-confirmar-venta]");
  const modalClienteEl = document.querySelector("#clienteRapidoModal");
  let formClienteRapido = modalClienteEl?.querySelector("[data-form-cliente-rapido]");
  const errorClienteRapido = modalClienteEl?.querySelector("[data-cliente-rapido-error]");
  let camposClienteRapido = [];
  let botonGuardarCliente = null;
  let guardandoCliente = false;
  let ultimoErrorConsultaEstado = "";

  function mostrarError(mensaje) {
    if (!errorBox) return;
    if (!mensaje) {
      errorBox.textContent = "";
      errorBox.classList.add("d-none");
      return;
    }
    errorBox.textContent = mensaje;
    errorBox.classList.remove("d-none");
  }

  function mostrarEstado(mensaje, variante = "alert-info") {
    if (!estadoBox) return;
    if (!mensaje) {
      estadoBox.textContent = "";
      estadoBox.className = "alert d-none";
      return;
    }
    estadoBox.className = `alert ${variante}`;
    estadoBox.textContent = mensaje;
    estadoBox.classList.remove("d-none");
  }

  function establecerEdicionBloqueada(bloqueada) {
    edicionBloqueada = bloqueada;
    const controles = [
      buscarClienteInput,
      btnLimpiarCliente,
      btnAbrirClienteRapido,
      buscarProductoInput,
      montoPagoInput,
      ...camposClienteRapido,
      botonGuardarCliente,
      ...tbody.querySelectorAll("[data-cantidad-id], [data-quitar-id]")
    ];

    controles.filter(Boolean).forEach(control => {
      control.disabled = bloqueada;
    });
    actualizarBotonRegistrar();
  }

  function actualizarBotonRegistrar() {
    btnRegistrar.disabled = edicionBloqueada || lineas.some(linea => linea.error);
  }

  function mostrarErrorCliente(mensaje) {
    errorCliente.textContent = mensaje;
    errorCliente.classList.toggle("d-block", Boolean(mensaje));
    buscarClienteInput.classList.toggle("is-invalid", Boolean(mensaje));
  }

  function seleccionarCliente(cliente) {
    if (edicionBloqueada) return;
    clienteSeleccionado = cliente;
    clienteNombreEl.textContent = cliente.razonSocial;
    clienteNitEl.textContent = `NIT/CI: ${cliente.nitCi}`;
    clienteSelBox.classList.remove("d-none");
    resultadosCliente.classList.add("d-none");
    resultadosCliente.innerHTML = "";
    mostrarError("");
    mostrarErrorCliente("");
    buscadorClientes.cancelar();
    buscarClienteInput.value = "";
    actualizarResumen();
  }

  function limpiarCliente() {
    if (edicionBloqueada) return;
    clienteSeleccionado = null;
    clienteSelBox.classList.add("d-none");
    clienteNombreEl.textContent = "";
    clienteNitEl.textContent = "";
    actualizarResumen();
  }

  function actualizarResumen() {
    const resumen = resumirLineas(lineas);
    itemsEl.textContent = describirItems(resumen);
    subtotalEl.textContent = formatearMoneda(resumen.subtotal);
    estimador.actualizar(resumen.subtotal);
    actualizarBotonRegistrar();
  }

  function mostrarDescuento(estado) {
    const textos = textosDeDescuento(estado, formatearMoneda);
    etiquetaDescuentoEl.textContent = textos.etiqueta;
    pistaEl.textContent = textos.pista;
    totalEl.textContent = textos.total;
    if (modalConfirmarEl) {
      modalConfirmarEl.querySelector("[data-confirmar-etiqueta-descuento]").textContent = textos.etiqueta;
      modalConfirmarEl.querySelector("[data-confirmar-total]").textContent = textos.total;
    }
    actualizarCambio();
  }

  function actualizarCambio() {
    const total = estimador.estado.descuento?.total;
    const cambio = total === undefined ? { mensaje: "", falta: false } : calcularCambio(montoPagoInput.value, total);
    cambioEl.textContent = cambio.mensaje;
    cambioEl.classList.toggle("text-danger", cambio.falta);
    cambioEl.classList.toggle("fw-semibold", !cambio.falta);
  }

  function aplicarCantidad(linea, texto, ilegible = false) {
    const resultado = validarCantidad(texto, linea.stock, linea.descripcion, ilegible);
    linea.texto = texto;
    linea.cantidad = resultado.cantidad;
    linea.error = resultado.mensaje;
  }

  function iniciarNuevaVentaLimpia() {
    detenerConsultaEstado();
    establecerEdicionBloqueada(false);
    ventaActual = null;
    clienteSeleccionado = null;
    lineas = [];
    buscadorClientes.cancelar();
    buscadorProductos.cancelar();
    mostrarErrorCliente("");
    montoPagoInput.value = "";
    buscarClienteInput.value = "";
    buscarProductoInput.value = "";
    clienteSelBox.classList.add("d-none");
    clienteNombreEl.textContent = "";
    clienteNitEl.textContent = "";
    resultadosCliente.replaceChildren();
    resultadosCliente.classList.add("d-none");
    resultadosProducto.replaceChildren();
    resultadosProducto.classList.add("d-none");
    accionComprobante.classList.add("d-none");
    accionRevisarEstado.classList.add("d-none");
    accionNuevaVenta.classList.add("d-none");
    linkComprobante.href = "#";
    mostrarError("");
    mostrarEstado("");
    ultimoErrorConsultaEstado = "";

    if (formClienteRapido) {
      formClienteRapido.reset();
      camposClienteRapido.forEach(input => {
        input.setCustomValidity("");
        input.classList.remove("is-invalid");
        input.removeAttribute("aria-invalid");
        const ayuda = input.closest(".mb-3")?.querySelector(".invalid-feedback");
        if (ayuda) ayuda.textContent = "";
      });
    }

    renderizarGrilla();
  }

  function renderizarGrilla() {
    tbody.innerHTML = "";
    if (lineas.length === 0) {
      const tr = document.createElement("tr");
      tr.dataset.filaVacia = "true";
      const td = document.createElement("td");
      td.colSpan = 6;
      const empty = document.createElement("div");
      empty.className = "empty-state py-4";
      const titulo = document.createElement("h3");
      titulo.textContent = "Sin productos agregados";
      const mensaje = document.createElement("p");
      mensaje.className = "mb-0";
      mensaje.textContent = "Busque y seleccione productos para armar la venta.";
      empty.append(titulo, mensaje);
      td.appendChild(empty);
      tr.appendChild(td);
      tbody.appendChild(tr);
      actualizarResumen();
      return;
    }

    for (const linea of lineas) {
      const tr = document.createElement("tr");
      const productoTd = document.createElement("td");
      const nombre = document.createElement("div");
      nombre.className = "fw-semibold";
      nombre.textContent = linea.descripcion;
      productoTd.appendChild(nombre);
      if (linea.codigo) {
        const codigo = document.createElement("small");
        codigo.className = "text-secondary";
        codigo.textContent = `Código: ${linea.codigo}`;
        productoTd.appendChild(codigo);
      }

      const precioTd = document.createElement("td");
      precioTd.className = "text-end text-nowrap";
      precioTd.textContent = formatearMoneda(linea.precioUnitario);
      const disponibleTd = document.createElement("td");
      disponibleTd.className = "text-end";
      disponibleTd.textContent = Number.isSafeInteger(linea.stock) ? String(linea.stock) : "—";

      const cantidadTd = document.createElement("td");
      const cantidad = document.createElement("input");
      cantidad.type = "number";
      cantidad.min = "1";
      cantidad.step = "1";
      cantidad.inputMode = "numeric";
      if (Number.isSafeInteger(linea.stock)) cantidad.max = String(linea.stock);
      cantidad.className = "form-control form-control-sm";
      cantidad.value = linea.texto;
      cantidad.disabled = edicionBloqueada;
      cantidad.dataset.cantidadId = String(linea.productoId);
      cantidad.setAttribute("aria-label", `Cantidad de ${linea.descripcion}`);
      const aviso = document.createElement("div");
      aviso.className = "invalid-feedback d-block";
      aviso.id = `error-cantidad-${linea.productoId}`;
      cantidad.setAttribute("aria-describedby", aviso.id);
      cantidadTd.append(cantidad, aviso);

      const subtotalTd = document.createElement("td");
      subtotalTd.className = "text-end fw-semibold text-nowrap";

      const pintar = () => {
        aviso.textContent = linea.error;
        cantidad.classList.toggle("is-invalid", Boolean(linea.error));
        cantidad.setAttribute("aria-invalid", String(Boolean(linea.error)));
        subtotalTd.textContent = linea.error
          ? "—"
          : formatearMoneda(calcularSubtotalLinea(linea.cantidad, linea.precioUnitario));
      };
      pintar();
      cantidad.addEventListener("input", () => {
        if (edicionBloqueada) return;
        aplicarCantidad(linea, cantidad.value, cantidad.validity.badInput);
        pintar();
        actualizarResumen();
      });

      const quitarTd = document.createElement("td");
      quitarTd.className = "text-end";
      const quitar = document.createElement("button");
      quitar.type = "button";
      quitar.disabled = edicionBloqueada;
      quitar.className = "btn btn-sm btn-outline-danger";
      quitar.dataset.quitarId = String(linea.productoId);
      quitar.title = `Quitar ${linea.descripcion}`;
      quitar.setAttribute("aria-label", `Quitar ${linea.descripcion}`);
      const icono = document.createElement("i");
      icono.className = "bi bi-trash3";
      icono.setAttribute("aria-hidden", "true");
      quitar.appendChild(icono);
      quitarTd.appendChild(quitar);

      tr.append(productoTd, precioTd, disponibleTd, cantidadTd, subtotalTd, quitarTd);
      tbody.appendChild(tr);
    }

    tbody.querySelectorAll("[data-quitar-id]").forEach(btn => {
      btn.addEventListener("click", () => {
        if (edicionBloqueada) return;
        const id = Number(btn.dataset.quitarId);
        lineas = lineas.filter(x => x.productoId !== id);
        renderizarGrilla();
      });
    });

    actualizarResumen();
  }

  function agregarProducto(prod) {
    if (edicionBloqueada) return;
    const id = Number(prod.id);
    const precio = Number(prod.precioVenta);
    const descripcionOriginal = String(prod.nombre ?? "");
    const descripcion = recortarTexto(prod.nombre);
    if (!Number.isSafeInteger(id) || id <= 0 || id > 2147483647 || !descripcion
      || descripcion.length > 150 || contieneCaracteresNoPermitidos(descripcionOriginal)
      || !Number.isFinite(precio) || precio < 0) {
      mostrarError("No se pudo agregar el producto porque sus datos no son válidos.");
      return;
    }

    const existente = lineas.find(x => x.productoId === id);
    const stock = Number.isSafeInteger(prod.stock) ? prod.stock : undefined;
    if (existente) {
      existente.stock = stock;
      aplicarCantidad(existente, String((existente.cantidad || 0) + 1));
    } else {
      const linea = { productoId: id, codigo: prod.codigo ?? "", descripcion, precioUnitario: precio, stock };
      aplicarCantidad(linea, "1");
      lineas.push(linea);
    }
    buscadorProductos.cancelar();
    resultadosProducto.classList.add("d-none");
    resultadosProducto.innerHTML = "";
    buscarProductoInput.value = "";
    mostrarError("");
    renderizarGrilla();
  }

  function pintarClientes({ resp, data }) {
      if (edicionBloqueada) return;
      if (!resp.ok || !data.ok) {
        mostrarError(mensajeDeRespuesta(data, "No se pudieron buscar los clientes."));
        return;
      }

      resultadosCliente.replaceChildren();
      if (!Array.isArray(data.items) || data.items.length === 0) {
        const vacio = document.createElement("div");
        vacio.className = "list-group-item text-secondary";
        vacio.textContent = "No se encontraron clientes activos.";
        resultadosCliente.appendChild(vacio);
        resultadosCliente.classList.remove("d-none");
        return;
      }

      for (const cliente of data.items) {
        const boton = document.createElement("button");
        boton.type = "button";
        boton.disabled = edicionBloqueada;
        boton.setAttribute("role", "option");
        boton.className = "list-group-item list-group-item-action d-flex justify-content-between align-items-center";

        const datos = document.createElement("span");
        const razonSocial = document.createElement("strong");
        razonSocial.textContent = cliente.razonSocial ?? "";
        const identificacion = document.createElement("small");
        identificacion.className = "text-secondary";
        identificacion.textContent = ` (${cliente.nitCi ?? ""})`;
        datos.append(razonSocial, identificacion);

        const seleccionar = document.createElement("span");
        seleccionar.className = "badge text-bg-light border";
        seleccionar.textContent = "Seleccionar";
        boton.append(datos, seleccionar);
        boton.addEventListener("click", () => seleccionarCliente(cliente));
        resultadosCliente.appendChild(boton);
      }
      resultadosCliente.classList.remove("d-none");
  }

  function pintarProductos({ resp, data }) {
      if (edicionBloqueada) return;
      if (!resp.ok || !data.ok) {
        mostrarError(mensajeDeRespuesta(data, "No se pudieron buscar los productos."));
        return;
      }

      resultadosProducto.replaceChildren();
      if (!Array.isArray(data.items) || data.items.length === 0) {
        const vacio = document.createElement("div");
        vacio.className = "list-group-item text-secondary";
        vacio.textContent = "No se encontraron productos activos.";
        resultadosProducto.appendChild(vacio);
        resultadosProducto.classList.remove("d-none");
        return;
      }

      for (const producto of data.items) {
        const boton = document.createElement("button");
        boton.type = "button";
        boton.disabled = edicionBloqueada;
        boton.setAttribute("role", "option");
        boton.className = "list-group-item list-group-item-action d-flex justify-content-between align-items-center";

        const datos = document.createElement("span");
        const nombre = document.createElement("strong");
        nombre.textContent = producto.nombre ?? "";
        const codigo = document.createElement("small");
        codigo.className = "text-secondary";
        codigo.textContent = producto.codigo ?? "";
        datos.append(nombre, document.createTextNode(" "), codigo);

        const disponible = document.createElement("small");
        const agotado = Number(producto.stock) <= 0;
        disponible.className = agotado ? "d-block text-danger" : "d-block text-secondary";
        disponible.textContent = agotado ? "Agotado" : `Stock disponible: ${producto.stock}`;
        datos.append(disponible);
        if (agotado) {
          boton.disabled = true;
          boton.classList.add("disabled");
        }

        const precio = document.createElement("span");
        precio.className = "fw-semibold";
        precio.textContent = formatearMoneda(producto.precioVenta);
        boton.append(datos, precio);
        boton.addEventListener("click", () => agregarProducto(producto));
        resultadosProducto.appendChild(boton);
      }
      resultadosProducto.classList.remove("d-none");
  }

  function crearSugerencias(input, resultados, handler, pintar, mensajeSinConexion) {
    const buscador = crearBusquedaDinamica({
      async consultar(texto, _pagina, signal) {
        const resp = await fetch(`?handler=${handler}&q=${encodeURIComponent(recortarTexto(texto))}`, { signal });
        return { resp, data: await leerJsonRespuesta(resp) };
      },
      mostrar: respuesta => {
        mostrarError("");
        pintar(respuesta);
      },
      error: () => mostrarError(mensajeSinConexion),
      ocupado: valor => input.setAttribute("aria-busy", String(valor))
    });
    const buscar = inmediato => {
      const texto = input.value;
      const demasiadoCorta = recortarTexto(texto).length < 2;
      const error = demasiadoCorta ? "" : validarBusqueda(texto);
      if (demasiadoCorta || error) {
        buscador.cancelar();
        resultados.replaceChildren();
        resultados.classList.add("d-none");
        mostrarError(error);
        return;
      }
      if (inmediato) buscador.buscar(texto); else buscador.programar(texto);
    };
    input.addEventListener("input", () => buscar(false));
    input.addEventListener("keydown", e => {
      if (e.key === "Enter") {
        e.preventDefault();
        buscar(true);
      }
    });
    return buscador;
  }

  function detenerConsultaEstado() {
    if (temporizadorEstado) {
      clearTimeout(temporizadorEstado);
      temporizadorEstado = null;
    }
  }

  function consultarEstadoPeriodico(ventaId, nroComprobante, intento = 1) {
    detenerConsultaEstado();
    accionRevisarEstado.classList.add("d-none");
    if (intento > MAX_INTENTOS_ESTADO) {
      const mensaje = ultimoErrorConsultaEstado
        ? `No se pudo confirmar el estado de la venta ${nroComprobante}. ${ultimoErrorConsultaEstado} La venta sigue bloqueada para evitar duplicados.`
        : `La venta ${nroComprobante} sigue Pendiente. La edición permanece bloqueada para evitar duplicados.`;
      mostrarEstado(mensaje, "alert-warning");
      accionRevisarEstado.classList.remove("d-none");
      return;
    }

    temporizadorEstado = setTimeout(async () => {
      try {
        const resp = await fetch(`?handler=EstadoVenta&id=${ventaId}`);
        const data = await leerJsonRespuesta(resp);
        if (!resp.ok || !data.ok || !data.venta) {
          ultimoErrorConsultaEstado = mensajeDeRespuesta(data, "No se pudo consultar el estado de la venta.");
          if (resp.status === 401 || resp.status === 403) {
            mostrarEstado(ultimoErrorConsultaEstado, "alert-warning");
            return;
          }
          consultarEstadoPeriodico(ventaId, nroComprobante, intento + 1);
          return;
        }

        if (typeof data.venta.descuento === "number") {
          descuentoEl.textContent = formatearMoneda(data.venta.descuento);
        }
        if (typeof data.venta.total === "number") {
          totalEl.textContent = formatearMoneda(data.venta.total);
        }

        const estado = estadoVentaCanonico(data.venta.estado);
        if (estado === "Pendiente") {
          ultimoErrorConsultaEstado = "";
          establecerEdicionBloqueada(true);
          mostrarEstado(`Venta ${nroComprobante} registrada. Estado: Pendiente.`, "alert-info");
          consultarEstadoPeriodico(ventaId, nroComprobante, intento + 1);
          return;
        }

        if (estado === "Confirmada") {
          establecerEdicionBloqueada(debeMantenerVentaBloqueada(estado));
          accionNuevaVenta.classList.remove("d-none");
          mostrarEstado(`Venta ${nroComprobante} registrada. Estado: Confirmada.`, "alert-success");
          if (linkComprobante && accionComprobante) {
            if (data.venta.urlComprobante) {
              linkComprobante.href = data.venta.urlComprobante;
              accionComprobante.classList.remove("d-none");
            } else {
              mostrarError("La venta se confirmó, pero no se pudo obtener el enlace al comprobante.");
            }
          }
          return;
        }

        if (estado === "Cancelada") {
          establecerEdicionBloqueada(debeMantenerVentaBloqueada(estado));
          accionNuevaVenta.classList.add("d-none");
          const textoMotivo = recortarTexto(data.venta.motivoAnulacion);
          const motivo = textoMotivo
            ? ` Motivo: ${textoMotivo}${/[.!?…]$/u.test(textoMotivo) ? "" : "."}`
            : "";
          mostrarEstado(`Venta ${nroComprobante} registrada. Estado: Cancelada.${motivo} Puede corregir los datos y volver a intentarlo.`, "alert-danger");
          return;
        }

        if (estado === "Anulada") {
          establecerEdicionBloqueada(debeMantenerVentaBloqueada(estado));
          accionNuevaVenta.classList.remove("d-none");
          mostrarEstado(`Venta ${nroComprobante} registrada. Estado: Anulada.`, "alert-warning");
          return;
        }

        establecerEdicionBloqueada(true);
        mostrarEstado("El servidor devolvió un estado de venta no reconocido.", "alert-warning");
      } catch {
        ultimoErrorConsultaEstado = "Ocurrió un problema de conexión.";
        consultarEstadoPeriodico(ventaId, nroComprobante, intento + 1);
      }
    }, INTERVALO_ESTADO_MS);
  }

  function solicitarConfirmacion() {
    if (registrando || edicionBloqueada) return;
    mostrarError("");
    if (!clienteSeleccionado) {
      mostrarErrorCliente("Seleccione un cliente antes de registrar la venta.");
      buscarClienteInput.focus();
      return;
    }
    const errorValidacion = validarVentaAntesDeEnviar({ cliente: clienteSeleccionado, lineas });
    if (errorValidacion) {
      mostrarError(errorValidacion);
      return;
    }

    const resumen = resumirLineas(lineas);
    const escribir = (selector, texto) => {
      modalConfirmarEl.querySelector(selector).textContent = texto;
    };
    escribir("[data-confirmar-cliente]", `${clienteSeleccionado.razonSocial} (NIT/CI: ${clienteSeleccionado.nitCi})`);
    escribir("[data-confirmar-items]", describirItems(resumen));
    mostrarDescuento(estimador.estado);
    btnConfirmarVenta.disabled = false;
    bootstrap.Modal.getOrCreateInstance(modalConfirmarEl).show();
  }

  function confirmarVenta() {
    if (btnConfirmarVenta.disabled) return;
    btnConfirmarVenta.disabled = true;
    bootstrap.Modal.getOrCreateInstance(modalConfirmarEl).hide();
    registrarVenta();
  }

  async function registrarVenta() {
    if (registrando || edicionBloqueada) return;
    mostrarError("");
    accionComprobante?.classList.add("d-none");
    accionRevisarEstado.classList.add("d-none");
    accionNuevaVenta.classList.add("d-none");

    const errorValidacion = validarVentaAntesDeEnviar({
      cliente: clienteSeleccionado,
      lineas
    });
    if (errorValidacion) {
      mostrarError(errorValidacion);
      return;
    }

    const lineasNormalizadas = lineas.map(l => ({
      productoId: l.productoId,
      descripcion: recortarTexto(l.descripcion),
      cantidad: Number(l.cantidad),
      precioUnitario: Number(l.precioUnitario)
    }));

    registrando = true;
    establecerEdicionBloqueada(true);
    let ventaAceptada = false;

    try {
      const resp = await fetch("?handler=RegistrarVenta", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "RequestVerificationToken": obtenerTokenAntiForgery(contenedor)
        },
        body: JSON.stringify({
          idCliente: clienteSeleccionado.id,
          lineas: lineasNormalizadas.map(({ productoId, descripcion, cantidad, precioUnitario }) => ({
            productoId,
            descripcion,
            cantidad,
            precioUnitario
          }))
        })
      });

      const data = await leerJsonRespuesta(resp);
      if (!resp.ok || !data.ok) {
        mostrarError(mensajeDeRespuesta(data, "No se pudo registrar la venta."));
        return;
      }

      ventaAceptada = true;
      ventaActual = {
        id: Number(data.ventaId),
        nroComprobante: String(data.nroComprobante ?? "")
      };
      const estadoInicial = estadoVentaCanonico(data.estado);
      mostrarEstado(estadoInicial === "Pendiente"
        ? `Venta ${data.nroComprobante} registrada. Estado: Pendiente.`
        : "La venta se registró, pero el estado inicial recibido no es válido.",
      estadoInicial === "Pendiente" ? "alert-info" : "alert-warning");
      ultimoErrorConsultaEstado = "";
      if (!Number.isSafeInteger(ventaActual.id) || ventaActual.id <= 0 || !ventaActual.nroComprobante) {
        mostrarEstado(
          "El servidor aceptó la venta, pero no devolvió datos válidos para consultar su estado. Revise el historial de ventas antes de intentar registrar otra.",
          "alert-warning");
        return;
      }
      consultarEstadoPeriodico(ventaActual.id, ventaActual.nroComprobante, 1);
    } catch (error) {
      mostrarError(error instanceof Error && error.name === "Error"
        ? error.message
        : "No se pudo conectar con el servidor para registrar la venta.");
    } finally {
      registrando = false;
      if (!ventaAceptada) {
        ventaActual = null;
        establecerEdicionBloqueada(false);
      }
    }
  }

  if (formClienteRapido) {
    formClienteRapido.noValidate = true;
    camposClienteRapido = [...formClienteRapido.querySelectorAll('input[name^="Form."]')];
    botonGuardarCliente = formClienteRapido.querySelector("[data-btn-guardar-cliente]");

    function validarCampoRapido(input) {
      if (contieneCaracteresNoPermitidos(input.value)) {
        const mensaje = "El campo contiene caracteres de control, HTML o símbolos no permitidos.";
        input.setCustomValidity(mensaje);
        input.classList.add("is-invalid");
        input.setAttribute("aria-invalid", "true");
        const ayuda = input.closest(".mb-3")?.querySelector(".invalid-feedback");
        if (ayuda) ayuda.textContent = mensaje;
        return false;
      }

      const nombre = input.name.substring("Form.".length);
      const mensaje = validarCampoCliente(nombre, input.value);
      input.setCustomValidity(mensaje);
      input.classList.toggle("is-invalid", Boolean(mensaje));
      input.setAttribute("aria-invalid", String(Boolean(mensaje)));
      const ayuda = input.closest(".mb-3")?.querySelector(".invalid-feedback");
      if (ayuda) ayuda.textContent = mensaje;
      return !mensaje && input.checkValidity();
    }

    function mostrarErroresCamposCliente(erroresCampos) {
      if (!erroresCampos || typeof erroresCampos !== "object") return;
      for (const [nombre, errores] of Object.entries(erroresCampos)) {
        const campo = camposClienteRapido.find(input =>
          input.name.split(".").pop().toLowerCase() === nombre.split(".").pop().toLowerCase());
        if (!campo || !Array.isArray(errores)) continue;
        const mensaje = errores.filter(error => typeof error === "string").join(" ");
        campo.setCustomValidity(mensaje);
        campo.classList.toggle("is-invalid", Boolean(mensaje));
        campo.setAttribute("aria-invalid", String(Boolean(mensaje)));
        const ayuda = campo.closest(".mb-3")?.querySelector(".invalid-feedback");
        if (ayuda) ayuda.textContent = mensaje;
      }
    }

    camposClienteRapido.forEach(input => input.addEventListener("input", () => validarCampoRapido(input)));
    formClienteRapido.addEventListener("submit", async e => {
      e.preventDefault();
      if (guardandoCliente || edicionBloqueada) return;
      if (errorClienteRapido) {
        errorClienteRapido.textContent = "";
        errorClienteRapido.classList.add("d-none");
      }

      const nitInput = formClienteRapido.querySelector('[name="Form.NitCi"]');
      const razonInput = formClienteRapido.querySelector('[name="Form.RazonSocial"]');
      const correoInput = formClienteRapido.querySelector('[name="Form.Correo"]');
      const telInput = formClienteRapido.querySelector('[name="Form.Telefono"]');

      const validosSinNormalizar = camposClienteRapido.map(validarCampoRapido);
      if (validosSinNormalizar.some(valido => !valido)) {
        camposClienteRapido[validosSinNormalizar.indexOf(false)]?.focus();
        return;
      }

      if (nitInput) nitInput.value = recortarTexto(nitInput.value);
      if (razonInput) razonInput.value = normalizarRazonSocial(razonInput.value);
      if (correoInput) correoInput.value = recortarTexto(correoInput.value);
      if (telInput) telInput.value = recortarTexto(telInput.value);

      const validos = camposClienteRapido.map(validarCampoRapido);
      if (validos.some(valido => !valido)) {
        camposClienteRapido[validos.indexOf(false)]?.focus();
        return;
      }

      guardandoCliente = true;
      if (botonGuardarCliente) botonGuardarCliente.disabled = true;
      try {
        const resp = await fetch("?handler=CrearCliente", {
          method: "POST",
          headers: {
            "Content-Type": "application/json",
            "RequestVerificationToken": obtenerTokenAntiForgery(contenedor)
          },
          body: JSON.stringify({
            nitCi: nitInput.value,
            razonSocial: razonInput.value,
            correo: correoInput.value || null,
            telefono: telInput.value || null
          })
        });
        const data = await leerJsonRespuesta(resp);
        if (!resp.ok || !data.ok || !data.cliente) {
          mostrarErroresCamposCliente(data.erroresCampos);
          if (errorClienteRapido) {
            errorClienteRapido.textContent = mensajeDeRespuesta(data, "No se pudo crear el cliente.");
            errorClienteRapido.classList.remove("d-none");
          }
          return;
        }

        seleccionarCliente(data.cliente);
        formClienteRapido.reset();
        camposClienteRapido.forEach(input => {
          input.setCustomValidity("");
          input.classList.remove("is-invalid");
          input.removeAttribute("aria-invalid");
          const ayuda = input.closest(".mb-3")?.querySelector(".invalid-feedback");
          if (ayuda) ayuda.textContent = "";
        });
        bootstrap.Modal.getOrCreateInstance(modalClienteEl).hide();
      } catch (error) {
        if (errorClienteRapido) {
          errorClienteRapido.textContent = error instanceof Error && error.name === "Error"
            ? error.message
            : "No se pudo conectar con el servidor para registrar el cliente.";
          errorClienteRapido.classList.remove("d-none");
        }
      } finally {
        guardandoCliente = false;
        if (botonGuardarCliente) botonGuardarCliente.disabled = false;
      }
    });
  }

  const buscadorClientes = crearSugerencias(buscarClienteInput, resultadosCliente, "BuscarClientes",
    pintarClientes, "No se pudo conectar con el servidor para buscar clientes.");
  const buscadorProductos = crearSugerencias(buscarProductoInput, resultadosProducto, "BuscarProductos",
    pintarProductos, "No se pudo conectar con el servidor para buscar productos.");
  const estimador = crearEstimadorDeDescuento({
    async consultar(subtotal, signal) {
      const resp = await fetch(`?handler=Descuento&subtotal=${subtotal.toFixed(2)}`, { signal });
      const data = await leerJsonRespuesta(resp);
      return resp.ok && data.ok ? data.descuento : null;
    },
    mostrar: mostrarDescuento
  });
  montoPagoInput.addEventListener("input", actualizarCambio);
  btnLimpiarCliente?.addEventListener("click", limpiarCliente);
  btnRegistrar?.addEventListener("click", solicitarConfirmacion);
  btnConfirmarVenta?.addEventListener("click", confirmarVenta);
  btnRevisarEstado?.addEventListener("click", () => {
    if (!ventaActual || registrando) return;
    ultimoErrorConsultaEstado = "";
    consultarEstadoPeriodico(ventaActual.id, ventaActual.nroComprobante, 1);
  });
  btnNuevaVenta?.addEventListener("click", iniciarNuevaVentaLimpia);
  renderizarGrilla();
}

if (typeof document !== "undefined") {
  document.addEventListener("DOMContentLoaded", () => iniciarNuevaVenta());
}