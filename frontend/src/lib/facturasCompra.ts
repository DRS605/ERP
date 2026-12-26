// Facturas de compra: las de proveedores y acreedores y los documentos que la empresa expide en su lugar. Sus datos, en qué están, los filtros de la lista, y la cabecera y las líneas que se escriben.
import type { RepartoCargo } from "./cargosVenta";
import { claveConcepto, paraLiquidar, type ConceptoDeAcreedor, type ConceptoLiquidado } from "./conceptosAcreedor";
import type { DocumentoDeDevolucion } from "./devolucionesCompra";
import type { DocumentoExpedido } from "./documentosCompra";
import { plazoEscrito, type PlazoEscrito } from "./facturas";
import { hoyIso } from "./hoy";
import type { DatosDua, DuaDeFactura, FacturaQueLiquida } from "./importaciones";
import { cuerpoMoneda, esEuro, monedaEscrita, type ConMoneda } from "./moneda";
import { conArticulo, importeEscrito, leerDescuento, lineaVacia, precioTexto, textoDescuento, type LineaEscrita, type ProductoCompra } from "./pedidosCompra";
import { redondear } from "./redondeo";
import { cuerpoRectificacion, enNegativo, faltaEnRectificacion, rectificacionEscrita, type RectificacionCompra, type RectificacionEscrita, type RectificativaDeFactura } from "./rectificativasCompra";

export type SituacionFacturaCompra = "PendienteAprobacion" | "PorPagar" | "Vencida" | "Pagada" | "AFavor" | "Anulada";
export const SITUACIONES_FACTURA_COMPRA: Record<SituacionFacturaCompra, { nombre: string; clase: string }> = {
  PendienteAprobacion: { nombre: "Pendiente de aprobación", clase: "warn" },
  PorPagar: { nombre: "Por pagar", clase: "warn" },
  Vencida: { nombre: "Vencida", clase: "err" },
  Pagada: { nombre: "Pagada", clase: "ok" },
  AFavor: { nombre: "A favor", clase: "info" },
  Anulada: { nombre: "Anulada", clase: "err" },
};
/** «Pagada en parte» si ya se ha pagado algo de lo que falta. Un abono no se paga: se liquida. */
export const situacionDeFacturaCompra = (f: { situacion: SituacionFacturaCompra; total: number; pagado: number; pendiente: number }) =>
  f.situacion === "PorPagar" && f.pagado > 0 && f.pendiente > 0 ? { nombre: "Pagada en parte", clase: "warn" } : f.situacion === "Pagada" && f.total <= 0 ? { nombre: "Liquidada", clase: "ok" } : SITUACIONES_FACTURA_COMPRA[f.situacion] ?? { nombre: f.situacion, clase: "" };

export type OperacionCompra = "Interior" | "Intracomunitaria" | "InversionSujetoPasivo" | "Importacion" | "Agricultura" | "Exenta" | "NoSujeta";
/** La cuota no la cobra el proveedor: la autoliquida la empresa. */
export const seAutoliquida = (operacion: OperacionCompra | undefined) => operacion === "Intracomunitaria" || operacion === "InversionSujetoPasivo";

export interface OrigenLineaCompra { albaranId: string | null; lineaAlbaranId: string | null; pedidoId: string | null; lineaPedidoId: string | null; conceptoId: string | null; documento: string | null }
export interface LineaFacturaCompra {
  id: string; orden: number; productoId: string | null; descripcion: string; referenciaProveedor: string | null;
  cantidad: number; unidad: string | null; precioUnitario: number; descuento: number; descuento2: number;
  /** En la moneda de la factura. */
  importe: number;
  /** En euros. */
  base: number;
  codigoIva: string; porcentajeIva: number; porcentajeRecargo: number; operacion: OperacionCompra; porcentajeDeducible: number; noDeducible: number;
  cuenta: string | null; centroCosteId: string | null; suplido: boolean;
  /** En una compra a otro país de la Unión, es un servicio y no mercancía. */
  servicio?: boolean;
  origen?: OrigenLineaCompra | null;
  /** Los conceptos adicionales de otras compras y ventas que se le pagan con ella al acreedor. */
  liquida?: ConceptoLiquidado[];
  /** Los albaranes de compra a cuyo coste se carga. */
  imputa?: ImputacionCoste | null;
  /** La factura que rectifica y, si se sabe, su línea. */
  rectifica?: { facturaId: string; lineaId: string | null } | null;
}
/** Lo que suma con un mismo impuesto, en euros y, si la factura va en otra moneda, también en ella. */
export interface DesgloseCompra {
  codigoIva: string; porcentajeIva: number; porcentajeRecargo: number; operacion: OperacionCompra; porcentajeDeducible: number; base: number; cuota: number; recargo: number; cuotaDeducible: number;
  baseDivisa?: number | null; cuotaDivisa?: number | null; recargoDivisa?: number | null;
  /** Lo de la factura que sustituye, en negativo. */
  deRectificada?: boolean;
  /** El IVA a la importación que no se paga en la aduana, sino en la declaración del periodo. */
  diferida?: boolean;
}
export interface VencimientoCompra { numero: number; fecha: string; importe: number; importeDivisa?: number | null }

/** Una factura de compra (GET /gastos/{id}). Los importes, en euros. */
export interface FacturaCompra extends ConMoneda {
  id: string; numeroCompleto: string | null; proveedorId: string | null; proveedorTexto: string | null; proveedorNif: string | null; concepto: string;
  /** La de registro. */
  fecha: string; fechaFactura: string | null; fechaOperacion?: string | null;
  baseImponible: number; codigoIva: string; porcentajeIva: number; cuotaIva: number; porcentajeIrpf: number; retencionIrpf: number; total: number; totalDivisa?: number | null;
  estado: "Registrado" | "Anulado" | "PendienteAprobacion";
  avisoRiesgo?: string | null;
  centroCosteId?: string | null; numeroFacturaProveedor: string | null; claveRetencion?: string | null; formaPagoId?: string | null; fechaVencimiento?: string | null;
  vencimientos?: VencimientoCompra[] | null;
  documentoExpedido?: DocumentoExpedido | null; lugarOperacion?: string | null; firmadoEn?: string | null;
  centrosCoste?: { centroCosteId: string | null; importe: number }[] | null;
  lineas: LineaFacturaCompra[]; desglose: DesgloseCompra[]; cuotaAutoliquidada: number; cuotaRecargo: number; noDeducible: number; suplidos: number;
  notasInternas?: string | null; registradoPor?: string | null; creadoEn?: string | null; motivoAnulacion?: string | null; anuladoPor?: string | null; anuladoEn?: string | null;
  /** Es una rectificativa: sus importes son lo que cambia respecto a las rectificadas. */
  rectificacion?: RectificacionCompra | null;
  /** El total que trae escrito, en su moneda. */
  totalDocumento?: number | null;
  /** Es una declaración aduanera: sus líneas son los aranceles, y su base no se paga. */
  dua?: DatosDua | null;
  /** Es de una importación: su IVA lo liquida la aduana. */
  importacion?: boolean;
}
export interface DocumentoDeFactura { id: string; numeroCompleto: string; fecha: string }
export interface AdjuntoFactura { id: string; nombre: string; tipo: string; tamano: number; usuario: string; creadoEn: string }
/** Con lo que se ve en su ficha (GET /compras/facturas/{id}). */
export interface FacturaCompraAbierta {
  factura: FacturaCompra; formaPago: { id: string | null; nombre: string | null }; albaranes: DocumentoDeFactura[]; pedidos: DocumentoDeFactura[]; adjuntos: AdjuntoFactura[];
  /** Las que la rectifican. */
  rectificativas?: RectificativaDeFactura[];
  /** Las devoluciones de su mercancía o, en una rectificativa, las que abona. */
  devoluciones?: DocumentoDeDevolucion[];
  /** Las declaraciones aduaneras de su mercancía o, en una declaración, sus rectificaciones y liquidaciones complementarias. */
  declaraciones?: DuaDeFactura[];
  /** Las facturas del representante aduanero que liquidan una declaración. */
  liquidaciones?: FacturaQueLiquida[];
}
/** POST /compras/facturas/calcular. */
export interface FacturaCompraPrevista { factura: FacturaCompra; avisos: string[] }

/** Una fila de la lista (GET /compras/facturas). Los importes, en euros. */
export interface FacturaCompraEnLista {
  id: string; numero: string; numeroProveedor: string | null; fecha: string; fechaFactura: string; proveedorId: string | null; proveedor: string | null; proveedorNif: string | null; concepto: string;
  situacion: SituacionFacturaCompra; base: number; total: number; pagado: number; pendiente: number; vencimiento: string | null; divisa: string; totalDivisa: number;
  documentoExpedido: DocumentoExpedido | null; firmadoEn: string | null; documentos: string[]; adjuntos: number; rectificativa?: boolean;
  /** Una declaración aduanera. */
  dua?: boolean;
}
export interface ListaFacturasCompra { facturas: FacturaCompraEnLista[]; hayMas: boolean }

/** GET /compras/facturas/{id}/pagos. En euros y, si la factura va en otra moneda, en la suya. */
export interface PagosFacturaCompra {
  total: number; pagado: number; pendiente: number; situacion: SituacionFacturaCompra; divisa?: string; pendienteDivisa?: number | null; diferenciaCambio?: number;
  vencimientos: { numero: number; fecha: string; importe: number; pendiente: number; importeDivisa?: number | null; pendienteDivisa?: number | null; vencido: boolean; remesaId: string | null; remesaNumero: number | null; remesaPagada: boolean }[];
  pagos: { id: string; fecha: string; importe: number; importeDivisa?: number | null; /** Los euros que salieron. */ enBanco?: number; /** Positiva, ganancia. */ diferenciaCambio?: number; metodo: string | null; remesaNumero: number | null; turnoCajaId?: string | null; /** La otra factura, si se han compensado. */ compensadaCon?: { id: string; numeroCompleto: string } | null }[];
}
/** GET /compras/facturas/{id}/asiento. */
export interface AsientoFacturaCompra {
  estado: "Pendiente" | "Contabilizado" | "Anulado" | null; motivo: string | null; asientoId: string | null; numero: number | null; fecha: string | null; concepto: string | null;
  apuntes: { cuenta: string; nombre: string | null; concepto: string | null; debe: number; haber: number }[];
}

// ---------------------------------------------------------------------------- Lo que se puede facturar

export interface LineaPorFacturar {
  id: string; productoId: string | null; descripcion: string; cantidad: number; pendiente: number; unidad: string | null; precioUnitario: number; descuento: number; descuento2: number; importe: number;
  sinPrecio: boolean; /** El número de su pedido, en la de un albarán. */ pedido: string | null;
}
/** Un albarán o un pedido con algo por facturar. Los importes, en su moneda. */
export interface DocumentoPorFacturar { id: string; numeroCompleto: string; fecha: string; referencia: string | null; divisa: string; importe: number; lineas: LineaPorFacturar[] }
/** Con qué se empieza una factura de un proveedor (GET /compras/facturas/nueva). */
export interface ParaFacturaCompra {
  proveedorId: string; nombre: string; nif: string | null; divisa: string; formaPago: { id: string | null; nombre: string | null }; porcentajeIrpf: number; claveRetencion: string | null; codigoIva: string | null;
  documentoExpedido: DocumentoExpedido | null;
  /** Por qué no se le puede registrar una factura. */
  aviso: string | null;
  albaranes: DocumentoPorFacturar[]; pedidos: DocumentoPorFacturar[];
  /** Los conceptos adicionales de otras compras y ventas que cobra él. */
  conceptos?: ConceptoDeAcreedor[];
}
/** Los albaranes de compra a cuyo coste se carga una línea, y con qué se reparte. */
export interface ImputacionCoste { reparto: RepartoCargo; albaranes: { id: string; numero: string; fecha: string; peso?: number }[] }
/** Como se escribe: sin albaranes, la línea no se imputa a ninguno. */
export type ImputacionEscrita = ImputacionCoste;

/** Una línea lista para la factura (POST /compras/facturas/lineas). */
export interface LineaParaFactura {
  productoId: string | null; descripcion: string; referenciaProveedor: string | null; cantidad: number; unidad: string | null; precioUnitario: number; descuento: number; descuento2: number; importe: number;
  codigoIva: string | null; cuenta: string | null; documento: string; lineaAlbaranId: string | null; lineaPedidoId: string | null; conceptoId: string | null; fijo?: boolean;
  suplido?: boolean; liquida?: ConceptoDeAcreedor[];
  /** Se recibió sin precio: el de la factura será el de su albarán. */
  sinPrecio?: boolean;
}
export interface LineasParaFactura {
  proveedorId: string | null; proveedorTexto: string | null; divisa: string; cambio: number | null; centroCosteId: string | null; formaPago: { id: string | null; nombre: string | null }; lineas: LineaParaFactura[];
}

// ---------------------------------------------------------------------------- Las líneas

/** Una línea de una factura que se está escribiendo. */
export interface LineaFacturaForm extends LineaEscrita {
  guardada?: LineaFacturaCompra;
  /** La del albarán o del pedido que factura, o el concepto adicional: su artículo y su unidad son los suyos. */
  origen?: { lineaAlbaranId: string | null; lineaPedidoId: string | null; conceptoId: string | null; documento: string; ruta?: string };
  /** La línea de la factura que rectifica: su artículo y su unidad son los suyos. */
  rectifica?: { facturaId: string; lineaId: string | null; numero: string };
  /** La línea de la devolución al proveedor que abona. */
  devolucion?: { id: string; lineaId: string; numero: string };
  /** Los conceptos adicionales de otras compras y ventas que paga. Los de una línea ya guardada están en ella. */
  liquida?: ConceptoLiquidado[];
  /** Los albaranes a cuyo coste se carga. Los de una línea ya guardada están en ella hasta que se cambian. */
  imputa?: ImputacionEscrita;
  /** Lo que suma, si no es la cantidad por el precio con sus descuentos. */
  importe: number | null;
  /** El tipo al que se autoliquida una intracomunitaria o una inversión del sujeto pasivo. Vacío: el del artículo o el general. */
  autoliquidado: string;
  /** Qué parte del impuesto se deduce. Vacío: toda. */
  deducible: string;
  cuenta: string;
  centroCosteId: string;
  /** En una compra a otro país de la Unión, si es un servicio (clave I del 349) o mercancía (clave A). Null: según el artículo o la cuenta. */
  servicio: boolean | null;
  suplido: boolean;
}
const txt = (v: string | null | undefined) => v ?? "";
const SIN_MAS = { importe: null, autoliquidado: "", deducible: "", cuenta: "", centroCosteId: "", servicio: null, suplido: false };

/** Una línea nueva con un artículo del catálogo o, sin él, con una descripción. */
export const lineaDeFactura = (articulo?: ProductoCompra): LineaFacturaForm => ({ ...conArticulo(lineaVacia(), articulo), ...SIN_MAS });

const sinRedondeo = (importe: number, l: Pick<LineaEscrita, "cantidad" | "precioUnitario" | "descuento">) => (redondear(importe) === importeEscrito(l) ? null : importe);

/** Lo de un albarán o un pedido, con lo que se acordó en él, o lo que trae una factura recibida: su precio ya está en la moneda de la factura. */
export function lineaPorFacturar(l: LineaParaFactura, ruta?: string): LineaFacturaForm {
  const escrita = {
    ...lineaDeFactura(), productoId: l.productoId ?? "", descripcion: l.descripcion, referencia: txt(l.referenciaProveedor), cantidad: String(l.cantidad), unidad: txt(l.unidad), precioUnitario: l.sinPrecio ? "" : precioTexto(l.precioUnitario),
    descuento: textoDescuento(l.descuento, l.descuento2), codigoIva: l.codigoIva ?? "", cuenta: txt(l.cuenta), suplido: !!l.suplido, aMano: { precio: true, unidad: true, referencia: true }, enSuMoneda: true,
    ...(l.liquida?.length ? { liquida: l.liquida } : l.documento ? { origen: { lineaAlbaranId: l.lineaAlbaranId, lineaPedidoId: l.lineaPedidoId, conceptoId: l.conceptoId, documento: l.documento, ruta } } : {}),
  };
  return { ...escrita, importe: sinRedondeo(l.importe, escrita) };
}

/** Una línea nueva en la que no se ha escrito nada. */
export const sinUsar = (l: LineaFacturaForm) => !l.origen && !l.guardada && !l.rectifica && !l.productoId && !l.descripcion.trim() && l.precioUnitario === "";

/** Las que ya estaban y las recuperadas. Un concepto de importe fijo se factura una sola vez. */
export function conLasDeDocumentos(lineas: LineaFacturaForm[], nuevas: LineaParaFactura[], para?: Pick<ParaFacturaCompra, "albaranes" | "pedidos"> | null): LineaFacturaForm[] {
  const rutas = new Map([...(para?.albaranes ?? []).map((a) => [a.numeroCompleto, `/albaranes-compra/${a.id}`] as const), ...(para?.pedidos ?? []).map((p) => [p.numeroCompleto, `/pedidos-compra/${p.id}`] as const)]);
  const puestos = new Set(lineas.map((l) => l.origen?.conceptoId ?? l.guardada?.origen?.conceptoId).filter(Boolean));
  const pagados = conceptosPuestos(lineas);
  return [...lineas.filter((l) => !sinUsar(l)), ...nuevas.filter((l) => !(l.fijo && puestos.has(l.conceptoId)) && !l.liquida?.some((c) => pagados.has(claveConcepto(c)))).map((l) => lineaPorFacturar(l, rutas.get(l.documento)))];
}

/** Los conceptos de otras compras y ventas que ya paga alguna línea. */
export const conceptosPuestos = (lineas: LineaFacturaForm[]) => new Set(lineas.flatMap((l) => l.liquida ?? l.guardada?.liquida ?? []).map(claveConcepto));
/** Cuántas cosas del proveedor hay por facturar. */
export const cuantoPendiente = (para: ParaFacturaCompra | null) => (para ? para.albaranes.length + para.pedidos.length + (para.conceptos?.length ?? 0) : 0);

/** Cuánto de una línea de un albarán o de un pedido está ya en la factura que se escribe, sin contar lo que tenía guardado: eso ya no está pendiente. */
export const yaPuesto = (id: string, lineas: LineaFacturaForm[]) =>
  redondear(lineas.reduce((t, l) => t + (l.origen && (l.origen.lineaAlbaranId === id || l.origen.lineaPedidoId === id) ? Number(l.cantidad) || 0 : 0), 0), 4);

/** @param de Las facturas que rectifica la suya. */
export function lineaDeGuardada(l: LineaFacturaCompra, de?: RectificacionCompra | null): LineaFacturaForm {
  const escrita = {
    ...lineaDeFactura(), clave: l.id, guardada: l, productoId: l.productoId ?? "", descripcion: l.descripcion, referencia: txt(l.referenciaProveedor), cantidad: String(l.cantidad), unidad: txt(l.unidad), precioUnitario: precioTexto(l.precioUnitario),
    descuento: textoDescuento(l.descuento, l.descuento2), codigoIva: l.codigoIva, aMano: { precio: true, unidad: true, referencia: true }, enSuMoneda: true,
    autoliquidado: seAutoliquida(l.operacion) ? String(l.porcentajeIva) : "", deducible: l.porcentajeDeducible === 100 ? "" : String(l.porcentajeDeducible), cuenta: txt(l.cuenta), centroCosteId: txt(l.centroCosteId), suplido: l.suplido, servicio: l.operacion === "Intracomunitaria" ? !!l.servicio : null,
    ...(l.rectifica && { rectifica: { ...l.rectifica, numero: de?.facturas.find((f) => f.facturaId === l.rectifica!.facturaId)?.numero ?? "" } }),
  };
  return { ...escrita, importe: sinRedondeo(l.importe, escrita) };
}

/** A qué albaranes se imputa una línea, si a alguno. */
export function imputacionDe(l: LineaFacturaForm): ImputacionCoste | null {
  const suya = l.imputa ?? l.guardada?.imputa;
  return suya && suya.albaranes.length > 0 ? suya : null;
}
/** Solo un gasto suelto: lo de un albarán ya es coste de su mercancía, como lo que lo rectifica, y un suplido no es de la empresa. */
export const seImputa = (l: LineaFacturaForm) => !l.rectifica && !l.origen && !l.guardada?.origen && !l.suplido && !(l.liquida ?? l.guardada?.liquida ?? []).length;

/** Lo que suma una línea, en la moneda de la factura. */
export const importeDeFactura = (l: LineaFacturaForm) => l.importe ?? importeEscrito(l);

const numero = (texto: string) => (texto.trim() === "" ? null : Number(texto.replace(",", ".")));

/** Como la entiende la API. */
export function cuerpoLineaFactura(l: LineaFacturaForm, n = 0) {
  const [descuento, descuento2] = leerDescuento(l.descuento) ?? [0, 0];
  return {
    id: l.guardada?.id ?? null, productoId: l.productoId || null, descripcion: l.descripcion.trim() || `Línea ${n + 1}`, referenciaProveedor: l.referencia.trim() || null, cantidad: Number(l.cantidad) || 0, unidad: l.unidad || null,
    precioUnitario: Number(l.precioUnitario) || 0, descuento, descuento2, importe: l.importe, codigoIva: l.codigoIva || null, porcentajeAutoliquidado: numero(l.autoliquidado), porcentajeDeducible: l.deducible.trim() === "" ? (l.guardada ? 100 : null) : numero(l.deducible),
    cuenta: l.cuenta.trim() || null, centroCosteId: l.centroCosteId || null, servicio: l.servicio, suplido: l.suplido, lineaAlbaranId: l.origen?.lineaAlbaranId ?? null, lineaPedidoId: l.origen?.lineaPedidoId ?? null, conceptoId: l.origen?.conceptoId ?? null,
    liquida: l.liquida?.map(paraLiquidar) ?? null, imputa: l.imputa ? { reparto: l.imputa.reparto, albaranes: l.imputa.albaranes.map((a) => a.id) } : null, rectificaLineaId: l.rectifica?.lineaId ?? null, lineaDevolucionId: l.devolucion?.lineaId ?? null,
  };
}

/** Lo que impide guardar la factura. Una línea en negativo es un descuento. */
export function faltaEnFactura(lineas: LineaFacturaForm[], rectifica?: RectificacionEscrita | null): string {
  const suyo = rectifica ? faltaEnRectificacion(rectifica) : "";
  if (suyo) return suyo;
  if (lineas.length === 0) return "La factura no tiene líneas.";
  const mal = (l: LineaFacturaForm) => {
    const que = l.descripcion.trim();
    return !que ? "indica la descripción" : !Number(l.cantidad) ? `indica la cantidad de «${que}»` : l.precioUnitario.trim() === "" && l.importe === null ? `indica el precio de «${que}»`
      : leerDescuento(l.descuento) === null ? `el descuento de «${que}» no es válido` : "";
  };
  const i = lineas.findIndex((l) => mal(l));
  return i < 0 ? "" : `Línea ${i + 1}: ${mal(lineas[i])}.`;
}

// ---------------------------------------------------------------------------- La cabecera

export interface CuotaEscrita { cuota: string; recargo?: string }
export interface FormularioFacturaCompra {
  numero: string;
  /** La de expedición, la de registro y la de la entrega, si es otra. */
  fechaFactura: string; fecha: string; fechaOperacion: string;
  concepto: string; formaPagoId: string; centroCosteId: string; divisa: string; cambio: string;
  /** Vacío: el del proveedor. */
  porcentajeIrpf: string; claveRetencion: string; proveedorNif: string; lugarOperacion: string;
  /** El que trae escrito la factura, para cotejarlo. */
  totalFactura: string;
  /** Las cuotas que trae escritas, si difieren en céntimos de las calculadas. Por código de impuesto. */
  cuotas: Record<string, CuotaEscrita>;
  /** Null: los de la forma de pago. */
  plazos: PlazoEscrito[] | null;
  notasInternas: string;
  lineas: LineaFacturaForm[];
  /** Null: es una factura. */
  rectifica: RectificacionEscrita | null;
}
export const facturaCompraVacia = (): FormularioFacturaCompra => ({
  numero: "", fechaFactura: hoyIso(), fecha: hoyIso(), fechaOperacion: "", concepto: "", formaPagoId: "", centroCosteId: "", divisa: "EUR", cambio: "", porcentajeIrpf: "", claveRetencion: "", proveedorNif: "", lugarOperacion: "",
  totalFactura: "", cuotas: {}, plazos: null, notasInternas: "", lineas: [], rectifica: null,
});

/** Los importes de un desglose, en la moneda de la factura. */
const enLaSuya = (d: DesgloseCompra) => ({ base: d.baseDivisa ?? d.base, cuota: d.cuotaDivisa ?? d.cuota, recargo: d.recargoDivisa ?? d.recargo });
const suma = (importes: number[]) => redondear(importes.reduce((t, x) => t + x, 0));

/** Las cuotas de una guardada que no son las que salen de su base. */
export function cuotasAjustadas(desglose: DesgloseCompra[]): Record<string, CuotaEscrita> {
  const suyas = desglose.filter((d) => !d.deRectificada);
  const codigos = [...new Set(suyas.filter((d) => !seAutoliquida(d.operacion)).map((d) => d.codigoIva))];
  return Object.fromEntries(codigos.flatMap((codigo) => {
    const suyos = suyas.filter((d) => d.codigoIva === codigo).map((d) => ({ ...enLaSuya(d), d }));
    const [cuota, recargo] = [suma(suyos.map((x) => x.cuota)), suma(suyos.map((x) => x.recargo))];
    const calculada = suma(suyos.map((x) => redondear((x.base * x.d.porcentajeIva) / 100)));
    const suRecargo = suma(suyos.map((x) => redondear((x.base * x.d.porcentajeRecargo) / 100)));
    return cuota === calculada && recargo === suRecargo ? [] : [[codigo, { cuota: String(cuota), ...(recargo !== 0 && { recargo: String(recargo) }) }]];
  }));
}

export const formularioDeFacturaCompra = (f: FacturaCompra): FormularioFacturaCompra => ({
  numero: txt(f.numeroFacturaProveedor), fechaFactura: f.fechaFactura ?? f.fecha, fecha: f.fecha, fechaOperacion: txt(f.fechaOperacion), concepto: f.concepto, formaPagoId: txt(f.formaPagoId), centroCosteId: txt(f.centroCosteId), ...monedaEscrita(f),
  porcentajeIrpf: String(f.porcentajeIrpf), claveRetencion: txt(f.claveRetencion), proveedorNif: txt(f.proveedorNif), lugarOperacion: txt(f.lugarOperacion), totalFactura: "", cuotas: cuotasAjustadas(f.desglose), plazos: null,
  notasInternas: txt(f.notasInternas), lineas: f.lineas.map((l) => lineaDeGuardada(l, f.rectificacion)), rectifica: f.rectificacion ? rectificacionEscrita(f.rectificacion, f.divisa) : null,
});

/** Los plazos de una factura, en su moneda. */
export const plazosDeFactura = (f: Pick<FacturaCompra, "vencimientos" | "fechaVencimiento" | "fecha" | "total" | "totalDivisa">): PlazoEscrito[] =>
  (f.vencimientos?.length ? [...f.vencimientos].sort((a, b) => a.numero - b.numero) : [{ numero: 1, fecha: f.fechaVencimiento ?? f.fecha, importe: f.totalDivisa ?? f.total }]).map((v) => plazoEscrito({ ...v, importe: ("importeDivisa" in v ? v.importeDivisa : null) ?? v.importe }));

/** El total que trae escrito la factura. El de un abono se entiende en negativo aunque se escriba sin signo. */
export function totalEscrito(f: Pick<FormularioFacturaCompra, "totalFactura" | "rectifica" | "lineas">): number | null {
  const total = numero(f.totalFactura);
  return total !== null && enNegativo(f.rectifica) && suma(f.lineas.map(importeDeFactura)) < 0 ? -Math.abs(total) : total;
}

/** La factura como la entiende la API. @param conTotal Con el total que trae escrito, para que se compruebe. */
export const cuerpoFacturaCompra = (f: FormularioFacturaCompra, conTotal = true) => ({
  concepto: f.concepto.trim(), baseImponible: 0, numeroFacturaProveedor: f.numero.trim() || null, fecha: f.fecha || null, fechaFactura: f.fechaFactura || null, fechaOperacion: f.fechaOperacion || null, formaPagoId: f.formaPagoId || null,
  centroCosteId: f.centroCosteId || null, ...cuerpoMoneda(f), porcentajeIrpf: numero(f.porcentajeIrpf), claveRetencion: f.claveRetencion || null, proveedorNif: f.proveedorNif.trim() || null, lugarOperacion: f.lugarOperacion.trim() || null,
  cuotas: Object.entries(f.cuotas).filter(([, c]) => c.cuota.trim() !== "").map(([codigoIva, c]) => ({ codigoIva, cuota: numero(c.cuota) ?? 0, recargo: c.recargo === undefined ? null : numero(c.recargo) })),
  totalFactura: conTotal ? totalEscrito(f) : null, vencimientos: f.plazos?.map((p) => ({ fecha: p.fecha, importe: Number(p.importe) || 0 })) ?? null, notasInternas: f.notasInternas.trim() || null,
  lineas: f.lineas.map(cuerpoLineaFactura), rectifica: f.rectifica && cuerpoRectificacion(f.rectifica),
});

/** Para calcular mientras se escribe: null si aún le falta algo a alguna línea. */
export const facturaPorCalcular = (f: FormularioFacturaCompra, de: { proveedorId: string | null; proveedorTexto?: string | null }, facturaId?: string) =>
  f.lineas.length === 0 || (f.rectifica && faltaEnRectificacion(f.rectifica) !== "") || f.lineas.some((l) => !Number(l.cantidad) || leerDescuento(l.descuento) === null) ? null
    : { facturaId: facturaId ?? null, factura: { ...cuerpoFacturaCompra(f, false), proveedorId: de.proveedorId, proveedorTexto: de.proveedorTexto || "Proveedor", vencimientos: null } };

/** Lo que decide cuánto suma cada impuesto: si cambia, las cuotas escritas ya no valen. */
export const queSuma = (lineas: LineaFacturaForm[]) => lineas.map((l) => [importeDeFactura(l), l.codigoIva, l.suplido, l.deducible].join("·")).join("|");

// ---------------------------------------------------------------------------- Los importes

export interface ImpuestoDeFactura { codigoIva: string; porcentaje: number; operacion: OperacionCompra; base: number; cuota: number; recargo: number; /** En euros. */ cuotaEnEuros: number; deducible: number }
export interface ImportesCompra {
  base: number; cuotas: ImpuestoDeFactura[]; recargo: number; retencion: number; suplidos: number; total: number;
  /** El total en euros. */
  enEuros: number;
  /** Lo que sumaban las facturas a las que sustituye. */
  sustituido: number;
}

/** Lo que suma una factura, en su moneda y por impuesto. La que sustituye a otras, lo que trae escrito, no la diferencia. */
export function importesDeFactura(f: FacturaCompra): ImportesCompra {
  const suyas = f.desglose.filter((d) => !d.deRectificada);
  const otras = f.rectificacion?.sustituido;
  const cuotas = [...new Set(suyas.map((d) => `${d.codigoIva}|${d.porcentajeIva}`))].map((clave) => {
    const suyos = suyas.filter((d) => `${d.codigoIva}|${d.porcentajeIva}` === clave);
    const de = (que: "base" | "cuota" | "recargo") => suma(suyos.map((d) => enLaSuya(d)[que]));
    return {
      codigoIva: suyos[0].codigoIva, porcentaje: suyos[0].porcentajeIva, operacion: suyos[0].operacion, base: de("base"), cuota: de("cuota"), recargo: de("recargo"), cuotaEnEuros: suma(suyos.map((d) => d.cuota)),
      deducible: suma(suyos.map((d) => d.cuotaDeducible)),
    };
  });
  const [base, recargo, suplidos] = [suma(cuotas.map((c) => c.base)), suma(cuotas.map((c) => c.recargo)), suma(f.lineas.map((l) => (l.suplido ? l.importe : 0)))];
  const sustituido = otras?.totalDivisa ?? 0;
  const total = redondear((f.totalDivisa ?? f.total) + sustituido);
  const cobradas = suma(cuotas.filter((c) => !seAutoliquida(c.operacion)).map((c) => c.cuota));
  return { base, cuotas, recargo, suplidos, total, enEuros: redondear(f.total + (otras?.total ?? 0)), sustituido, retencion: esEuro(f.divisa) ? redondear(f.retencionIrpf + (otras?.retencion ?? 0)) : redondear(base + cobradas + recargo + suplidos - total) };
}

/** Se puede ajustar a la que trae escrita la factura: la cobra el proveedor y es la única de su código. */
export const esAjustable = (c: ImpuestoDeFactura, cuotas: ImpuestoDeFactura[]) => !seAutoliquida(c.operacion) && c.porcentaje !== 0 && cuotas.filter((x) => x.codigoIva === c.codigoIva).length === 1;

// ---------------------------------------------------------------------------- Los filtros de la lista

export interface FiltrosFacturasCompra { texto: string; situacion: string; proveedorId: string; documento: string; desde: string; hasta: string }
export const SITUACIONES_FILTRO_COMPRA = [
  { valor: "PorPagar", nombre: "Pendientes de pago" }, { valor: "Vencida", nombre: "Vencidas" }, { valor: "Pagada", nombre: "Pagadas" }, { valor: "AFavor", nombre: "A favor" }, { valor: "PendienteAprobacion", nombre: "Pendientes de aprobación" },
  { valor: "Anulada", nombre: "Anuladas" },
];
export const DOCUMENTOS_FILTRO_COMPRA = [
  { valor: "Rectificativa", nombre: "Rectificativas" },
  { valor: "ReciboCompensacion", nombre: "Recibos de compensación" }, { valor: "Autofactura", nombre: "Autofacturas" }, { valor: "sinFirmar", nombre: "Pendientes de firma" }, { valor: "sinAdjunto", nombre: "Sin documento adjunto" }, { valor: "sinDua", nombre: "Pendientes de DUA" },
];
const una = (valor: string | null, de: { valor: string }[]) => (de.some((x) => x.valor === valor) ? valor! : "");
export function filtrosDeFacturasCompra(q: URLSearchParams): FiltrosFacturasCompra {
  const de = (clave: string) => q.get(clave) ?? "";
  return { texto: de("texto"), situacion: una(q.get("situacion"), SITUACIONES_FILTRO_COMPRA), proveedorId: de("proveedorId"), documento: una(q.get("documento"), DOCUMENTOS_FILTRO_COMPRA), desde: de("desde"), hasta: de("hasta") };
}
/** Los filtros como los entiende la API. */
export const filtrosFacturasCompraApi = ({ documento, ...resto }: FiltrosFacturasCompra) => ({ ...resto, ...(documento === "Rectificativa" ? { rectificativas: "true" } : documento.startsWith("sin") ? { [documento]: "true" } : { documento }) });

// ---------------------------------------------------------------------------- Los documentos adjuntos

export const TIPOS_ADJUNTO_FACTURA = "application/pdf,image/jpeg,image/png,image/webp,application/xml,text/xml,.xml,.xsig";
const MAXIMO = 10 * 1024 * 1024;
/** Un fichero como lo recibe la API: el original, sin tocarlo. */
export function cuerpoAdjuntoFactura(fichero: File): Promise<{ nombre: string; contenido: string }> {
  if (fichero.size > MAXIMO) return Promise.reject(new Error(`«${fichero.name}» supera los 10 MB.`));
  return new Promise((resolver, rechazar) => {
    const lector = new FileReader();
    lector.onload = () => resolver({ nombre: fichero.name, contenido: String(lector.result) });
    lector.onerror = () => rechazar(new Error(`No se ha podido leer «${fichero.name}».`));
    lector.readAsDataURL(fichero);
  });
}
