import { importe } from "./format";

export type EstadoRemision = "NoRemitido" | "Pendiente" | "EnCurso" | "Aceptado" | "AceptadoConErrores" | "Rechazado";
export type EntornoAeat = "Pruebas" | "Produccion";
export type EstadoEnvio = "EnCurso" | "Correcto" | "ParcialmenteCorrecto" | "Incorrecto" | "SinRespuesta" | "Devuelto";

export interface CertificadoVerifactu {
  titular: string; nif: string | null; emisor: string; desde: string; hasta: string; deSello: boolean; cargadoEn: string; deOtro: boolean; caducado: boolean; porCaducar: boolean;
}

export interface SistemaVerifactu {
  fabricante: string; nif: string | null; nombre: string; codigo: string; version: string; instalacion: string; completo: boolean;
  direccion?: string | null; telefono?: string | null; correo?: string | null; web?: string | null; suscrita?: string | null; lugar?: string | null;
}

/** GET /verifactu */
export interface SituacionVerifactu {
  modalidad: string; entorno: EntornoAeat; certificado: CertificadoVerifactu | null; representanteNif: string | null; representanteNombre: string | null; responsableId: string | null;
  enProduccionDesde: string | null; finRemision: string | null; finProximo: string; registros: number; pendientes: number; primeroPendiente: string | null; rechazados: number; conErrores: number;
  ultimoEnvio: string | null; proximoEnvio: string | null; incidenciaDesde: string | null; incidencia: string | null; sistema: SistemaVerifactu;
}

/** GET /verifactu/aviso */
export interface AvisoVerifactu { pendientes: number; desde: string | null; incidencia: string | null; porCorregir: number; certificadoHasta: string | null }

export interface RegistroVerifactu {
  id: string; orden: number; clase: "Alta" | "Anulacion"; facturaId: string; numero: string; fecha: string; cliente: string; tipoFactura: string | null; cuota: number | null; importe: number | null;
  generadoEn: string; estado: EstadoRemision; entorno: EntornoAeat | null; correccion: boolean; codigoError: number | null; descripcionError: string | null; envioId: string | null;
  contestadoEn: string | null; intentos: number; ultimo: boolean; revisadoEn: string | null; revisadoPor: string | null; requiereAtencion: boolean;
}

export interface ParteDesglose {
  impuesto: string; claveRegimen: string; calificacion: string; base: number; tipo: number | null; cuota: number | null; tipoRecargo: number | null; cuotaRecargo: number | null;
}

export interface Declaracion { descripcion: string; destinatario: string | null; identificacion: string | null; noCensado: boolean; desglose: ParteDesglose[] }

/** GET /verifactu/registros/{id} */
export interface RegistroDetalle {
  registro: RegistroVerifactu; numeroAnterior: string | null; huellaAnterior: string | null; huella: string; huellaCorrecta: boolean; csv: string | null;
  declarado: Declaracion | null; actual: Declaracion | null; corregible: boolean;
}

export interface EnvioVerifactu {
  id: string; entorno: EntornoAeat; estado: EstadoEnvio; iniciadoEn: string; terminadoEn: string | null; registros: number; primerOrden: number; ultimoOrden: number; incidencia: boolean;
  aceptados: number; conErrores: number; rechazados: number; csv: string | null; presentadoEn: string | null; codigo: number | null; mensaje: string | null;
}

/** POST /verifactu/envios */
export interface ResultadoRemision {
  envioId: string | null; registros: number; aceptados: number; conErrores: number; rechazados: number; pendientes: number; proximo: string | null; motivo: string | null;
}

/** POST /verifactu/cadena */
export interface ComprobacionCadena { registros: number; incorrectos: number; fallos: { orden: number; numero: string; motivo: string }[] }

export interface OpcionClave { codigo: string; nombre: string }
/** GET /tipos-iva/claves */
export interface ClavesDeclaracion { regimenes: OpcionClave[]; regimenesIgic: OpcionClave[]; calificaciones: OpcionClave[] }

interface Nombre { nombre: string; clase: string }

const ESTADOS: Record<EstadoRemision, Nombre> = {
  NoRemitido: { nombre: "No remitido", clase: "" },
  Pendiente: { nombre: "Pendiente", clase: "info" },
  EnCurso: { nombre: "Enviando", clase: "info" },
  Aceptado: { nombre: "Aceptado", clase: "ok" },
  AceptadoConErrores: { nombre: "Aceptado con errores", clase: "warn" },
  Rechazado: { nombre: "Rechazado", clase: "err" },
};
export const estadoRemision = (estado: EstadoRemision): Nombre => ESTADOS[estado] ?? { nombre: estado, clase: "" };

const ENVIOS: Record<EstadoEnvio, Nombre> = {
  EnCurso: { nombre: "Enviando", clase: "info" },
  Correcto: { nombre: "Correcto", clase: "ok" },
  ParcialmenteCorrecto: { nombre: "Parcialmente correcto", clase: "warn" },
  Incorrecto: { nombre: "Rechazado", clase: "err" },
  SinRespuesta: { nombre: "Sin respuesta", clase: "warn" },
  Devuelto: { nombre: "Devuelto", clase: "err" },
};
export const estadoEnvio = (estado: EstadoEnvio): Nombre => ENVIOS[estado] ?? { nombre: estado, clase: "" };

export const nombreEntorno = (e: EntornoAeat | null | undefined): string => (e === "Produccion" ? "Producción" : e === "Pruebas" ? "Pruebas" : "");

const IMPUESTOS: Record<string, string> = { "01": "IVA", "02": "IPSI", "03": "IGIC" };
export const nombreImpuestoAeat = (codigo: string): string => IMPUESTOS[codigo] ?? codigo;

/** Clase de registro, como se nombra en las listas: «Alta», «Alta · subsanación», «Anulación». */
export const nombreRegistro = (r: Pick<RegistroVerifactu, "clase" | "correccion">): string =>
  (r.clase === "Alta" ? "Alta" : "Anulación") + (r.correccion ? (r.clase === "Alta" ? " · subsanación" : " · repetida") : "");

export const SITUACIONES_REGISTRO: { valor: string; nombre: string }[] = [
  { valor: "", nombre: "Todas las situaciones" },
  { valor: "PorCorregir", nombre: "Por corregir" },
  { valor: "Pendiente", nombre: "Pendientes" },
  { valor: "Aceptado", nombre: "Aceptados" },
  { valor: "AceptadoConErrores", nombre: "Aceptados con errores" },
  { valor: "Rechazado", nombre: "Rechazados" },
  { valor: "NoRemitido", nombre: "No remitidos" },
];

export const euros = (n: number | null | undefined): string => (n === null || n === undefined ? "" : importe(n, "€"));

/** «3 registros», «1 registro». */
export const cuantosRegistros = (n: number): string => `${n} ${n === 1 ? "registro" : "registros"}`;

/** Lo que propone la subsanación: las claves que tienen hoy los tipos de IVA, si el desglose es el mismo; si no, las declaradas. */
export function clavesPropuestas(declarado: Declaracion, actual: Declaracion | null): { claveRegimen: string; calificacion: string }[] {
  const mismas = actual?.desglose.length === declarado.desglose.length && declarado.desglose.every((d, i) => d.base === actual.desglose[i].base && (d.tipo ?? 0) === (actual.desglose[i].tipo ?? 0));
  return declarado.desglose.map((d, i) => { const o = mismas ? actual!.desglose[i] : d; return { claveRegimen: o.claveRegimen, calificacion: o.calificacion }; });
}

/** El mensaje tras remitir a petición. */
export function mensajeRemision(r: ResultadoRemision): { texto: string; clase: "ok" | "err" | "" } {
  if (!r.envioId) return { texto: r.motivo ?? "Sin registros pendientes.", clase: r.motivo ? "" : "ok" };
  if (r.motivo) return { texto: r.motivo, clase: "err" };
  const partes = [`${cuantosRegistros(r.registros)} ${r.registros === 1 ? "remitido" : "remitidos"}`, r.conErrores && `${r.conErrores} con errores`, r.rechazados && `${r.rechazados} ${r.rechazados === 1 ? "rechazado" : "rechazados"}`].filter(Boolean);
  return { texto: `${partes.join(", ")}.`, clase: r.rechazados || r.conErrores ? "err" : "ok" };
}

/** Un fichero en base 64, sin la cabecera «data:…». */
export function leerBase64(fichero: File): Promise<string> {
  return new Promise((resolver, rechazar) => {
    const lector = new FileReader();
    lector.onload = () => resolver(String(lector.result).replace(/^[^,]*,/, ""));
    lector.onerror = () => rechazar(new Error("No se pudo leer el fichero."));
    lector.readAsDataURL(fichero);
  });
}
