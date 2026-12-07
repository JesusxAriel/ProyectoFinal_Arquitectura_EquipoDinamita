const CARACTERES_NO_PERMITIDOS = /[\p{Cc}\p{Cf}\p{Cs}\p{Me}\p{So}\p{Sk}<>]/u;

export function contieneCaracteresNoPermitidos(texto) {
  return CARACTERES_NO_PERMITIDOS.test(String(texto ?? ""));
}
