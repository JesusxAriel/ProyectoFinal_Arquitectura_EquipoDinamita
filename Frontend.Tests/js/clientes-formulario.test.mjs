import assert from "node:assert/strict";
import test from "node:test";
import { prepararFormularioCliente } from "../../Frontend/wwwroot/js/clientes-formulario.mjs";

function crearInput(name, value) {
  const listeners = {};
  const feedback = { textContent: "" };

  return {
    name,
    value,
    listeners,
    classList: { toggle() {} },
    addEventListener(event, listener) { listeners[event] = listener; },
    closest() { return { querySelector: () => feedback }; },
    setAttribute() {},
    setCustomValidity() {}
  };
}

test("el envío recorta NIT/CI, correo y teléfono sin cambiar la mayúscula de la razón social", () => {
  const inputs = [
    crearInput("Form.NitCi", " 12345 "),
    crearInput("Form.RazonSocial", "  Juan   Pérez  "),
    crearInput("Form.Correo", " ana@example.com "),
    crearInput("Form.Telefono", " 77123456 ")
  ];
  const boton = { disabled: false };
  const listeners = {};
  const form = {
    addEventListener(event, listener) { listeners[event] = listener; },
    querySelectorAll(selector) {
      return selector === 'button[type="submit"]' ? [boton] : inputs;
    }
  };
  prepararFormularioCliente(form);

  let prevented = false;
  listeners.submit({ preventDefault() { prevented = true; } });

  assert.equal(prevented, false);
  assert.deepEqual(inputs.map(input => input.value), [
    "12345",
    "JUAN PÉREZ",
    "ana@example.com",
    "77123456"
  ]);
  assert.equal(boton.disabled, true);
});
