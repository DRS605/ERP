// Entidades bancarias del grupo: tipos de la API, países con su código en el IBAN y el formulario de la ficha.

/** Respuesta de GET /entidades-bancarias y /entidades-bancarias/{id}. */
export interface EntidadBancaria {
  id: string;
  pais: string;
  paisNombre: string;
  /** Código de la entidad en el IBAN (en España, las 4 cifras de las posiciones 5 a 8). */
  codigo: string | null;
  nombre: string;
  bic: string | null;
  telefono: string | null;
  email: string | null;
  web: string | null;
  notas: string | null;
  activa: boolean;
  /** Viene de la lista estándar: no cambia de país ni de código y no se elimina. */
  estandar: boolean;
  /** Estándar con el nombre o el BIC cambiados respecto de la lista. */
  cambiadaRespectoDeLaLista: boolean;
  nombreEstandar: string | null;
  bicEstandar: string | null;
  /** Cuentas de terceros del grupo en la entidad. */
  cuentas: number;
  creadoEn: string;
  actualizadoEn: string;
}

export interface FichaDeCuenta {
  rol: string;
  id: string;
  codigo: string | null;
  nombre: string;
  nombreComercial: string | null;
  activo: boolean;
}

export interface CuentaEnEntidad {
  cuentaId: string;
  sujetoId: string;
  sujeto: string;
  nif: string | null;
  iban: string;
  titular: string | null;
  predeterminadaCobros: boolean;
  predeterminadaPagos: boolean;
  activa: boolean;
  fichas: FichaDeCuenta[];
}

export interface CuentaPropiaEnEntidad {
  id: string;
  alias: string;
  iban: string;
  banco: string | null;
  activa: boolean;
}

/** Respuesta de GET /entidades-bancarias/{id}/uso. */
export interface UsoEntidadBancaria {
  terceros: CuentaEnEntidad[];
  propias: CuentaPropiaEnEntidad[];
}

/** Países cuyo código de entidad se lee del IBAN: dónde empieza, cuántos caracteres y si son letras. */
export interface PaisBancario {
  codigo: string;
  nombre: string;
  longitud: number;
  letras: boolean;
  /** Posiciones del IBAN (contando desde 1) en las que está el código. */
  posiciones: string;
}

const pais = (codigo: string, nombre: string, desde: number, longitud: number, letras = false): PaisBancario => ({
  codigo, nombre, longitud, letras, posiciones: `${desde + 1} a ${desde + longitud}`,
});

export const PAISES_BANCARIOS: PaisBancario[] = [
  pais("ES", "España", 4, 4),
  pais("PT", "Portugal", 4, 4),
  pais("FR", "Francia", 4, 5),
  pais("DE", "Alemania", 4, 8),
  pais("IT", "Italia", 5, 5),
  pais("NL", "Países Bajos", 4, 4, true),
  pais("BE", "Bélgica", 4, 3),
  pais("GB", "Reino Unido", 4, 4, true),
  pais("IE", "Irlanda", 4, 4, true),
  pais("AD", "Andorra", 4, 4),
  pais("AT", "Austria", 4, 5),
  pais("CH", "Suiza", 4, 5),
  pais("LU", "Luxemburgo", 4, 3),
  pais("MC", "Mónaco", 4, 5),
  pais("SM", "San Marino", 5, 5),
  pais("LI", "Liechtenstein", 4, 5),
];

export const paisBancario = (codigo: string) => PAISES_BANCARIOS.find((p) => p.codigo === codigo.trim().toUpperCase());

export const nombrePais = (codigo: string) => paisBancario(codigo)?.nombre ?? codigo.toUpperCase();

/** «4 cifras, posiciones 5 a 8 del IBAN»; vacío si el país no está en la tabla. */
export function formatoCodigo(codigo: string) {
  const p = paisBancario(codigo);
  if (!p) return "";
  return `${p.longitud} ${p.letras ? "letras" : "cifras"}, posiciones ${p.posiciones} del IBAN`;
}

export const LONGITUD_NOMBRE = 100;
export const LONGITUD_CODIGO = 11;
export const LONGITUD_TELEFONO = 30;
export const LONGITUD_EMAIL = 200;
export const LONGITUD_WEB = 200;
export const LONGITUD_NOTAS = 1000;

export interface FormularioEntidad {
  pais: string;
  codigo: string;
  nombre: string;
  bic: string;
  telefono: string;
  email: string;
  web: string;
  notas: string;
  activa: boolean;
}

export const formularioEntidadVacio = (): FormularioEntidad => ({
  pais: "ES", codigo: "", nombre: "", bic: "", telefono: "", email: "", web: "", notas: "", activa: true,
});

export const formularioEntidadDe = (e: EntidadBancaria): FormularioEntidad => ({
  pais: e.pais,
  codigo: e.codigo ?? "",
  nombre: e.nombre,
  bic: e.bic ?? "",
  telefono: e.telefono ?? "",
  email: e.email ?? "",
  web: e.web ?? "",
  notas: e.notas ?? "",
  activa: e.activa,
});

const sinEspacios = (v: string) => v.replace(/\s+/g, "").toUpperCase();

/**
 * Cuerpo de POST/PUT /entidades-bancarias; lanza un error con el motivo si algo no vale. Repite las reglas del
 * servidor que se pueden ver antes de enviar: el código con la longitud del país y el BIC de ese país.
 */
export function cuerpoEntidad(f: FormularioEntidad) {
  const paisCodigo = sinEspacios(f.pais) || "ES";
  if (!/^[A-Z]{2}$/.test(paisCodigo)) throw new Error("El país son las dos letras del principio del IBAN (ES, PT, FR…).");
  const nombre = f.nombre.trim();
  if (!nombre) throw new Error("La entidad necesita un nombre.");
  const codigo = sinEspacios(f.codigo);
  const p = paisBancario(paisCodigo);
  if (p) {
    if (!codigo) throw new Error(`Falta el código de la entidad: en ${p.nombre} son ${formatoCodigo(paisCodigo)}.`);
    const valido = p.letras ? new RegExp(`^[A-Z]{${p.longitud}}$`) : new RegExp(`^[0-9]{${p.longitud}}$`);
    if (!valido.test(codigo)) throw new Error(`En ${p.nombre} el código de la entidad son ${formatoCodigo(paisCodigo)}.`);
  } else if (codigo && !/^[A-Z0-9]{1,11}$/.test(codigo)) {
    throw new Error("El código de la entidad son letras y cifras, 11 como mucho.");
  }
  const bic = sinEspacios(f.bic);
  if (bic) {
    if (!/^[A-Z]{6}[A-Z0-9]{2}([A-Z0-9]{3})?$/.test(bic)) throw new Error("El BIC son 8 u 11 caracteres: banco (4 letras), país (2), plaza (2) y oficina (3).");
    if (bic.slice(4, 6) !== paisCodigo) throw new Error(`El BIC ${bic} es de ${nombrePais(bic.slice(4, 6))}, no de ${nombrePais(paisCodigo)}.`);
  }
  return {
    pais: paisCodigo,
    codigo: codigo || null,
    nombre,
    bic: bic || null,
    telefono: f.telefono.trim() || null,
    email: f.email.trim() || null,
    web: f.web.trim() || null,
    notas: f.notas.trim() || null,
    activa: f.activa,
  };
}

/** Ruta de la ficha de un rol de sujeto (cliente, proveedor, acreedor, agricultor). */
export function rutaDeFicha(rol: string, id: string) {
  const base = rol === "cliente" ? "/clientes" : rol === "acreedor" ? "/acreedores" : rol === "proveedor" ? "/proveedores" : rol === "agricultor" ? "/agricultores" : "";
  return base ? `${base}/${id}` : "";
}

export const nombreRol = (rol: string) =>
  ({ cliente: "Cliente", proveedor: "Proveedor", acreedor: "Acreedor", agricultor: "Agricultor" })[rol] ?? rol;

/** «12 cuentas de terceros y 1 de la empresa»; vacío si no hay ninguna. */
export function describirUso(terceros: number, propias: number) {
  const partes = [
    terceros ? `${terceros} ${terceros === 1 ? "cuenta de un tercero" : "cuentas de terceros"}` : "",
    propias ? `${propias} ${propias === 1 ? "cuenta de la empresa" : "cuentas de la empresa"}` : "",
  ].filter(Boolean);
  return partes.join(" y ");
}
