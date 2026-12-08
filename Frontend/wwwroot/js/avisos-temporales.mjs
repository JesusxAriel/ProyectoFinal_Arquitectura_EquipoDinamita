export function iniciarAvisosTemporales({ doc = document, alertas = bootstrap.Alert, temporizador = setTimeout } = {}) {
  doc.querySelectorAll('[data-aviso-ms]').forEach(aviso => {
    const milisegundos = Number(aviso.dataset.avisoMs);
    if (!Number.isFinite(milisegundos) || milisegundos <= 0) return;
    temporizador(() => {
      if (aviso.isConnected) alertas.getOrCreateInstance(aviso).close();
    }, milisegundos);
  });
}

// Avisos que otro script muestra y oculta en la misma página: se les agrega la «X»
// y se ocultan solos. Los informativos (una operación en curso) se quedan.
export function vigilarAviso(aviso, { temporizador = setTimeout, cancelar = clearTimeout, crearBoton } = {}) {
  const usaHidden = aviso.hidden === true;
  let reloj, anterior = null;
  const ocultar = () => {
    if (usaHidden) aviso.hidden = true;
    else aviso.classList.add('d-none');
  };

  return function revisar() {
    if (aviso.hidden || aviso.classList.contains('d-none')) {
      cancelar(reloj);
      anterior = null;
      return;
    }
    if (!aviso.querySelector('.btn-close')) {
      aviso.classList.add('alert-dismissible');
      aviso.append(crearBoton(ocultar));
    }
    if (aviso.textContent === anterior) return;
    anterior = aviso.textContent;
    cancelar(reloj);
    if (!aviso.classList.contains('alert-info')) reloj = temporizador(ocultar, 5000);
  };
}

function crearBotonCerrar(alCerrar) {
  const boton = document.createElement('button');
  boton.type = 'button';
  boton.className = 'btn-close';
  boton.setAttribute('aria-label', 'Cerrar aviso');
  boton.addEventListener('click', alCerrar);
  return boton;
}

if (typeof document !== 'undefined')
  document.addEventListener('DOMContentLoaded', () => {
    iniciarAvisosTemporales();
    document.querySelectorAll('[data-aviso-auto]').forEach(aviso => {
      const revisar = vigilarAviso(aviso, { crearBoton: crearBotonCerrar });
      new MutationObserver(revisar).observe(aviso, { attributes: true, childList: true, characterData: true, subtree: true });
      revisar();
    });
  });
