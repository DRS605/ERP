import type { KitDeLinea } from "../components/DescripcionLinea";
import type { TicketCanjeado } from "./canje";
import type { CalculoCargo, CargoDeLinea } from "./cargosVenta";
import type { ImporteCentro } from "./centrosCoste";
import { formatearIban } from "./iban";
import { dineroEn, type ConMoneda } from "./moneda";
import type { EfectoDeVencimiento } from "./operaciones";
import { nombreDePais } from "./paises";
import type { PlasticoDeLinea } from "./plastico";
import type { CondicionPortes } from "./tipos";
import type { EstadoRemision } from "./verifactu";

// ---------------------------------------------------------------------------- La lista

export type SituacionFactura = "PorCobrar" | "Vencida" | "Cobrada" | "AFavor" | "Rectificada" | "Anulada" | "EnTickets";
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
  /** En euros, como lo cobrado y lo que falta. */
  baseImponible: number;
  total: number;
  /** Lo que se le factura en su moneda, si no son euros. */
  divisa?: string;
  totalDivisa?: number | null;
  cobrado: number;
  /** En negativo, lo que el cliente tiene a favor. */
  pendiente: number;
  /** Lo que falta en su moneda, si no son euros. */
  pendienteDivisa?: number | null;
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
  /** Las rectificativas que la corrigen. */
  corregidaPor?: string[];
  /** Las que corrige, si es una rectificativa. */
  corrige?: string[];
  /** Las rectificativas con las que se ha recuperado su IVA porque el cliente no la paga. */
  ivaRecuperadoCon?: string[];
  /** Las que lo han vuelto a repercutir después. */
  ivaRepercutidoCon?: string[];
  /** En una de esas, si lo recupera o lo vuelve a repercutir. */
  recuperaIva?: boolean | null;
  /** Los tickets a cambio de los que se hizo. */
  tickets?: string[];
  /** De un ticket, la factura por la que se cambió. */
  canjeadaEn?: string | null;
  /** En qué punto está su último registro de facturación. Null si no se remite a la AEAT. */
  registro?: { estado: EstadoRemision; clase: "Alta" | "Anulacion"; requiereAtencion: boolean } | null;
}
export interface ListaFacturas {
  facturas: FacturaEnLista[];
  hayMas: boolean;
}

/** Cómo se llama una factura según lo que es. */
export const nombreTipoFactura = (tipo: string) => (tipo === "Rectificativa" ? "Rectificativa" : tipo === "Simplificada" ? "Ticket" : "Factura");

/** En qué está, con el color de su etiqueta. */
export function situacionFactura(f: { situacion: SituacionFactura; cobrado: number; recuperaIva?: boolean | null }): { nombre: string; clase: string } {
  // No es dinero que se cobre: lo que se debe sigue en la factura.
  if (f.recuperaIva && f.situacion === "Cobrada") return { nombre: "Recupera el IVA", clase: "ok" };
  switch (f.situacion) {
    case "Anulada": return { nombre: "Anulada", clase: "err" };
    case "Rectificada": return { nombre: "Rectificada", clase: "" };
    case "EnTickets": return { nombre: "En sus tickets", clase: "" };
    case "Cobrada": return { nombre: "Cobrada", clase: "ok" };
    case "AFavor": return { nombre: "A favor del cliente", clase: "info" };
    case "Vencida": return { nombre: "Vencida", clase: "err" };
    default: return f.cobrado > 0 ? { nombre: "Cobrada en parte", clase: "info" } : { nombre: "Pendiente de cobro", clase: "warn" };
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
  { valor: "PorCobrar", nombre: "Pendiente de cobro" }, { valor: "Vencida", nombre: "Vencidas" }, { valor: "Cobrada", nombre: "Cobradas" }, { valor: "AFavor", nombre: "A favor del cliente" },
  { valor: "sinEnviar", nombre: "Sin enviar al cliente" }, { valor: "EnTickets", nombre: "En canje de tickets" }, { valor: "Rectificada", nombre: "Rectificadas" }, { valor: "Anulada", nombre: "Anuladas" },
];
/** Lo que no vuelve a sumar: vale lo que ha ocupado su lugar, o los tickets a cambio de los que se hizo. */
export const noCuenta = (f: Pick<FacturaEnLista, "situacion">) => f.situacion === "Anulada" || f.situacion === "Rectificada" || f.situacion === "EnTickets";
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
  id?: string;
  productoId?: string | null;
  codigoIva: string;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  porcentajeDescuento: number;
  porcentajeIva: number;
  base: number;
  /** En la moneda de la factura, si no son euros. */
  precioDivisa?: number | null;
  baseDivisa?: number | null;
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
  /** Los cargos y abonos que lleva dentro de su precio o que solo son coste. */
  cargos?: CargoDeLinea[];
  /** Si es la línea de un cargo o abono, lo que tiene de puertas adentro: su cuenta, a quién se le paga y si cuenta para la comisión. */
  cuentaContable?: string | null;
  acreedorId?: string | null;
  acreedorNombre?: string | null;
  sinComision?: boolean;
  /** Cómo se calculó, si es la de un concepto adicional. */
  calculoCargo?: CalculoCargo | null;
  /** Si es un concepto adicional de una sola línea, cuál es la suya: va delante. */
  cargoDeLineaId?: string | null;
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
  /** En una rectificativa de varias facturas, la que corrige. */
  rectificaNumero?: string | null;
  /** En una factura a cambio de varios tickets, el suyo. */
  ticket?: TicketCanjeado | null;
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
  /** En la moneda de la factura, si no son euros. */
  importeDivisa?: number | null;
}
/** Lo que suma una factura en una moneda. */
export interface ImportesFactura { base: number; iva: number; recargo: number; retencion: number; suplidos?: number; total: number }
/** Lo que se ha pagado por cuenta del cliente y se le pide en la factura, sin IVA. */
export interface SuplidoFactura {
  id: string;
  concepto: string;
  justificante?: string | null;
  importe: number;
  /** En la moneda de la factura, si no son euros. */
  importeDivisa?: number | null;
  cuentaContable?: string | null;
  acreedorId?: string | null;
  acreedorNombre?: string | null;
}
/** Sus importes son en euros, en los que se declara; los de su moneda, si es otra, van aparte. */
export interface Factura extends ConMoneda {
  id: string;
  /** Hecha a cambio de tickets: la venta, su IVA y sus cobros siguen siendo los de ellos. */
  esCanje?: boolean;
  canjeados?: TicketCanjeado[];
  /** De un ticket, o de una rectificativa que lo corrige, la factura en la que está. */
  canjeadaEnId?: string | null;
  canjeadaEnNumero?: string | null;
  /** La devolución que abona, si es su rectificativa. */
  devolucionVentaId?: string | null;
  devolucionVentaNumero?: string | null;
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
  enDivisa?: ImportesFactura | null;
  impuestosDivisa?: ImpuestoFactura[] | null;
  lineas: LineaFactura[];
  /** Están en el total, pero no en la base. */
  suplidos?: SuplidoFactura[];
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
  /** Su registro se generó para el servicio de pruebas de la AEAT. */
  registroDePruebas?: boolean;
  huella?: string | null;
  huellaAnterior?: string | null;
  fechaHoraGenRegistro?: string | null;
  huellaAnulacion?: string | null;
  fechaHoraAnulacion?: string | null;
  mencionFiscal?: string | null;
  /** En el que se emitió. Null = en español. */
  idioma?: string | null;
  /** El periodo que se factura, si se ha dicho. */
  periodoDesde?: string | null;
  periodoHasta?: string | null;
  /** La factura periódica de la que ha salido. */
  facturaRecurrenteId?: string | null;
  mencionPlastico?: string | null;
  motivoRectificacion?: string | null;
  rectificacion?: Rectificacion | null;
  /** Las rectificativas que la corrigen a ella. */
  correcciones?: CorreccionFactura[];
  /** Si es una rectificativa que quita mercancía, si volvió al almacén. */
  vuelveMercancia?: boolean | null;
  motivoAnulacion?: string | null;
  rectificaFacturaId?: string | null;
  rectificaNumero?: string | null;
  rectificaFecha?: string | null;
  centrosCoste?: ImporteCentro[] | null;
}

/** Por qué se rectifica una factura. */
export type CausaRectificacion = "Concurso" | "Impago" | "DevolucionMercancia" | "DevolucionEnvases" | "DescuentoPosterior" | "CambioDePrecio" | "OperacionSinEfecto" | "ErrorIva" | "ErrorDatosCliente" | "ErrorImporte" | "Otra";
/** La clave con la que se declara a Hacienda. */
export type TipoRectificativa = "R1" | "R2" | "R3" | "R4" | "R5";
/** Las causas, con lo que las distingue: las que cambian lo que vale la venta (artículo 80 de la Ley del IVA) o el impuesto van con la clave R1; las demás, con la R4. */
export const CAUSAS_RECTIFICACION: { valor: CausaRectificacion; nombre: string; tipo: TipoRectificativa }[] = [
  { valor: "ErrorImporte", nombre: "Cantidad, precio o descuento equivocados", tipo: "R4" },
  { valor: "ErrorIva", nombre: "Tipo o régimen de IVA mal aplicado", tipo: "R1" },
  { valor: "ErrorDatosCliente", nombre: "Datos del cliente equivocados", tipo: "R4" },
  { valor: "DevolucionMercancia", nombre: "Devolución de mercancía", tipo: "R1" },
  { valor: "DevolucionEnvases", nombre: "Devolución de envases", tipo: "R1" },
  { valor: "DescuentoPosterior", nombre: "Descuento posterior a la venta", tipo: "R1" },
  { valor: "CambioDePrecio", nombre: "Modificación del precio posterior a la venta", tipo: "R1" },
  { valor: "OperacionSinEfecto", nombre: "La venta queda sin efecto", tipo: "R1" },
  { valor: "Otra", nombre: "Otra causa", tipo: "R4" },
];
const DE_TICKET = [{ valor: "R5" as const, nombre: "R5 · Corrige una factura simplificada" }];
const DE_FACTURA = [{ valor: "R1" as const, nombre: "R1 · Error de derecho o modificación del valor de la venta" }, { valor: "R4" as const, nombre: "R4 · Las demás" }];
/** Las claves que se pueden elegir al corregir una factura. Un ticket, y lo que lo corrige, siempre con la suya. */
export const tiposRectificativa = (deTicket: boolean): { valor: TipoRectificativa; nombre: string }[] => (deTicket ? DE_TICKET : DE_FACTURA);
/** Con la factura entera otra vez, que ocupa el lugar de la original, o solo con lo que cambia. */
export type MetodoRectificacion = "Sustitucion" | "Diferencias";
/** Una rectificativa que corrige a una factura, y en cuánto, en la moneda de la factura. Sin importe si la sustituye entera. */
export interface CorreccionFactura { id: string; numero: string; fecha: string; metodo: MetodoRectificacion; cambia: ImportesFactura | null; /** No corrige la venta: recupera su IVA, o lo vuelve a repercutir. */ deImpago?: boolean; /** Si corrige a un ticket, la factura en la que se le ha dicho al cliente que lo cambió por una. */ facturaId?: string | null; facturaNumero?: string | null }
/** Lo que una rectificativa corrige y en cuánto. */
export interface Rectificacion {
  tipo: TipoRectificativa;
  causa?: CausaRectificacion | null;
  causaNombre?: string | null;
  metodo: MetodoRectificacion;
  /** Con lo que le cambia a cada una, si solo lleva lo que cambia. */
  facturas: { id: string; numero: string; fecha: string; clienteNombre: string; clienteNif?: string | null; cambia?: ImportesFactura | null; cambiaEnDivisa?: ImportesFactura | null }[];
  /** Lo que se rectifica: la diferencia con lo que había. */
  importe: ImportesFactura;
  importeDivisa?: ImportesFactura | null;
  /** Recupera el IVA de lo que el cliente no ha pagado, o lo vuelve a repercutir. */
  deImpago?: boolean;
  /** La que lo recuperó, si lo vuelve a repercutir. */
  vuelveARepercutirId?: string | null;
  comunicacionAeat?: { fecha: string; justificante: string | null } | null;
}

/** La causa y su explicación, o lo que haya de las dos. */
export const motivoRectificacion = (f: Pick<Factura, "motivoRectificacion" | "rectificacion">) =>
  [f.rectificacion?.causa !== "Otra" && f.rectificacion?.causaNombre, f.motivoRectificacion].filter(Boolean).join(". ");

/** La factura con los importes en la moneda en la que la paga el cliente. */
export const enSuMoneda = (f: Factura): Factura => (!f.enDivisa ? f : {
  ...f, baseImponible: f.enDivisa.base, cuotaIva: f.enDivisa.iva, recargoTotal: f.enDivisa.recargo, retencionIrpf: f.enDivisa.retencion, total: f.enDivisa.total, impuestos: f.impuestosDivisa ?? undefined,
  lineas: f.lineas.map((l) => ({ ...l, precioUnitario: l.precioDivisa ?? l.precioUnitario, base: l.baseDivisa ?? l.base })),
  suplidos: f.suplidos?.map((s) => ({ ...s, importe: s.importeDivisa ?? s.importe })),
  vencimientos: f.vencimientos?.map((v) => ({ ...v, importe: v.importeDivisa ?? v.importe })),
  rectificacion: f.rectificacion && {
    ...f.rectificacion, importe: f.rectificacion.importeDivisa ?? f.rectificacion.importe, facturas: f.rectificacion.facturas.map((x) => ({ ...x, cambia: x.cambiaEnDivisa ?? x.cambia })),
  },
});
/** Lo que suma, en su moneda: «1.210,00 USD». */
export const loQueSuma = (f: { total: number; divisa?: string; enDivisa?: { total: number } | null }) => dineroEn(f.divisa).dinero(f.enDivisa?.total ?? f.total);

/** Cómo va su cobro (GET /facturas/{id}/cobro). */
export interface CobroFactura {
  total: number;
  cobrado: number;
  /** En negativo, lo que el cliente tiene a favor. */
  pendiente: number;
  situacion: SituacionFactura;
  vencimientos: { numero: number; fecha: string; importe: number; pendiente: number; pendienteDivisa?: number | null; vencido: boolean; remesaId: string | null; remesaNumero: number | null; remesaCobrada: boolean; efectos?: EfectoDeVencimiento[] }[];
  cobros: { id: string; /** El cobro en el que se registró. */ operacionId?: string | null; operacion?: string | null; fecha: string; importe: number; metodo: string | null; remesaNumero: number | null; remesaId?: string | null; importeDivisa?: number | null; diferenciaCambio?: number; compensadaCon?: { id: string; numeroCompleto: string } | null }[];
  /** Lo que falta en la moneda de la factura, si no es el euro. */
  pendienteDivisa?: number | null;
  /** Lo ganado o perdido con el cambio en sus cobros. */
  diferenciaCambio?: number;
  /** De una factura a cambio de tickets, cómo va el cobro de cada uno. */
  tickets?: { id: string; numero: string; total: number; cobrado: number; pendiente: number }[];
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
  if (pais && !["ES", "ESP", "ESPAÑA", "ESPANA"].includes(pais.toUpperCase())) lineas.push(nombreDePais(pais));
  return lineas;
}

/** Dos líneas salen del mismo albarán, del mismo pedido, del mismo presupuesto y del mismo ticket. */
export const mismoOrigen = (a: LineaFactura, b?: LineaFactura) => !!b && a.ticket?.id === b.ticket?.id && a.albaranId === b.albaranId && a.pedidoId === b.pedidoId && a.presupuestoId === b.presupuestoId && a.suReferencia === b.suReferencia;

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
