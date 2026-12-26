// Las remesas de adeudos: tipos de la API, situaciones y cálculos de sus liquidaciones.
import { inicioDeMes, hoyIso } from "./hoy";
import type { TipoDocumentoTesoreria } from "./operaciones";
import { redondear } from "./redondeo";
import { sesion } from "./sesion";

export const RUTA_REMESAS = "/tesoreria/remesas";

export type SituacionRemesa = "Preparada" | "Presentada" | "Anticipada" | "CobradaEnParte" | "Cobrada" | "Devuelta" | "Anulada";
export type ModalidadRemesa = "Cobro" | "Descuento";
export type FormatoRemesa = "SepaXml" | "Cuaderno19";
export type TipoLiquidacion = "Anticipo" | "Cobro" | "Devolucion";

export const gestionaRemesas = () => sesion.tienePermiso("cobro.registrar");
export const consultaRemesas = () => gestionaRemesas() || sesion.tienePermiso("informe.leer");

/** Un vencimiento de cobro que se puede remesar, o que ya está en una remesa (GET /tesoreria/remesas/vencimientos). */
export interface VencimientoRemesable {
  tipo: TipoDocumentoTesoreria; documentoId: string; numero: number; totalPlazos: number; referencia: string; clienteId?: string | null; clienteNombre: string; fechaVencimiento: string; pendiente: number;
  domiciliable: boolean; motivo: string | null; remesaId: string | null; remesaNumero: number | null;
  /** El mandato con el que se domiciliaría, su esquema (CORE o B2B) y la secuencia del siguiente adeudo. */
  mandatoReferencia?: string | null; esquema?: string | null; secuencia?: string | null; iban?: string | null;
  /** La cuenta de la empresa por la que se le cobra, si está fijada en sus condiciones. */
  bancoPropioId?: string | null; bancoPropio?: string | null;
}

export interface LineaRemesa {
  id: string; tipoDocumento: TipoDocumentoTesoreria; documentoId: string; numeroVencimiento: number; totalVencimientos: number; referencia: string; descripcion: string; clienteId: string | null; clienteNombre: string;
  fechaVencimiento: string; fechaCargo: string; importe: number; identificadorAdeudo: string; estado: "Incluida" | "Devuelta" | "Anulada"; movimientoId: string | null; motivoDevolucion: string | null;
  mandatoReferencia: string | null; iban: string | null; secuencia: string | null; fechaDevolucion: string | null; codigoDevolucion: string | null; gastosDevolucion: number; operacionDevolucionId: string | null;
  gastosRepercutidos: boolean; revisarMandato: boolean; gastosPropuestos: number;
}
export interface LiquidacionRemesa { tipo: TipoLiquidacion; fecha: string; adeudos: number; nominal: number; intereses: number; comisiones: number; liquido: number; operacionId: string; operacion: string | null }
/** La factura de la entidad con sus comisiones. */
export interface FacturaEntidad { gastoId: string; numero: string; fecha: string; total: number; operacionId: string | null }
export interface Remesa {
  id: string; numero: number; formato: FormatoRemesa; esquema: string; secuencia: string; estado: "Generada" | "Cobrada" | "Anulada"; situacion: SituacionRemesa; modalidad: ModalidadRemesa; nombreArchivo: string;
  creadoEn: string; fechaPresentacion: string | null; fechaAnticipo: string | null; fechaCobro: string | null; fechaCargo: string | null; ultimoCargo: string | null;
  /** Los que no se han devuelto, y su importe. */
  numeroAdeudos: number; total: number; devueltos: number; devuelto: number; nominal: number; porCobrar: number; anuladaEn: string | null; motivoAnulacion: string | null;
  cuentaBancariaId: string | null; cuenta: string | null; ibanAbono: string | null; notas: string | null; lineas: LineaRemesa[] | null; liquidaciones: LiquidacionRemesa[]; facturas: FacturaEntidad[];
  /** El IVA pactado de las comisiones de la entidad. */
  ivaComisiones: number | null;
  /** La cuenta tiene la ficha de acreedor de su entidad. */
  entidadConFicha: boolean;
}
export interface PropuestaLiquidacion { tipo: TipoLiquidacion; fecha: string; adeudos: number; nominal: number; intereses: number; comisiones: number; iva: number; aviso: string | null }
/** Una devolución del fichero del banco, con el adeudo al que corresponde. */
export interface DevolucionLeida {
  remesaNumero: number | null; remesaId: string | null; lineaId: string | null; documento: string; cliente: string; importe: number | null; codigo: string | null; motivo: string | null; revisarMandato: boolean;
  gastosPropuestos: number; problema: string | null;
}
export interface DevolucionesLeidas { fecha: string | null; devoluciones: DevolucionLeida[]; ivaComisiones: number | null; entidadConFicha: boolean }
export interface MotivoDevolucion { codigo: string; nombre: string; revisarMandato: boolean }

export const SITUACIONES_REMESA: Record<SituacionRemesa, { nombre: string; clase: string }> = {
  Preparada: { nombre: "Preparada", clase: "" },
  Presentada: { nombre: "Presentada", clase: "info" },
  Anticipada: { nombre: "Anticipada", clase: "info" },
  CobradaEnParte: { nombre: "Cobrada en parte", clase: "warn" },
  Cobrada: { nombre: "Cobrada", clase: "ok" },
  Devuelta: { nombre: "Devuelta", clase: "err" },
  Anulada: { nombre: "Anulada", clase: "" },
};
export const situacionRemesa = (s: SituacionRemesa) => SITUACIONES_REMESA[s] ?? { nombre: s, clase: "" };
export const nombreModalidad = (m: ModalidadRemesa) => (m === "Descuento" ? "Al descuento" : "Al cobro");
export const nombreFormato = (r: { formato: FormatoRemesa; esquema: string }) => (r.formato === "SepaXml" ? `SEPA ${r.esquema}` : "Cuaderno 19");
const LIQUIDACIONES: Record<TipoLiquidacion, string> = { Anticipo: "Anticipo", Cobro: "Cobro", Devolucion: "Devolución" };
export const nombreLiquidacion = (t: TipoLiquidacion) => LIQUIDACIONES[t] ?? t;

/** El banco ya ha movido dinero: ni se quitan adeudos ni se cambia la modalidad. */
export const conMovimientos = (r: Remesa) => r.liquidaciones.length > 0;
export const viva = (r: Remesa) => r.situacion !== "Anulada";

// ------------------------------------------------------------------------------------------ Lista
export interface FiltrosRemesas { texto: string; cuenta: string; desde: string; hasta: string }
/** Los tres últimos meses, que son los que tienen adeudos vivos. */
export const filtrosRemesas = (): FiltrosRemesas => ({ texto: "", cuenta: "", desde: inicioDeMes(hoyIso(), -3), hasta: "" });

// ------------------------------------------------------------------------------------------ Una nueva
export const claveVencimiento = (v: { tipo: string; documentoId: string; numero: number }) => `${v.tipo}:${v.documentoId}:${v.numero}`;
/** Los vencimientos de la cartera con los que se abre una remesa nueva. */
let preparados: string[] = [];
export const prepararRemesa = (claves: string[]) => { preparados = claves; };
export const vencimientosPreparados = () => preparados;
/** En una remesa SEPA de un esquema concreto solo entran los adeudos con mandato de ese esquema. */
export const delEsquema = (v: VencimientoRemesable, esquema: string) => esquema === "" || !v.esquema || v.esquema === esquema;
export const sePuedeRemesar = (v: VencimientoRemesable, esquema: string) => v.domiciliable && v.remesaNumero === null && delEsquema(v, esquema);

/** «se cobra por transferencia (forma de pago «X»), no con recibo domiciliado.» → «Cobro por transferencia». */
export function motivoCorto(motivo: string | null): string {
  const m = /^se cobra por ([^(]+?) \(/.exec(motivo ?? "");
  return m ? `Cobro por ${m[1]}` : "Sin domiciliación";
}

// ------------------------------------------------------------------------------------------ Liquidaciones
/** El IVA incluido en un importe. */
export const ivaIncluido = (total: number, porcentaje: number | null) => (porcentaje ? redondear(total - total / (1 + porcentaje / 100)) : 0);

/** Un adeudo que se va a devolver. */
export interface PorDevolver { lineaId: string; documento: string; cliente: string; importe: number; codigo: string; motivo: string; gastos: string }
export const porDevolver = (l: LineaRemesa): PorDevolver => ({
  lineaId: l.id, documento: l.descripcion, cliente: l.clienteNombre, importe: l.importe, codigo: "", motivo: "", gastos: l.gastosPropuestos ? String(l.gastosPropuestos) : "",
});
