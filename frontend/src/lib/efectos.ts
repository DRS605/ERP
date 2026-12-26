// Los pagarés, los cheques y las letras: tipos de la API, nombres y cálculos.
import { hoyIso } from "./hoy";
import type { LineaCartera, SentidoCartera, TipoDocumentoTesoreria } from "./operaciones";
import { redondear } from "./redondeo";
import { sesion } from "./sesion";

export const RUTA_EFECTOS = "/tesoreria/efectos";

export type ClaseEfecto = "Pagare" | "Cheque" | "Letra";
export type EstadoEfecto = "EnCartera" | "EnRemesa" | "Liquidado" | "Devuelto" | "Renovado" | "Anulado";

export const gestionaEfectos = (sentido: SentidoCartera) => sesion.tienePermiso(sentido === "Pago" ? "pago.registrar" : "cobro.registrar");
export const consultaEfectos = (sentido: SentidoCartera) => gestionaEfectos(sentido) || sesion.tienePermiso("informe.leer");

export interface EfectoRelacionado { id: string; nombre: string; vencimiento: string; importe: number }
export interface PartidaEfecto { id: string; tipo: TipoDocumentoTesoreria; documentoId: string; numero: number; documento: string; descripcion: string; importe: number }
export interface OperacionDeEfecto { id: string; numero: string | null }

/** GET /tesoreria/efectos y /tesoreria/efectos/{id} */
export interface Efecto {
  id: string; sentido: SentidoCartera; clase: ClaseEfecto; registro: number; numero: string; /** «Pagaré nº 8200123». */ nombre: string; terceroId: string | null; tercero: string; importe: number; fecha: string;
  vencimiento: string; estado: EstadoEfecto; /** El estado escrito, o «Vencido». */ situacion: string; diasVencido: number; aLaOrden: boolean; cruzado: boolean; entidad: string | null; iban: string | null;
  cuentaBancariaId: string | null; cuenta: string | null; documentos: string;
  fechaEntrega: string | null; fechaLiquidacion: string | null; fechaDevolucion: string | null; motivoDevolucion: string | null; gastosDevolucion: number; motivoAnulacion: string | null; notas: string | null;
  creadoPor: string; creadoEn: string;
  // Solo en su ficha.
  partidas: PartidaEfecto[] | null; renueva: EfectoRelacionado[] | null; renovadoPor: EfectoRelacionado[] | null; operacion: OperacionDeEfecto | null; operacionDevolucion: OperacionDeEfecto | null;
  gastosRepercutidos: boolean; gastosPropuestos: number | null; ivaComisiones: number | null; entidadConFicha: boolean;
}
export interface Efectos { efectos: Efecto[]; enCartera: number; vencido: number; hayMas: boolean }

export const CLASES_EFECTO: { valor: ClaseEfecto; nombre: string }[] = [{ valor: "Pagare", nombre: "Pagaré" }, { valor: "Cheque", nombre: "Cheque" }, { valor: "Letra", nombre: "Letra de cambio" }];
/** «del pagaré nº 8200123», «de la letra nº 14». */
export const deEfecto = (e: Pick<Efecto, "clase" | "nombre">) => `${e.clase === "Letra" ? "de la" : "del"} ${e.nombre.charAt(0).toLowerCase()}${e.nombre.slice(1)}`;
export const nombreClase = (clase: ClaseEfecto) => CLASES_EFECTO.find((c) => c.valor === clase)?.nombre ?? clase;

export const colorEfecto = (e: Pick<Efecto, "estado" | "diasVencido">) =>
  e.estado === "Devuelto" ? "err" : e.estado === "EnRemesa" || (e.estado === "EnCartera" && e.diasVencido > 0) ? "warn" : e.estado === "Liquidado" ? "ok" : "";

export const ESTADOS_EFECTO = (sentido: SentidoCartera): { valor: EstadoEfecto; nombre: string }[] => [
  { valor: "EnCartera", nombre: sentido === "Pago" ? "Pendientes de cargo" : "En cartera" }, { valor: "Liquidado", nombre: sentido === "Pago" ? "Pagados" : "Cobrados" }, { valor: "Devuelto", nombre: "Devueltos" }, { valor: "Renovado", nombre: "Renovados" },
  { valor: "Anulado", nombre: "Anulados" },
];

export const seLiquida = (e: Efecto) => e.estado === "EnCartera";
export const seDevuelve = (e: Efecto) => e.estado === "EnCartera" || e.estado === "Liquidado";
export const seRenueva = (e: Efecto) => e.estado === "EnCartera" || e.estado === "Devuelto";

/** Por qué devuelve el banco un pagaré, un cheque o una letra. */
export const MOTIVOS_DEVOLUCION = ["Falta de fondos", "Cuenta cancelada", "Firma no conforme", "Orden de no pagar", "Defecto de forma", "Documento extraviado o robado", "Presentado fuera de plazo"];

/** Uno que se recibe o se emite. */
export interface EfectoEscrito { clave: number; clase: ClaseEfecto; numero: string; vencimiento: string; importe: string }
let ultima = 0;
export const efectoEscrito = (cambio: Partial<EfectoEscrito> = {}): EfectoEscrito => ({ clase: "Pagare", numero: "", vencimiento: "", importe: "", ...cambio, clave: (ultima += 1) });
export const sumaDe = (efectos: { importe: string | number }[]) => redondear(efectos.reduce((t, e) => t + (Number(e.importe) || 0), 0));

/** El siguiente de un talonario: «4400001» → «4400002». Vacío si no acaba en cifras. */
export function numeroSiguiente(numero: string): string {
  const cifras = /\d+$/.exec(numero.trim())?.[0];
  if (!cifras) return "";
  const siguiente = String(BigInt(cifras) + 1n);
  return numero.trim().slice(0, -cifras.length) + siguiente.padStart(cifras.length, "0");
}

/** Reparte un importe a partes iguales. Los céntimos que sobran van en el último. */
export function repartir(total: number, efectos: EfectoEscrito[]): EfectoEscrito[] {
  const parte = Math.floor(redondear(total * 100) / efectos.length) / 100;
  return efectos.map((e, i) => ({ ...e, importe: String(i < efectos.length - 1 ? parte : redondear(total - parte * (efectos.length - 1))) }));
}

/** Por qué no se pueden registrar. Undefined si se pueden. */
export function faltaEnEfectos(efectos: EfectoEscrito[], total: number): string | undefined {
  if (efectos.some((e) => !e.numero.trim())) return "Indica el número de cada documento.";
  if (efectos.some((e) => !e.vencimiento)) return "Indica el vencimiento de cada documento.";
  if (efectos.some((e) => !(Number(e.importe) > 0))) return "Indica el importe de cada documento.";
  return sumaDe(efectos) === total ? undefined : "La suma de los documentos debe ser igual al total de los vencimientos.";
}

export const cuerpoEfecto = (e: EfectoEscrito) => ({ clase: e.clase, numero: e.numero.trim(), vencimiento: e.vencimiento || null, importe: Number(e.importe) || 0 });

// Los vencimientos con los que se abre uno nuevo, al venir de la cartera.
let preparados: { sentido: SentidoCartera; lineas: LineaCartera[] } | null = null;
export const prepararEfecto = (sentido: SentidoCartera, lineas: LineaCartera[]) => { preparados = { sentido, lineas }; };
export const lineasPreparadas = (sentido: SentidoCartera) => (preparados?.sentido === sentido ? preparados.lineas : []);

export interface FiltrosEfectos { texto: string; estado: "" | EstadoEfecto; cuenta: string; desde: string; hasta: string }
export const filtrosEfectos = (): FiltrosEfectos => ({ texto: "", estado: "EnCartera", cuenta: "", desde: "", hasta: "" });

/** La fecha en la que se cobra o se carga si no se indica otra: su vencimiento, si ya ha pasado. */
export const fechaPropuesta = (e: { vencimiento: string }) => (e.vencimiento < hoyIso() ? e.vencimiento : hoyIso());
