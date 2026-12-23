import type { KitDeLinea } from "../components/DescripcionLinea";
import type { ImporteCentro } from "./centrosCoste";
import { formatearIban } from "./iban";
import type { PlasticoDeLinea } from "./plastico";
import type { CondicionPortes } from "./tipos";

// ---------------------------------------------------------------------------- La lista

export type SituacionFactura = "PorCobrar" | "Vencida" | "Cobrada" | "Rectificada" | "Anulada";
export type TipoFactura = "Ordinaria" | "Rectificativa" | "Simplificada";

export interface FacturaEnLista {
  id: string;
  numeroCompleto: string;
  tipo: TipoFactura;
  fechaEmision: string;
  fechaOperacion: string;
  clienteId: string | null;
  clienteNombre: string;
  clienteNif: string | null;
  situacion: SituacionFactura;
  baseImponible: number;
  total: number;
  cobrado: number;
  pendiente: number;
  /** Cuándo vence lo primero que le falta por cobrar. */
  proximoVencimiento: string | null;
  formaPagoNombre: string | null;
  comercialNombre: string | null;
  referencia: string | null;
  enviadaEn: string | null;
  pedidos: string[];
  albaranes: string[];
  /** Los clientes que lo recibieron, si no es al que se factura. */
  entregadoA?: string[];
  /** Los que se facturaron sin pasar por un pedido ni por un albarán. */
  presupuestos?: string[];
}
export interface ListaFacturas {
  facturas: FacturaEnLista[];
  hayMas: boolean;
}

/** Cómo se llama una factura según lo que es. */
export const nombreTipoFactura = (tipo: string) => (tipo === "Rectificativa" ? "Rectificativa" : tipo === "Simplificada" ? "Ticket" : "Factura");

/** En qué está, con el color de su etiqueta. */
export function situacionFactura(f: { situacion: SituacionFactura; cobrado: number }): { nombre: string; clase: string } {
  switch (f.situacion) {
    case "Anulada": return { nombre: "Anulada", clase: "err" };
    case "Rectificada": return { nombre: "Rectificada", clase: "" };
    case "Cobrada": return { nombre: "Cobrada", clase: "ok" };
    case "Vencida": return { nombre: "Vencida", clase: "err" };
    default: return f.cobrado > 0 ? { nombre: "Cobrada en parte", clase: "info" } : { nombre: "Por cobrar", clase: "warn" };
  }
}

/** «PV-1, PV-2 y 3 más» */
export const unosCuantos = (numeros: string[] = []) => (numeros.length <= 3 ? numeros.join(", ") : `${numeros.slice(0, 2).join(", ")} y ${numeros.length - 2} más`);

export interface FiltrosFacturas {
  texto: string;
  situacion: string;
  tipo: string;
  comercialId: string;
  clienteId: string;
  desde: string;
  hasta: string;
}
export const SITUACIONES_FILTRO_FACTURA = [
  { valor: "PorCobrar", nombre: "Por cobrar" }, { valor: "Vencida", nombre: "Vencidas" }, { valor: "Cobrada", nombre: "Cobradas" },
  { valor: "sinEnviar", nombre: "Sin enviar al cliente" }, { valor: "Rectificada", nombre: "Rectificadas" }, { valor: "Anulada", nombre: "Anuladas" },
];
export const TIPOS_FILTRO_FACTURA = [{ valor: "Ordinaria", nombre: "Facturas" }, { valor: "Rectificativa", nombre: "Rectificativas" }, { valor: "Simplificada", nombre: "Tickets" }];

export const filtrosDeConsulta = (q: URLSearchParams): FiltrosFacturas => {
  const situacion = q.get("situacion") ?? "";
  return {
    texto: q.get("texto") ?? "", tipo: q.get("tipo") ?? "", comercialId: q.get("comercialId") ?? "", clienteId: q.get("clienteId") ?? "", desde: q.get("desde") ?? "", hasta: q.get("hasta") ?? "",
    situacion: SITUACIONES_FILTRO_FACTURA.some((s) => s.valor === situacion) ? situacion : "",
  };
};
/** Los filtros como los entiende la API. */
export const filtrosApi = ({ situacion, ...resto }: FiltrosFacturas) => ({ ...resto, ...(situacion === "sinEnviar" ? { sinEnviar: "true" } : { situacion }) });

// ---------------------------------------------------------------------------- La factura

export interface LineaFactura {
  productoId?: string | null;
  codigoIva: string;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  porcentajeDescuento: number;
  porcentajeIva: number;
  base: number;
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
  /** El cliente que lo recibió, si no es al que se factura. */
  entregadoAId?: string | null;
  entregadoANombre?: string | null;
  plastico?: PlasticoDeLinea[] | null;
  /** La línea del impuesto de los envases de plástico, que pone el servidor. */
  esImpuestoPlastico?: boolean;
  /** Con qué albarán se entregó, de qué pedido y con qué número lo pidió el cliente. */
  albaranId?: string | null;
  albaranNumero?: string | null;
  albaranFecha?: string | null;
  pedidoId?: string | null;
  pedidoNumero?: string | null;
  /** De qué presupuesto sale, si no pasó por un pedido ni por un albarán. */
  presupuestoId?: string | null;
  presupuestoNumero?: string | null;
  suReferencia?: string | null;
}

/** Lo que va a un mismo tipo de IVA o de IGIC. */
export interface ImpuestoFactura { porcentajeIva: number; base: number; cuotaIva: number; porcentajeRecargo: number; cuotaRecargo: number; esIgic: boolean }

export interface CuentaCobro {
  /** Null si es la de los datos de la empresa. */
  cuentaId: string | null;
  iban: string;
  banco: string | null;
}
export interface Vencimiento {
  numero: number;
  fecha: string;
  importe: number;
}
export interface Factura {
  id: string;
  numeroCompleto: string;
  tipo: TipoFactura;
  estado: string;
  fechaEmision: string;
  fechaOperacion: string;
  fechaDevengo?: string | null;
  fechaVencimiento: string;
  clienteId?: string | null;
  clienteNombre: string;
  /** Quién lo recibió, si todo es de un mismo cliente que no es al que se factura. */
  entregadoA?: string | null;
  clienteNif?: string | null;
  clienteCalle?: string;
  clienteCodigoPostal?: string;
  clientePoblacion?: string;
  clienteProvincia?: string;
  clientePais?: string;
  baseImponible: number;
  cuotaIva: number;
  porcentajeIrpf: number;
  retencionIrpf: number;
  recargoTotal: number;
  total: number;
  impuestos?: ImpuestoFactura[];
  lineas: LineaFactura[];
  referencia?: string | null;
  observaciones?: string | null;
  notasInternas?: string | null;
  comercialNombre?: string | null;
  actividadNegocioId?: string | null;
  almacenId?: string | null;
  almacenNombre?: string | null;
  direccionEnvio?: string | null;
  incoterm?: string | null;
  transportistaId?: string | null;
  transportistaNombre?: string | null;
  portes?: CondicionPortes;
  descuentoProntoPago?: number;
  formaPagoId?: string | null;
  formaPagoNombre?: string | null;
  cuentaCobro?: CuentaCobro | null;
  vencimientos?: Vencimiento[] | null;
  enviadaEn?: string | null;
  enviadaA?: string | null;
  creadaEn?: string | null;
  estadoEnvioAeat?: string | null;
  huella?: string | null;
  huellaAnterior?: string | null;
  fechaHoraGenRegistro?: string | null;
  huellaAnulacion?: string | null;
  fechaHoraAnulacion?: string | null;
  mencionFiscal?: string | null;
  mencionPlastico?: string | null;
  motivoRectificacion?: string | null;
  motivoAnulacion?: string | null;
  rectificaFacturaId?: string | null;
  rectificaNumero?: string | null;
  rectificaFecha?: string | null;
  centrosCoste?: ImporteCentro[] | null;
}

/** Cómo va su cobro (GET /facturas/{id}/cobro). */
export interface CobroFactura {
  total: number;
  cobrado: number;
  pendiente: number;
  situacion: SituacionFactura;
  vencimientos: { numero: number; fecha: string; importe: number; pendiente: number; vencido: boolean; remesaId: string | null; remesaNumero: number | null; remesaCobrada: boolean }[];
  cobros: { id: string; fecha: string; importe: number; metodo: string | null; remesaNumero: number | null }[];
}

/** Domicilio del destinatario en líneas (calle; CP población (provincia); país si no es España). */
export function domicilioDestinatario(f: Pick<Factura, "clienteCalle" | "clienteCodigoPostal" | "clientePoblacion" | "clienteProvincia" | "clientePais">): string[] {
  const lineas: string[] = [];
  if (f.clienteCalle?.trim()) lineas.push(f.clienteCalle.trim());
  let localidad = [f.clienteCodigoPostal, f.clientePoblacion].map((x) => x?.trim()).filter(Boolean).join(" ");
  const provincia = f.clienteProvincia?.trim();
  if (provincia && provincia.toLowerCase() !== (f.clientePoblacion ?? "").trim().toLowerCase()) {
    localidad = localidad ? `${localidad} (${provincia})` : provincia;
  }
  if (localidad) lineas.push(localidad);
  const pais = f.clientePais?.trim();
  if (pais && !["ES", "ESP", "ESPAÑA", "ESPANA"].includes(pais.toUpperCase())) lineas.push(pais.toUpperCase());
  return lineas;
}

/** Dos líneas salen del mismo albarán, del mismo pedido y del mismo presupuesto. */
export const mismoOrigen = (a: LineaFactura, b?: LineaFactura) => !!b && a.albaranId === b.albaranId && a.pedidoId === b.pedidoId && a.presupuestoId === b.presupuestoId && a.suReferencia === b.suReferencia;

export const textoCuenta = (c: { iban: string; banco?: string | null }) => [formatearIban(c.iban), c.banco].filter(Boolean).join(" · ");

// ---------------------------------------------------------------------------- Lo que se cambia

/** La cuenta de los datos de la empresa, que no está en Tesorería. */
export const CUENTA_DE_LA_EMPRESA = "empresa";

export interface PlazoEscrito {
  clave: string;
  fecha: string;
  importe: string;
  /** El que ya tenía, para decir cómo va y no dejar tocar lo que está en una remesa. */
  numero?: number;
}
export interface FormularioFactura {
  referencia: string;
  notasInternas: string;
  formaPagoId: string;
  /** Vacío: no se dice ninguna. */
  cuentaId: string;
  plazos: PlazoEscrito[];
}

let ultimo = 0;
export const plazoEscrito = (v: { fecha: string; importe: number; numero?: number }): PlazoEscrito => ({ clave: `v${++ultimo}`, fecha: v.fecha, importe: String(v.importe), numero: v.numero });

export const formularioDeFactura = (f: Factura): FormularioFactura => ({
  referencia: f.referencia ?? "", notasInternas: f.notasInternas ?? "", formaPagoId: f.formaPagoId ?? "",
  cuentaId: !f.cuentaCobro ? "" : f.cuentaCobro.cuentaId ?? CUENTA_DE_LA_EMPRESA,
  plazos: (f.vencimientos?.length ? [...f.vencimientos].sort((a, b) => a.fecha.localeCompare(b.fecha) || a.numero - b.numero) : [{ numero: 1, fecha: f.fechaVencimiento, importe: f.total }]).map(plazoEscrito),
});

/** Lo escrito, como lo entiende la API. */
export const cuerpoFactura = (f: FormularioFactura) => ({
  referencia: f.referencia.trim() || null,
  notasInternas: f.notasInternas.trim() || null,
  formaPagoId: f.formaPagoId || null,
  cuentaCobro: f.cuentaId ? { cuentaId: f.cuentaId === CUENTA_DE_LA_EMPRESA ? null : f.cuentaId } : null,
  vencimientos: f.plazos.map((p) => ({ fecha: p.fecha, importe: Number(p.importe) || 0 })),
});

/** Lo que los vencimientos se quedan cortos (o se pasan, en negativo) de lo que suma la factura. */
export const faltaPorRepartir = (plazos: PlazoEscrito[], total: number) => Math.round((total - plazos.reduce((t, p) => t + (Number(p.importe) || 0), 0)) * 100) / 100;
