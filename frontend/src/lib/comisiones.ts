// Liquidaciones de comisiones tal como las devuelve la API (/comisiones) y la lógica de pantalla que no depende de
// React: periodos habituales, validación del formulario de liquidar y descarga del impreso.
import { api } from "./cliente";

/** Cuándo gana el comercial su comisión (enum DevengoComision de la API). */
export type Devengo = "AlFacturar" | "AlCobrar";

export const DEVENGOS: { valor: Devengo; nombre: string; ayuda: string }[] = [
  { valor: "AlFacturar", nombre: "Al facturar", ayuda: "Se le liquidan las facturas emitidas en el periodo, con toda su comisión." },
  { valor: "AlCobrar", nombre: "Al cobrar", ayuda: "Se le liquida lo cobrado de cada factura hasta el final del periodo, en proporción." },
];

/** Una factura en lo pendiente o en una liquidación. */
export interface LineaLiquidacion {
  facturaId: string;
  factura: string;
  fecha: string;
  cliente: string | null;
  baseVenta: number;
  comision: number;
  /** Parte ganada: 100 al facturar; al cobrar, lo cobrado. */
  porcentajeDevengado: number;
  yaLiquidado: number;
  /** Lo que liquida (negativo si descuenta: factura anulada o rectificada después de liquidarse). */
  importe: number;
}

/** Lo pendiente de liquidar a un comercial en un periodo (GET /comisiones/pendiente). */
export interface PendienteComisiones {
  comercialId: string;
  comercial: string;
  codigo: string | null;
  tipo: "Vendedor" | "Agente";
  devengo: Devengo;
  comisionPorcentaje: number;
  activo: boolean;
  /** Es un agente con ficha de acreedor: se le puede registrar su factura de comisiones. */
  facturaAgente: boolean;
  desde: string;
  hasta: string;
  numFacturas: number;
  baseVenta: number;
  importe: number;
  lineas: LineaLiquidacion[];
}

export interface ResumenPendiente {
  desde: string;
  hasta: string;
  importe: number;
  comerciales: PendienteComisiones[];
}

/** Factura de comisiones del agente: un gasto a su ficha de acreedor. */
export interface FacturaAgente {
  gastoId: string;
  numero: string | null;
  fecha: string;
  baseImponible: number;
  codigoIva: string;
  cuotaIva: number;
  porcentajeIrpf: number;
  retencionIrpf: number;
  total: number;
  estado: string;
}

export interface LiquidacionComisiones {
  id: string;
  numero: string;
  comercialId: string;
  comercial: string;
  comercialCodigo: string | null;
  agente: boolean;
  devengo: Devengo;
  fecha: string;
  desde: string;
  hasta: string;
  estado: "Emitida" | "Anulada";
  numFacturas: number;
  baseVenta: number;
  importe: number;
  gastoId: string | null;
  numeroFacturaAgente: string | null;
  observaciones: string | null;
  motivoAnulacion: string | null;
  anuladaEn: string | null;
  lineas: LineaLiquidacion[];
  facturaAgente: FacturaAgente | null;
}

export interface Periodo {
  desde: string;
  hasta: string;
}

export type ClavePeriodo = "mes" | "trimestre" | "anio";

export const PERIODOS: { clave: ClavePeriodo; nombre: string }[] = [
  { clave: "mes", nombre: "Mes anterior" },
  { clave: "trimestre", nombre: "Trimestre anterior" },
  { clave: "anio", nombre: "Este año" },
];

const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;

/** El periodo que se suele liquidar: el mes o el trimestre ya cerrados, o lo que va de año. */
export function periodo(clave: ClavePeriodo, hoy: Date = new Date()): Periodo {
  const y = hoy.getFullYear();
  const m = hoy.getMonth();
  if (clave === "anio") return { desde: `${y}-01-01`, hasta: `${y}-12-31` };
  if (clave === "mes") return { desde: iso(new Date(y, m - 1, 1)), hasta: iso(new Date(y, m, 0)) };
  const inicioTrimestre = Math.floor(m / 3) * 3;
  return { desde: iso(new Date(y, inicioTrimestre - 3, 1)), hasta: iso(new Date(y, inicioTrimestre, 0)) };
}

/** Qué periodo habitual es (para marcar su botón), o null si es otro. */
export function clavePeriodo(p: Periodo, hoy: Date = new Date()): ClavePeriodo | null {
  return PERIODOS.find((x) => {
    const q = periodo(x.clave, hoy);
    return q.desde === p.desde && q.hasta === p.hasta;
  })?.clave ?? null;
}

export const hoyIso = (hoy: Date = new Date()) => iso(hoy);

export interface FormularioLiquidar {
  fecha: string;
  observaciones: string;
  registrarFactura: boolean;
  numeroFactura: string;
  fechaFactura: string;
}

/** Cuerpo de POST /comisiones/liquidaciones; lanza Error con el motivo si algo no vale. */
export function cuerpoLiquidar(comercialId: string, p: Periodo, f: FormularioLiquidar) {
  if (!p.desde || !p.hasta) throw new Error("Indica el periodo que se liquida.");
  if (p.hasta < p.desde) throw new Error("El periodo está al revés: «hasta» es anterior a «desde».");
  if (f.fecha && f.fecha < p.desde) throw new Error("La liquidación no puede tener fecha anterior al periodo que liquida.");
  if (f.observaciones.length > 500) throw new Error("Las observaciones no pueden pasar de 500 caracteres.");
  if (f.registrarFactura && f.numeroFactura.trim().length > 60) throw new Error("El número de la factura del agente es demasiado largo.");
  return {
    comercialId,
    desde: p.desde,
    hasta: p.hasta,
    fecha: f.fecha || null,
    observaciones: f.observaciones.trim() || null,
    registrarFacturaAgente: f.registrarFactura,
    numeroFacturaAgente: f.registrarFactura ? f.numeroFactura.trim() || null : null,
    fechaFacturaAgente: f.registrarFactura ? f.fechaFactura || null : null,
  };
}

/** Descarga el impreso de la liquidación. */
export async function descargarLiquidacion(l: Pick<LiquidacionComisiones, "id" | "numero">) {
  const blob = await api.archivo(`/comisiones/liquidaciones/${l.id}/pdf`);
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = `liquidacion-comisiones-${l.numero}.pdf`;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
