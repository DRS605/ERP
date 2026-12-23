/** IBAN sin espacios, guiones ni puntos y en mayúsculas (como lo guarda el servidor). */
export const normalizarIban = (v: string) => v.replace(/[\s.-]/g, "").toUpperCase().replace(/^IBAN(?=[A-Z])/, "");
/** IBAN en grupos de cuatro. */
export const formatearIban = (v: string) => normalizarIban(v).replace(/(.{4})(?=.)/g, "$1 ");
