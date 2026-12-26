// Albaranes de compra: sus datos, en qué están, los filtros de la lista, y la cabecera y las líneas que se escriben, vengan de un pedido o no.
import { almacenDePartida } from "./almacenes";
import { escrito as o, NINGUNO } from "./cabeceraVenta";
import type { CargoDeLinea, CargoEscrito } from "./cargosVenta";
import { conceptoEscrito, cuerpoConceptos, type ConceptoCompra } from "./conceptosCompra";
import type { ArticuloLeido } from "./codigosBarras";
import type { EtiquetaPedida } from "./etiquetas";
import { fecha } from "./format";
import { hoyIso } from "./hoy";
import { cuerpoLotes, describirLote, loteVacio, reglasDe, seriesDe, SIN_REGLAS, type FilaLote, type ReglasLotes } from "./lotes";
import { cuerpoMoneda, monedaEscrita, type ConMoneda } from "./moneda";
import type { Almacen } from "./movimientosStock";
import {
  conArticulo, conPropuesta, conUnidad, factorDeProducto, leerDescuento, lineaVacia, precioTexto, textoDescuento, type LineaEscrita, type ParaPedidoCompra, type ProductoCompra, type PropuestaCompra, type TotalesPedido,
} from "./pedidosCompra";
import { redondear } from "./redondeo";
import { numeroDeTexto } from "./tabla";
import type { CondicionPortes } from "./tipos";

export type EstadoAlbaranCompra = "PendienteValorar" | "PendienteFacturar" | "FacturadoParcial" | "Facturado" | "SinFactura" | "Anulado" | "Devuelto";
export const ESTADOS_ALBARAN_COMPRA: Record<EstadoAlbaranCompra, { nombre: string; clase: string }> = {
  PendienteValorar: { nombre: "Sin precio", clase: "warn" },
  PendienteFacturar: { nombre: "Sin facturar", clase: "warn" },
  FacturadoParcial: { nombre: "Facturado en parte", clase: "warn" },
  Facturado: { nombre: "Facturado", clase: "ok" },
  SinFactura: { nombre: "Cerrado sin factura", clase: "" },
  Devuelto: { nombre: "Devuelto", clase: "" },
  Anulado: { nombre: "Anulado", clase: "err" },
};

export interface LoteDeAlbaran { codigo: string; /** En la unidad del stock. */ cantidad: number; caducidad: string | null }
export interface LineaAlbaranCompra {
  id: string;
  lineaPedidoId: string | null; pedidoId: string | null; pedidoNumero?: string | null;
  /** Lo que falta por recibir de su línea del pedido, además de lo de este albarán. */
  pendientePedido?: number | null;
  /** El precio de su pedido, si no es el de este albarán. */
  precioPedido?: number | null;
  productoId: string | null; descripcion: string; referenciaProveedor?: string | null;
  cantidad: number; unidad?: string | null; factorUnidad: number;
  lotes: LoteDeAlbaran[];
  /** Con los conceptos adicionales que entran en él. */
  precioUnitario: number;
  precioSinConceptos: number;
  descuento: number; descuento2: number; importe: number;
  /** Con lo que entra en el almacén: con descuento y con los conceptos que son parte de su coste. */
  costeUnitario: number;
  /** Con el que está en el almacén, en euros: el previsto y lo que han cambiado las facturas. Null si no tiene precio. */
  costeEntrada?: number | null;
  codigoIva?: string | null;
  sinPrecio?: boolean;
  cantidadFacturada: number; pendienteFacturar: number;
  /** Lo que ha vuelto al proveedor. */
  cantidadDevuelta?: number;
  /** Donde ha entrado, si no es donde el albarán. */
  almacenId?: string | null; almacenNombre?: string | null;
  /** El de esta mercancía, si no es el del artículo. */
  paisOrigen?: string | null;
  conceptos?: CargoDeLinea[];
}
/** Cómo ha cruzado la frontera lo que llega de otro país. */
export interface TransporteInternacional {
  modo: string | null; contenedor: string | null; precinto: string | null;
  /** El buque, el vuelo o el tren. */
  medio: string | null;
  /** El conocimiento de embarque, el AWB o el CMR. */
  conocimiento: string | null;
  lugarCarga: string | null; lugarDescarga: string | null; paisExpedicion: string | null; naturaleza: string | null;
}
export interface DocumentoCompra { id: string; numeroCompleto: string }
/** Lo que una factura suma o resta al coste previsto de una línea, en euros. */
export interface AjusteDeCoste { lineaId: string; origen: "Precio" | "Impuesto" | "Concepto" | "Acreedor" | "Imputacion"; concepto: string; importe: number; facturaId: string; factura: string }
export interface AlbaranCompra extends ConMoneda {
  id: string; numeroCompleto: string; serie?: string | null; fecha: string; estado: EstadoAlbaranCompra;
  /** El número del albarán del proveedor. */
  referencia: string | null;
  proveedorId: string | null; proveedorTexto: string; proveedorNif?: string | null; proveedorDomicilio?: string | null;
  pedidos: DocumentoCompra[]; gastoIds: string[];
  almacenId: string | null; almacenNombre: string | null;
  incoterm: string | null; portes: CondicionPortes; transportistaId: string | null; transportistaNombre: string | null; matricula: string | null; conductor: string | null;
  fechaSalida: string | null; fechaLlegada: string | null; bultos?: number | null; pesoKg?: number | null;
  internacional?: TransporteInternacional | null;
  formaPagoId?: string | null; formaPagoNombre?: string | null;
  /** Como se le paga siempre, si el albarán no dice otra cosa. */
  formaPagoProveedor?: string | null;
  centroCosteId: string | null; observaciones: string | null; notasInternas?: string | null;
  lineas: LineaAlbaranCompra[];
  conceptos?: ConceptoCompra[]; netoLineas: number; total: number; totalEnEuros?: number; totales?: TotalesPedido | null;
  puedeCambiarse?: boolean; puedeAnularse?: boolean;
  /** Tiene algo en alguna factura: ni la fecha ni la moneda cambian. */
  conFactura?: boolean;
  motivoCierre?: string | null; cerradoEn?: string | null;
  /** Si la empresa guarda los precios recibidos como los del proveedor cuando no se dice otra cosa. */
  actualizarPrecios?: boolean;
  avisos?: string[] | null;
  ajustesDeCoste?: AjusteDeCoste[];
  /** Las devoluciones al proveedor de su mercancía. */
  devoluciones?: { id: string; numeroCompleto: string; estado?: string | null }[];
  /** La devolución que repone. */
  repone?: DocumentoCompra | null;
}

/** Una fila de la lista (GET /compras/albaranes). Los importes, en euros y sin impuestos. */
export interface ResumenAlbaranCompra {
  id: string; numeroCompleto: string; fecha: string; referencia: string | null; proveedorId: string | null; proveedorNombre: string; estado: EstadoAlbaranCompra;
  pedidos: DocumentoCompra[]; almacenNombre: string | null; transportistaNombre: string | null; formaPagoNombre: string | null;
  lineas: number; sinPrecio: number; base: number; porFacturar: number; divisa?: string; baseDivisa?: number | null;
}
export interface ListaAlbaranesCompra { albaranes: ResumenAlbaranCompra[]; hayMas: boolean }

interface DeUnMaestro { id: string | null; nombre: string | null }
/** Una línea de un pedido con algo por recibir. */
export interface LineaPorRecibir extends ReglasLotes {
  lineaPedidoId: string; productoId: string | null; descripcion: string; unidad: string | null; factorUnidad: number; pendiente: number; unidadStock: string | null;
  almacenId?: string | null; almacenNombre?: string | null; referenciaProveedor?: string | null; fechaPrevista?: string | null; pedida: number; recibida: number;
  precioUnitario: number; descuento: number; descuento2: number; codigoIva?: string | null;
}
/** Un pedido con algo por recibir, con lo que su cabecera dice de cómo llega. */
export interface PedidoPorRecibir extends ConMoneda {
  id: string; numeroCompleto: string; fecha: string; referencia: string | null; fechaPrevista?: string | null;
  almacen?: DeUnMaestro | null; incoterm?: string | null; portes?: CondicionPortes; transportista?: DeUnMaestro | null; formaPago?: DeUnMaestro | null; centroCosteId?: string | null; observaciones?: string | null;
  lineas: LineaPorRecibir[];
}
/** Con qué se empieza un albarán de un proveedor (GET /compras/albaranes/nuevo). */
export interface ParaAlbaranCompra {
  propuesta: ParaPedidoCompra["propuesta"];
  pedidos: PedidoPorRecibir[];
  /** Por qué no se le puede recibir mercancía. */
  aviso: string | null;
  actualizarPrecios?: boolean;
}

// ---------------------------------------------------------------------------- Las líneas

/** Una línea de un albarán que se está escribiendo. */
export interface LineaAlbaranForm extends LineaEscrita {
  guardada?: LineaAlbaranCompra;
  /** La del pedido que se recibe: el artículo, la unidad y sus lotes son los suyos. */
  dePedido?: { lineaId: string; pedidoId: string; numero: string; pendiente: number; precio: number; descuento: string; factor: number };
  /** Los lotes escritos. Sin ellos, los que tenía. */
  lotes?: FilaLote[];
  /** Cómo lleva los lotes su artículo, si se sabe sin leerlo. */
  reglas?: ReglasLotes;
  /** El de esta mercancía. Vacío: el del artículo. */
  paisOrigen?: string;
}

/** Una línea nueva con un artículo del catálogo o, sin él, con una descripción. */
export const lineaDeArticulo = (articulo?: ProductoCompra): LineaAlbaranForm => ({ ...conArticulo(lineaVacia(), articulo), ...(articulo && { reglas: reglasDe(articulo) }) });
/** Lo que propone el proveedor. Un artículo sin precio en ninguna parte queda sin él, y no a cero. */
export function conPropuestaDeAlbaran(l: LineaAlbaranForm, propuesta: PropuestaCompra | null): LineaAlbaranForm {
  const nueva = conPropuesta(l, propuesta);
  return propuesta?.precio === 0 && propuesta.origen === "Ficha" && !l.aMano.precio ? { ...nueva, precioUnitario: "" } : nueva;
}

const deUnPedido = (p: Pick<PedidoPorRecibir, "id" | "numeroCompleto">, l: LineaPorRecibir) =>
  ({ lineaId: l.lineaPedidoId, pedidoId: p.id, numero: p.numeroCompleto, pendiente: l.pendiente, precio: l.precioUnitario, descuento: textoDescuento(l.descuento, l.descuento2), factor: l.factorUnidad });
/** Una línea de un pedido, para recibirla. @param cuanto Todo lo que falta, si no se dice. */
export const lineaDePedidoPorRecibir = (p: PedidoPorRecibir, l: LineaPorRecibir, cuanto = l.pendiente): LineaAlbaranForm => ({
  ...lineaVacia(), dePedido: deUnPedido(p, l), reglas: { trazabilidad: l.trazabilidad, vidaUtilDias: l.vidaUtilDias, diasMinimosVida: l.diasMinimosVida }, productoId: l.productoId ?? "", descripcion: l.descripcion,
  referencia: l.referenciaProveedor ?? "", cantidad: String(cuanto), unidad: l.unidad ?? "", precioUnitario: precioTexto(l.precioUnitario), descuento: textoDescuento(l.descuento, l.descuento2),
  codigoIva: l.codigoIva ?? "", almacenId: l.almacenId && l.almacenId !== p.almacen?.id ? l.almacenId : "", aMano: { precio: true, unidad: true, referencia: true }, enSuMoneda: true,
});
/** Una línea guardada, para cambiarla. */
export const lineaDeAlbaranCompra = (l: LineaAlbaranCompra): LineaAlbaranForm => ({
  ...lineaVacia(), clave: l.id, guardada: l, productoId: l.productoId ?? "", descripcion: l.descripcion, referencia: l.referenciaProveedor ?? "", cantidad: String(l.cantidad), unidad: l.unidad ?? "",
  precioUnitario: l.sinPrecio ? "" : String(l.precioSinConceptos), descuento: textoDescuento(l.descuento, l.descuento2), codigoIva: l.codigoIva ?? "", almacenId: l.almacenId ?? "", paisOrigen: l.paisOrigen ?? "", aMano: { precio: true, unidad: true, referencia: true },
});

/** Cuánto falta de una línea de un pedido, sin lo que ya hay de ella en el albarán. @param guardadas Las que el albarán ya tenía: lo suyo no está en lo que falta. */
export function quedaPorRecibir(l: Pick<LineaPorRecibir, "lineaPedidoId" | "pendiente">, lineas: LineaAlbaranForm[], guardadas: LineaAlbaranCompra[] = []): number {
  const puesto = lineas.reduce((t, x) => t + (x.dePedido?.lineaId === l.lineaPedidoId || x.guardada?.lineaPedidoId === l.lineaPedidoId ? Number(x.cantidad) || 0 : 0), 0);
  const suyo = guardadas.reduce((t, x) => t + (x.lineaPedidoId === l.lineaPedidoId ? x.cantidad : 0), 0);
  return Math.max(0, redondear(l.pendiente + suyo - puesto, 4));
}
/** Añade lo que se ha recuperado de los pedidos: suma a la línea que ya estaba o entra en una nueva. */
export function conRecuperadas(lineas: LineaAlbaranForm[], nuevas: LineaAlbaranForm[]): LineaAlbaranForm[] {
  return nuevas.reduce((todas, n) => {
    const suya = todas.findIndex((l) => n.dePedido && l.dePedido?.lineaId === n.dePedido.lineaId && !l.guardada);
    return suya < 0 ? [...todas, n] : todas.map((l, i) => (i === suya ? { ...l, cantidad: String(redondear((Number(l.cantidad) || 0) + Number(n.cantidad), 4)) } : l));
  }, lineas.filter((l) => l.guardada || l.productoId || l.descripcion.trim()));
}

/** Un lote o un número de serie leído, con los que ya tenía la línea. */
function conLoteLeido(l: LineaAlbaranForm, leido: ArticuloLeido, cuanto: number): LineaAlbaranForm {
  const codigo = (l.reglas?.trazabilidad === "Serie" ? leido.serie : leido.lote)?.trim();
  if (!codigo) return l;
  const filas = l.lotes ?? (l.guardada ? filasDeLotes(l.guardada, l.reglas ?? SIN_REGLAS) : []);
  const caducidad = leido.caducidad ?? leido.consumoPreferente ?? "";
  if (l.reglas?.trazabilidad === "Serie") {
    const f = filas[0] ?? loteVacio();
    return { ...l, lotes: [{ ...f, codigo: [...seriesDe(f.codigo), codigo].join("\n"), caducidad: f.caducidad || caducidad }] };
  }
  const suyo = filas.findIndex((f) => f.codigo.trim() === codigo);
  const nuevo = loteVacio({ codigo, cantidad: conComa(cuanto), caducidad, fabricado: leido.produccion ?? "" });
  return { ...l, lotes: suyo < 0 ? [...filas.filter((f) => f.codigo.trim()), nuevo] : filas.map((f, i) => (i === suyo ? { ...f, cantidad: conComa(redondear((numeroDeTexto(f.cantidad) ?? 0) + cuanto, 6)) } : f)) };
}
/** Lo leído con el lector: suma a la línea del artículo, entra en la de un pedido que lo espera o, si no lo espera ninguno, en una nueva. */
export function conLeidoEnAlbaran(lineas: LineaAlbaranForm[], leido: ArticuloLeido, pedidos: PedidoPorRecibir[] = []): LineaAlbaranForm[] {
  const p = leido.producto;
  const enSuUnidad = (factor: number) => redondear(leido.cantidad / (factor || 1), 4);
  const suya = lineas.findIndex((l) => l.productoId === p.id && !l.guardada?.cantidadFacturada);
  if (suya >= 0) {
    return lineas.map((l, i) => {
      if (i !== suya) return l;
      const cuanto = enSuUnidad(factorDeLinea(l, p));
      return conLoteLeido({ ...l, reglas: l.reglas ?? reglasDe(p), cantidad: String(redondear((Number(l.cantidad) || 0) + cuanto, 4)) }, leido, cuanto);
    });
  }
  const [esperada] = pedidos.flatMap((d) => d.lineas.filter((l) => l.productoId === p.id).map((l) => ({ d, l })));
  const cuanto = enSuUnidad(esperada ? esperada.l.factorUnidad : leido.factor);
  const nueva = esperada ? lineaDePedidoPorRecibir(esperada.d, esperada.l, cuanto) : { ...conUnidad(lineaDeArticulo(p), leido.unidad, p), cantidad: String(cuanto) };
  return [...lineas.filter((l) => l.guardada || l.productoId || l.descripcion.trim()), conLoteLeido(nueva, leido, cuanto)];
}

/** Las unidades de stock que contiene una de las suyas. */
export const factorDeLinea = (l: LineaAlbaranForm, articulo: ProductoCompra | undefined) =>
  l.dePedido?.factor ?? (l.guardada && !l.articulo && l.unidad === (l.guardada.unidad ?? "") ? l.guardada.factorUnidad : factorDeProducto(articulo, l.unidad));
/** Lo que tienen que sumar sus lotes: en la unidad de la línea, salvo los números de serie, que van por unidad de stock. */
export const entraEnLotes = (l: LineaAlbaranForm, reglas: ReglasLotes, factor: number) => (reglas.trazabilidad === "Serie" ? redondear((Number(l.cantidad) || 0) * factor, 6) : Number(l.cantidad) || 0);
const conComa = (n: number) => String(n).replace(".", ",");
/** Los lotes guardados, como se escriben. */
export function filasDeLotes(l: LineaAlbaranCompra, reglas: ReglasLotes): FilaLote[] {
  if (l.lotes.length === 0) return [loteVacio()];
  if (reglas.trazabilidad === "Serie") return [loteVacio({ codigo: l.lotes.map((x) => x.codigo).join("\n"), caducidad: l.lotes[0].caducidad ?? "" })];
  return l.lotes.map((x) => loteVacio({ codigo: x.codigo, cantidad: conComa(redondear(x.cantidad / (l.factorUnidad || 1), 6)), caducidad: x.caducidad ?? "" }));
}
/** Una etiqueta por unidad recibida, con el lote y la caducidad con que ha entrado. */
export const etiquetasDeAlbaran = (lineas: Pick<LineaAlbaranCompra, "productoId" | "unidad" | "factorUnidad" | "cantidad" | "lotes">[]): EtiquetaPedida[] => lineas.flatMap((l) => {
  if (!l.productoId) return [];
  const suya = { productoId: l.productoId, unidad: l.unidad, factor: l.factorUnidad };
  return l.lotes.length > 0 ? l.lotes.map((x) => ({ ...suya, copias: redondear(x.cantidad / (l.factorUnidad || 1), 6), lote: x.codigo, caducidad: x.caducidad })) : [{ ...suya, copias: l.cantidad }];
});
/** Los lotes de una línea guardada, en una frase. Con uno solo basta su código. */
export const lotesEscritos = (lotes: LoteDeAlbaran[]) => (lotes.length === 1 ? `${lotes[0].codigo}${lotes[0].caducidad ? ` · cad. ${fecha(lotes[0].caducidad)}` : ""}` : lotes.map(describirLote).join("; "));

/** Lo que se envía de una línea, sin sus lotes. Lo que aún se está preguntando va sin decir. */
export function cuerpoLineaAlbaran(l: LineaAlbaranForm, n: number) {
  const descuento = leerDescuento(l.descuento);
  if (!descuento) throw new Error(`Línea ${n}: «${l.descuento.trim()}» no es un descuento válido. Indica un porcentaje, o dos con «+»: 40+5.`);
  const porDecir = l.leyendo && !l.aMano.precio;
  const sinPrecio = !porDecir && l.precioUnitario.trim() === "";
  return {
    ...(l.guardada && { id: l.guardada.id }), lineaPedidoId: l.dePedido?.lineaId ?? l.guardada?.lineaPedidoId ?? null, productoId: l.productoId || null, descripcion: l.descripcion.trim(), cantidad: Number(l.cantidad) || 0,
    unidad: (l.leyendo && !l.aMano.unidad ? null : l.unidad) || null, precioUnitario: porDecir || sinPrecio ? null : Number(l.precioUnitario) || 0, sinPrecio,
    descuento: porDecir ? null : descuento[0], descuento2: porDecir ? null : descuento[1], referenciaProveedor: l.leyendo && !l.aMano.referencia ? null : l.referencia.trim(),
    codigoIva: l.codigoIva || null, almacenId: l.almacenId || null, paisOrigen: l.paisOrigen ?? "",
  };
}
/** Una línea entera, con sus lotes. Sin tocarlos van sin decir: se quedan los que tenía. */
export function lineaConLotes(l: LineaAlbaranForm, n: number, articulo: ProductoCompra | undefined) {
  const cuerpo = cuerpoLineaAlbaran(l, n);
  if (l.guardada && !l.lotes) return { ...cuerpo, lotes: null };
  if (!l.productoId) return { ...cuerpo, lotes: [] };
  const reglas = l.reglas ?? reglasDe(articulo);
  return { ...cuerpo, lotes: cuerpoLotes(l.lotes ?? [], entraEnLotes(l, reglas, factorDeLinea(l, articulo)), reglas, l.descripcion.trim()) };
}

// ---------------------------------------------------------------------------- La cabecera

export type InternacionalEscrito = Record<keyof TransporteInternacional, string>;
export const SIN_INTERNACIONAL: InternacionalEscrito = { modo: "", contenedor: "", precinto: "", medio: "", conocimiento: "", lugarCarga: "", lugarDescarga: "", paisExpedicion: "", naturaleza: "" };
const DATOS_INTERNACIONAL = Object.keys(SIN_INTERNACIONAL) as (keyof TransporteInternacional)[];
export const conInternacional = (x: InternacionalEscrito) => DATOS_INTERNACIONAL.some((k) => x[k].trim() !== "");
const internacionalEscrito = (x: TransporteInternacional | null | undefined) => Object.fromEntries(DATOS_INTERNACIONAL.map((k) => [k, x?.[k] ?? ""])) as InternacionalEscrito;
const cuerpoInternacional = (x: InternacionalEscrito) => (conInternacional(x) ? Object.fromEntries(DATOS_INTERNACIONAL.map((k) => [k, o(x[k])])) : null);

export interface FormularioAlbaranCompra {
  fecha: string; referencia: string; almacenId: string; formaPagoId: string; centroCosteId: string;
  divisa: string; cambio: string;
  incoterm: string; portes: CondicionPortes; transportistaId: string; matricula: string; conductor: string; fechaSalida: string; fechaLlegada: string; bultos: string; pesoKg: string;
  internacional: InternacionalEscrito;
  observaciones: string; notasInternas: string;
  lineas: LineaAlbaranForm[];
  conceptos: CargoEscrito[];
}
export const formularioAlbaranCompraVacio = (): FormularioAlbaranCompra => ({
  fecha: hoyIso(), referencia: "", almacenId: "", formaPagoId: "", centroCosteId: "", divisa: "EUR", cambio: "", incoterm: "", portes: "NoAplica", transportistaId: "", matricula: "", conductor: "",
  fechaSalida: "", fechaLlegada: "", bultos: "", pesoKg: "", internacional: SIN_INTERNACIONAL, observaciones: "", notasInternas: "", lineas: [], conceptos: [],
});
const numero = (n: number | null | undefined) => (n === null || n === undefined ? "" : String(n));
export const formularioDeAlbaranCompra = (a: AlbaranCompra): FormularioAlbaranCompra => ({
  fecha: a.fecha, referencia: a.referencia ?? "", almacenId: a.almacenId ?? "", formaPagoId: a.formaPagoId ?? "", centroCosteId: a.centroCosteId ?? "", ...monedaEscrita(a), incoterm: a.incoterm ?? "", portes: a.portes ?? "NoAplica",
  transportistaId: a.transportistaId ?? "", matricula: a.matricula ?? "", conductor: a.conductor ?? "", fechaSalida: a.fechaSalida ?? "", fechaLlegada: a.fechaLlegada ?? "", bultos: numero(a.bultos), pesoKg: numero(a.pesoKg),
  internacional: internacionalEscrito(a.internacional), observaciones: a.observaciones ?? "", notasInternas: a.notasInternas ?? "", lineas: a.lineas.map(lineaDeAlbaranCompra), conceptos: (a.conceptos ?? []).map(conceptoEscrito),
});

export type CabeceraPropuesta = Pick<FormularioAlbaranCompra, "almacenId" | "formaPagoId" | "centroCosteId" | "incoterm" | "portes" | "transportistaId" | "observaciones">;
export const SIN_CABECERA: CabeceraPropuesta = { almacenId: "", formaPagoId: "", centroCosteId: "", incoterm: "", portes: "NoAplica", transportistaId: "", observaciones: "" };
/** Los pedidos de los que hay algo en el albarán. */
export const pedidosPuestos = (para: ParaAlbaranCompra | null, lineas: LineaAlbaranForm[]) => (para?.pedidos ?? []).filter((p) => lineas.some((l) => l.dePedido?.pedidoId === p.id));
/** La cabecera que toca: la de sus pedidos, en lo que coincidan todos, o la habitual del proveedor si no viene de ninguno. */
export function cabeceraQueToca(para: ParaAlbaranCompra, lineas: LineaAlbaranForm[], almacenes: Almacen[]): CabeceraPropuesta {
  const suyos = pedidosPuestos(para, lineas);
  const x = para.propuesta;
  if (suyos.length === 0) return { ...SIN_CABECERA, almacenId: almacenDePartida(almacenes), incoterm: x.incoterm ?? "", portes: x.portes ?? "NoAplica", transportistaId: x.transportista?.id ?? "", observaciones: x.observaciones ?? "" };
  const comun = (de: (p: PedidoPorRecibir) => string | null | undefined) => (suyos.every((p) => (de(p) ?? "") === (de(suyos[0]) ?? "")) ? de(suyos[0]) ?? "" : "");
  return {
    almacenId: suyos.some((p) => p.almacen?.id) ? comun((p) => p.almacen?.id) : almacenDePartida(almacenes), formaPagoId: comun((p) => p.formaPago?.id), centroCosteId: comun((p) => p.centroCosteId), incoterm: comun((p) => p.incoterm),
    portes: (comun((p) => p.portes) || "NoAplica") as CondicionPortes, transportistaId: comun((p) => p.transportista?.id), observaciones: comun((p) => p.observaciones),
  };
}

const enNumero = (v: string) => (v.trim() === "" ? null : Number(v));
const cabecera = (f: FormularioAlbaranCompra) => ({
  fecha: f.fecha || null, referencia: o(f.referencia), almacenId: f.almacenId || null, formaPagoId: f.formaPagoId || null, centroCosteId: f.centroCosteId || null, ...cuerpoMoneda(f), incoterm: f.incoterm || null, portes: f.portes,
  transportistaId: f.transportistaId || null, matricula: o(f.matricula), conductor: o(f.conductor), fechaSalida: f.fechaSalida || null, fechaLlegada: f.fechaLlegada || null, bultos: enNumero(f.bultos), pesoKg: enNumero(f.pesoKg),
  internacional: cuerpoInternacional(f.internacional), observaciones: o(f.observaciones), notasInternas: o(f.notasInternas), conceptos: cuerpoConceptos(f.conceptos, f.lineas.map((l) => l.clave)),
});
/** El artículo de una línea, si se sabe. */
export type ArticuloDe = (l: LineaAlbaranForm) => ProductoCompra | undefined;
/** El albarán entero como ha de quedar (PUT). Lo que va vacío se queda sin ello. */
export const cuerpoDeAlbaranCompra = (f: FormularioAlbaranCompra, articulo: ArticuloDe = () => undefined) => ({ ...cabecera(f), lineas: f.lineas.map((l, i) => lineaConLotes(l, i + 1, articulo(l))) });
/** Un albarán nuevo (POST). Lo que se ha quitado viaja vacío, y no sin decir: así no se vuelve a tomar de sus pedidos ni de la ficha del proveedor. */
export const cuerpoAlbaranCompraNuevo = (f: FormularioAlbaranCompra, articulo: ArticuloDe) => ({
  ...cuerpoDeAlbaranCompra(f, articulo), incoterm: f.incoterm, transportistaId: f.transportistaId || NINGUNO, formaPagoId: f.formaPagoId || NINGUNO, centroCosteId: f.centroCosteId || NINGUNO, observaciones: f.observaciones.trim(),
});

// ---------------------------------------------------------------------------- Los filtros de la lista

export interface FiltrosAlbaranesCompra { texto: string; estado: string; proveedorId: string; almacenId: string; desde: string; hasta: string }
const POR_FACTURAR = "pendientes";
export const ESTADOS_FILTRO_ALBARAN_COMPRA = [
  { valor: POR_FACTURAR, nombre: "Pendientes de facturar" }, { valor: "PendienteValorar", nombre: "Sin precio" }, { valor: "FacturadoParcial", nombre: "Facturados en parte" }, { valor: "Facturado", nombre: "Facturados" },
  { valor: "SinFactura", nombre: "Cerrados sin factura" }, { valor: "Anulado", nombre: "Anulados" },
];
export function filtrosDeAlbaranes(q: URLSearchParams): FiltrosAlbaranesCompra {
  const de = (clave: string) => q.get(clave) ?? "";
  return {
    texto: de("texto"), proveedorId: de("proveedorId"), almacenId: de("almacenId"), desde: de("desde"), hasta: de("hasta"), estado: ESTADOS_FILTRO_ALBARAN_COMPRA.some((e) => e.valor === de("estado")) ? de("estado") : "",
  };
}
/** Los filtros como los entiende la API. */
export const filtrosAlbaranesApi = ({ estado, ...resto }: FiltrosAlbaranesCompra) => ({ ...resto, ...(estado === POR_FACTURAR ? { porFacturar: "true" } : { estado }) });
