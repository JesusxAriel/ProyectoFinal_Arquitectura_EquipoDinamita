// Desde la raíz: node --test Frontend.Tests/js/*.test.mjs
// Prueba de la API DOM utilizada para presentar nombres, sin navegador ni dependencias.
import assert from "node:assert/strict";
import test from "node:test";
import { readFileSync } from "node:fs";
import { runInNewContext } from "node:vm";

const source = readFileSync(new URL("../../Frontend/wwwroot/js/productos-formulario.js", import.meta.url), "utf8");

for (const nombre of ["<img src=x onerror=alert('xss')>", "Café  con  piña y ñandú 😀"]) {
  test(`el modal trata el nombre como texto: ${nombre}`, () => {
    let cargar, abrir;
    const destino = { textContent: "" };
    Object.defineProperty(destino, "innerHTML", { set() { throw new Error("No se debe interpretar el nombre como HTML"); } });
    const id = { value: "" };
    const modal = {
      addEventListener(_evento, callback) { abrir = callback; },
      querySelector(selector) { return selector === "[data-delete-id]" ? id : destino; }
    };
    const document = {
      addEventListener(_evento, callback) { cargar = callback; },
      querySelector() { return null; },
      querySelectorAll() { return []; },
      getElementById() { return modal; }
    };
    runInNewContext(source, { document, window: { addEventListener() {} } });
    cargar();
    abrir({ relatedTarget: { dataset: { id: "7", nombre } } });
    assert.equal(destino.textContent, nombre);
    assert.equal(id.value, "7");
  });
}
