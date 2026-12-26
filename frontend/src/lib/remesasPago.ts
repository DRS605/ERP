// Las remesas de pagos a proveedores, por transferencia o por confirming: tipos de la API, situaciones y cálculos.
import { hoyIso, inicioDeMes } from "./hoy";
import type { TipoDocumentoTesoreria } from "./operaciones";
import { redondear } from "./redondeo";
import type { FacturaEntidad } from "./remesas";
import { sesion } from "./sesion";

export const RUTA_REMESAS_PAGO = "/tesoreria/remesas-pago";

export type FormatoRemesaPago = "Transferencia" | "Confirming";
export type SituacionRemesaPago = "PendienteAprobacion" | "Preparada" | "Presentada" | "PagadaEnParte" | "Pagada" | "Rechazada" | "Anulada";

export const gestionaPagos = () => sesion.tienePermiso("pago.registrar");
export const consultaRemesasPago = () => gestionaPagos() || sesion.tienePermiso("informe.leer");

/** Un vencimiento por pagar, o un abono por descontar en negativo (GET /tesoreria/remesas-pago/vencimientos). */
export interface VencimientoPagable {
  tipo: TipoDocumentoTesoreria; documentoId: string; numero: number; totalPlazos: number; referencia: string; registro: string | null; concepto: string | null; proveedorId: string | null; proveedorNombre: string;
  fechaDocumento: string; fechaVencimiento: string; importe: number; pendiente: number; formaPago: string | null; iban: string | null; titular: string | null; bancoPropioId: string | null; bancoPropio: string | null;
  admitido: boolean; motivo: string | null; bloqueado: boolean; remesaId: string | null; remesaNumero: number | null;
}

export interface LineaRemesaPago {
  id: string; tipoDocumento: TipoDocumentoTesoreria; documentoId: string; numeroVencimiento: number; totalVencimientos: number; referencia: string; descripcion: string; registro: string | null; proveedorId: string | null;
  proveedorNombre: string; fechaDocumento: string; fechaVencimiento: string; fechaCargo: string; importe: number;
  /** El identificador de la transferencia: los vencimientos de un proveedor pueden ir en una. */
  transferencia: string;
  iban: string | null; bic: string | null; titular: string | null; estado: "Incluida" | "Rechazada" | "Anulada"; movimientoId: string | null; fechaRechazo: string | null; codigoRechazo: string | null; motivoRechazo: string | null;
  gastosRechazo: number; operacionRechazoId: string | null; revisarCuenta: boolean; avisadoEn: string | null;
}
/** `liquido` es el cargo en la cuenta; en un rechazo, negativo: el banco abona. */
export interface LiquidacionRemesaPago { tipo: "Pago" | "Rechazo"; fecha: string; adeudos: number; nominal: number; comisiones: number; liquido: number; operacionId: string; operacion: string | null }
export interface RemesaPago {
  id: string; numero: number; formato: FormatoRemesaPago; estado: string; situacion: SituacionRemesaPago; nombreArchivo: string; creadoEn: string; creadoPor: string; fechaEjecucion: string; primerCargo: string | null;
  ultimoCargo: string | null; fechaPresentacion: string | null; fechaPago: string | null; anuladaEn: string | null; motivoAnulacion: string | null; cuentaBancariaId: string | null; cuenta: string | null; ibanCargo: string;
  vencimientos: number; transferencias: number; nominal: number; rechazado: number; total: number; porPagar: number; agrupada: boolean; cargoUnico: boolean; inmediata: boolean; notas: string | null;
  lineas: LineaRemesaPago[] | null; liquidaciones: LiquidacionRemesaPago[]; facturas: FacturaEntidad[]; ivaComisiones: number | null; entidadConFicha: boolean;
}
export interface PropuestaPago { fecha: string; vencimientos: number; transferencias: number; nominal: number; comisiones: number; iva: number }
/** Un rechazo del fichero del banco, con el pago al que corresponde. */
export interface RechazoLeido {
  remesaNumero: number | null; remesaId: string | null; lineaId: string | null; documento: string; proveedor: string; importe: number | null; codigo: string | null; motivo: string | null; revisarCuenta: boolean; problema: string | null;
}
export interface RechazosLeidos { fecha: string | null; rechazos: RechazoLeido[]; ivaComisiones: number | null; entidadConFicha: boolean }
export interface MotivoRechazo { codigo: string; nombre: string; revisarCuenta: boolean }
/** El aviso de una transferencia. `motivo`: por qué no se puede enviar. */
export interface AvisoDePago { transferencia: string; proveedor: string; documentos: number; importe: number; correos: string[]; avisadoEn: string | null; motivo: string | null }

export const SITUACIONES_PAGO: Record<SituacionRemesaPago, { nombre: string; clase: string }> = {
  PendienteAprobacion: { nombre: "Pendiente de aprobación", clase: "warn" },
  Preparada: { nombre: "Preparada", clase: "" },
  Presentada: { nombre: "Presentada", clase: "info" },
  PagadaEnParte: { nombre: "Pagada en parte", clase: "warn" },
  Pagada: { nombre: "Pagada", clase: "ok" },
  Rechazada: { nombre: "Rechazada", clase: "err" },
  Anulada: { nombre: "Anulada", clase: "" },
};
export const situacionRemesaPago = (s: SituacionRemesaPago) => SITUACIONES_PAGO[s] ?? { nombre: s, clase: "" };
export const nombreFormatoPago = (f: FormatoRemesaPago) => (f === "Confirming" ? "Confirming" : "Transferencia");
export const cuantasTransferencias = (n: number, formato: FormatoRemesaPago = "Transferencia") =>
  (formato === "Confirming" ? `${n} ${n === 1 ? "orden de pago" : "órdenes de pago"}` : `${n} ${n === 1 ? "transferencia" : "transferencias"}`);
/** El banco ya ha movido dinero: no se quitan pagos ni se anula. */
export const conMovimientosPago = (r: RemesaPago) => r.liquidaciones.length > 0;

// ------------------------------------------------------------------------------------------ Lista
export interface FiltrosRemesasPago { texto: string; cuenta: string; desde: string; hasta: string }
export const filtrosRemesasPago = (): FiltrosRemesasPago => ({ texto: "", cuenta: "", desde: inicioDeMes(hoyIso(), -3), hasta: "" });

// ------------------------------------------------------------------------------------------ Una nueva
/** Los vencimientos de la cartera con los que se abre una remesa nueva (`claveVencimiento`). */
let preparados: string[] = [];
export const prepararRemesaPago = (claves: string[]) => { preparados = claves; };
export const pagosPreparados = () => preparados;

export const sePuedePagar = (v: VencimientoPagable) => v.admitido && v.remesaNumero === null;

/** «Se paga por confirming (forma de pago «X»), no por transferencia.» → «Pago por confirming». */
export function motivoCortoPago(v: VencimientoPagable): string {
  if (v.remesaNumero !== null) return `En la remesa ${v.remesaNumero}`;
  if (v.bloqueado) return "Pagos bloqueados";
  const motivo = v.motivo ?? "";
  const m = /^se paga (por|con) ([^(:,]+?)(?: \(|:|,|\.|$)/i.exec(motivo);
  if (m) return `Pago ${m[1]} ${m[2]}`;
  return /^se paga desde/i.test(motivo) ? "Otra cuenta de cargo" : /^está en [A-Z]{3}/i.test(motivo) ? "Otra divisa" : /cuenta|IBAN/i.test(motivo) ? "Sin cuenta bancaria" : "No admitido";
}

/** Cuántas transferencias salen: con un abono o si se agrupan, una por proveedor; si no, una por vencimiento. */
export function transferenciasPrevistas(incluidos: VencimientoPagable[], agrupar: boolean): number {
  const proveedor = (v: VencimientoPagable) => v.proveedorId ?? v.proveedorNombre;
  const conAbono = new Set(incluidos.filter((v) => v.pendiente < 0).map(proveedor));
  const juntos = (v: VencimientoPagable) => agrupar || conAbono.has(proveedor(v));
  return new Set(incluidos.filter((v) => v.pendiente > 0 || juntos(v)).map((v) => (juntos(v) ? proveedor(v) : `${v.documentoId}:${v.numero}`))).size;
}

// ------------------------------------------------------------------------------------------ Rechazos
/** Una transferencia que rechaza el banco: con la `lineaId` de cualquiera de sus vencimientos se rechaza entera. */
export interface PorRechazar { lineaId: string; documento: string; proveedor: string; importe: number; codigo: string; motivo: string; gastos: string }

/** Las transferencias a las que pertenecen unos vencimientos. */
export function porRechazar(r: RemesaPago, marcadas: LineaRemesaPago[]): PorRechazar[] {
  return [...new Set(marcadas.map((l) => l.transferencia))].map((t) => {
    const suyas = (r.lineas ?? []).filter((l) => l.transferencia === t);
    return { lineaId: suyas[0].id, documento: suyas.map((l) => l.descripcion).join(", "), proveedor: suyas[0].proveedorNombre, importe: redondear(suyas.reduce((s, l) => s + l.importe, 0)), codigo: "", motivo: "", gastos: "" };
  });
}
