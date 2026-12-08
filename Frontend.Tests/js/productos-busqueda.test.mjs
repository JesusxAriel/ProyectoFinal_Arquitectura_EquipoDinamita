// Desde la raíz: node --test Frontend.Tests/js/*.test.mjs
// Dobles DOM para la actualización dinámica; no son pruebas de navegador.
import assert from "node:assert/strict";
import test from "node:test";
import { iniciarBusquedaProductos, urlBusquedaProductos } from "../../Frontend/wwwroot/js/productos-busqueda.mjs";

const filtros = [
  ["Estado", "Activos"], ["OrdenarPor", "PrecioVenta"], ["Descendente", "True"], ["TamanoPagina", "25"]
];

test("la búsqueda conserva filtros y paginación sin añadir restricciones de stock", () => {
  const url = urlBusquedaProductos("http://frontend.test/Productos?handler=Editar&EditarId=1&DetalleId=2&Nuevo=true#productoModal", filtros, "  Arroz & agua  ", 2);
  assert.equal(url.pathname, "/Productos");
  assert.equal(url.searchParams.get("Busqueda"), "Arroz & agua");
  assert.equal(url.searchParams.get("Pagina"), "2");
  for (const [key, value] of filtros) assert.equal(url.searchParams.get(key), value);
  for (const key of ["handler", "EditarId", "DetalleId", "Nuevo", "stock", "Stock"]) assert.equal(url.searchParams.has(key), false);
  assert.equal(url.hash, "");
});

test("limpiar una búsqueda vuelve a la primera página y conserva el estado", () => {
  const url = urlBusquedaProductos("http://frontend.test/Productos?Busqueda=anterior&Pagina=3", filtros, "   ");
  assert.equal(url.searchParams.has("Busqueda"), false);
  assert.equal(url.searchParams.get("Pagina"), "1");
  assert.equal(url.searchParams.get("Estado"), "Activos");
});

function entorno(t, tablaHtml, { fallo = false } = {}) {
  const anteriorFormData = globalThis.FormData;
  const anteriorParser = globalThis.DOMParser;
  const nodos = new Map();
  const nuevo = (selector, datos = {}) => ({
    ...datos,
    replaceWith(nodo) { nodos.set(selector, nodo); },
    remove() { nodos.delete(selector); }
  });
  nodos.set(".table-responsive", nuevo(".table-responsive", { outerHTML: "tabla anterior" }));
  nodos.set(".directory-count", nuevo(".directory-count", { textContent: "datos anteriores" }));
  nodos.set(".table-footer", nuevo(".table-footer"));
  const alerta = { hidden: true, textContent: "" };
  const estado = { textContent: "" };
  const atributos = {};
  const card = {
    querySelector(selector) { return selector === "[data-search-error]" ? alerta : selector === "[data-search-status]" ? estado : nodos.get(selector); },
    addEventListener() {},
    setAttribute(key, value) { atributos[key] = value; }
  };
  const input = { value: "arroz", addEventListener() {} };
  const limpiar = { addEventListener() {} };
  const form = {
    datos: filtros,
    querySelector(selector) { return selector === "[name=Busqueda]" ? input : limpiar; },
    querySelectorAll() { return []; },
    closest() { return card; },
    addEventListener() {}
  };
  const modales = [
    { action: "http://frontend.test/Productos?handler=Guardar&Busqueda=anterior&Pagina=1" },
    { action: "http://frontend.test/Productos?handler=Desactivar&Busqueda=anterior&Pagina=1" }
  ];
  const tabla = { outerHTML: tablaHtml };
  const pie = { querySelector() { return { textContent: "2" }; } };
  const html = {
    querySelector(selector) {
      if (selector === ".producto-directory .table-responsive") return tabla;
      if (selector === ".producto-directory .directory-count") return { textContent: "2 productos" };
      if (selector === ".producto-directory .table-footer") return pie;
      return null;
    }
  };
  globalThis.FormData = class { constructor(elemento) { return elemento.datos; } };
  globalThis.DOMParser = class { parseFromString(texto, tipo) { assert.equal(texto, tablaHtml); assert.equal(tipo, "text/html"); return html; } };
  t.after(() => { globalThis.FormData = anteriorFormData; globalThis.DOMParser = anteriorParser; });
  const doc = {
    querySelector() { return form; },
    querySelectorAll() { return modales; },
    importNode(nodo, profundo) { assert.equal(profundo, true); return { ...nodo }; }
  };
  let urlFinal;
  const consultas = [];
  const win = {
    location: { href: "http://frontend.test/Productos?handler=Editar&EditarId=1" },
    history: { replaceState(_state, _title, url) { urlFinal = url; } },
    addEventListener() {}
  };
  const fetcher = async (url, opciones) => {
    consultas.push({ url, opciones });
    return { url: url.href, status: fallo ? 503 : 200, ok: !fallo, async text() { return tablaHtml; } };
  };
  return { buscador: iniciarBusquedaProductos({ doc, win, fetcher }), nodos, modales, alerta, estado, atributos, consultas, urlFinal: () => urlFinal };
}

for (const stock of [50, 0]) {
  test(`actualizar el listado conserva el stock ${stock}, las acciones y las rutas de los modales`, async t => {
    const tabla = `<table><thead><tr><th>Stock</th></tr></thead><tbody><tr><td>${stock}</td><td><form action="?handler=Detalle">Ver</form></td></tr></tbody></table>`;
    const e = entorno(t, tabla);
    await e.buscador.buscar("arroz", 2);
    assert.equal(e.nodos.get(".table-responsive").outerHTML, tabla);
    assert.equal(e.estado.textContent, "2 productos");
    assert.equal(e.alerta.hidden, true);
    assert.equal(e.atributos["aria-busy"], "false");
    assert.equal(e.consultas[0].opciones.credentials, "same-origin");
    assert.equal(e.consultas[0].url.searchParams.get("Pagina"), "2");
    assert.equal(e.consultas[0].url.searchParams.has("stock"), false);
    for (const modal of e.modales) {
      const url = new URL(modal.action);
      assert.equal(url.searchParams.get("Busqueda"), "arroz");
      assert.equal(url.searchParams.get("Pagina"), "2");
      for (const [key, value] of filtros) assert.equal(url.searchParams.get(key), value);
      assert.ok(["Guardar", "Desactivar"].includes(url.searchParams.get("handler")));
    }
    assert.equal(e.urlFinal().searchParams.has("EditarId"), false);
  });
}

test("el reemplazo dinámico conserva las siete columnas del estado vacío", async t => {
  const tabla = '<table><tbody><tr><td colspan="7">No hay productos para mostrar</td></tr></tbody></table>';
  const e = entorno(t, tabla);
  await e.buscador.buscar("VACIO");
  assert.equal(e.nodos.get(".table-responsive").outerHTML, tabla);
});

test("un fallo de consulta conserva la tabla y los modales e informa en español", async t => {
  const e = entorno(t, "sin respuesta", { fallo: true });
  const acciones = e.modales.map(modal => modal.action);
  await e.buscador.buscar("arroz", 2);
  assert.equal(e.nodos.get(".table-responsive").outerHTML, "tabla anterior");
  assert.deepEqual(e.modales.map(modal => modal.action), acciones);
  assert.equal(e.alerta.hidden, false);
  assert.equal(e.alerta.textContent, "No se pudo actualizar la búsqueda de productos. Inténtelo de nuevo.");
  assert.equal(e.atributos["aria-busy"], "false");
});
