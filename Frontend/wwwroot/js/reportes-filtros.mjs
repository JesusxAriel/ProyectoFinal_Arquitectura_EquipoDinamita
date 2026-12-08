import { crearBusquedaDinamica } from "./proveedores-busqueda.mjs";

export function iniciarFiltroDeCliente(formulario, { fetchImpl = fetch, crearBoton } = {}) {
  const texto = formulario.querySelector("[data-cliente-texto]");
  const id = formulario.querySelector("[data-cliente-id]");
  const lista = formulario.querySelector("[data-cliente-sugerencias]");

  const ocultar = () => {
    lista.replaceChildren();
    lista.classList.add("d-none");
  };
  const elegir = cliente => {
    id.value = String(cliente.id);
    texto.value = cliente.razonSocial;
    ocultar();
    formulario.requestSubmit();
  };
  const buscador = crearBusquedaDinamica({
    async consultar(busqueda, _pagina, signal) {
      const respuesta = await fetchImpl(`?handler=BuscarClientes&q=${encodeURIComponent(busqueda)}`, { signal });
      const datos = await respuesta.json();
      if (!respuesta.ok || !datos.ok) throw new Error(datos.mensaje);
      return datos.items;
    },
    mostrar(clientes) {
      ocultar();
      const opciones = clientes.length
        ? clientes.map(c => crearBoton(`${c.nitCi} — ${c.razonSocial}`, () => elegir(c)))
        : [crearBoton("No se encontraron clientes.")];
      lista.append(...opciones);
      lista.classList.remove("d-none");
    },
    error() {
      ocultar();
      lista.append(crearBoton("No se pudieron buscar los clientes."));
      lista.classList.remove("d-none");
    },
    ocupado: valor => texto.setAttribute("aria-busy", String(valor))
  });

  texto.addEventListener("input", () => {
    // Al editar el texto se quita el cliente elegido: el filtro vuelve a «Todos» hasta elegir otro.
    id.value = "";
    const busqueda = texto.value.trim();
    if (busqueda.length < 2) {
      buscador.cancelar();
      ocultar();
      return;
    }
    buscador.programar(busqueda);
  });

  return buscador;
}

if (typeof document !== "undefined") {
  const formulario = document.querySelector("[data-filtros-reporte]");
  if (formulario?.querySelector("[data-cliente-texto]")) {
    iniciarFiltroDeCliente(formulario, {
      crearBoton(etiqueta, alElegir) {
        const boton = document.createElement("button");
        boton.type = "button";
        boton.className = "list-group-item list-group-item-action";
        boton.textContent = etiqueta;
        if (alElegir) boton.addEventListener("click", alElegir);
        else boton.disabled = true;
        return boton;
      }
    });
  }
  formulario?.querySelectorAll("[data-aplicar-al-elegir]").forEach(selector =>
    selector.addEventListener("change", () => formulario.requestSubmit()));
}
