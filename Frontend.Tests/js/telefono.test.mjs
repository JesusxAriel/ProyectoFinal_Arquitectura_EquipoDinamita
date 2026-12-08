import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";
import { validarCampoCliente } from "../../Frontend/wwwroot/js/clientes-formulario.mjs";

function validarTelefonoDeProveedor(valor) {
  let alCargar;
  let alEscribir;
  let error = "";
  const input = {
    name: "Form.NumeroEmpresa",
    value: valor,
    classList: { toggle() {} },
    addEventListener(evento, listener) { if (evento === "blur") alEscribir = listener; },
    closest: () => ({ querySelector: () => ({}) }),
    setAttribute() {},
    setCustomValidity(mensaje) { error = mensaje; }
  };
  const formulario = { addEventListener() {}, querySelectorAll: () => [input] };
  const document = {
    addEventListener(_evento, listener) { alCargar = listener; },
    querySelector: () => formulario,
    querySelectorAll: () => [],
    getElementById: () => null
  };
  const origen = new URL("../../Frontend/wwwroot/js/proveedores-formulario.js", import.meta.url);
  vm.runInNewContext(readFileSync(origen, "utf8"), { document, window: { addEventListener() {} } });
  alCargar();
  alEscribir({});
  return error;
}

test("el teléfono del cliente debe empezar con 6 o 7", () => {
  assert.equal(validarCampoCliente("Telefono", "44123456"), "El teléfono debe tener 8 dígitos y comenzar con 6 o 7.");
  assert.equal(validarCampoCliente("Telefono", "61234567"), "");
  assert.equal(validarCampoCliente("Telefono", "71234567"), "");
});

test("el teléfono del proveedor debe empezar con 6 o 7", () => {
  assert.match(validarTelefonoDeProveedor("44123456"), /comenzar con 6 o 7/);
  assert.equal(validarTelefonoDeProveedor("61234567"), "");
  assert.equal(validarTelefonoDeProveedor("71234567"), "");
});
