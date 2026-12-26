// Las líneas de un albarán de venta mientras se escriben: de un artículo, de un pedido, de un presupuesto o de las que ya tenía; con su lote, su precio y lo que hay en el almacén.
import type { KitDeLinea } from "../components/DescripcionLinea";
import { codigoIvaEfectivo } from "./totalesVenta";
import type { LineaAlbaran } from "./albaranesVenta";
import type { Articulo } from "./articulos";
import { sumanAlPrecio, type CargoVenta, type LineaPorCalcular } from "./cargosVenta";
import type { ArticuloLeido } from "./codigosBarras";
import { fecha } from "./format";
import type { Impuesto } from "./impuestos";
import type { ConMoneda } from "./moneda";
import type { DisponibilidadArticulo } from "./movimientosStock";
import type { ClientePagador } from "./pagadorVenta";
import type { PrecioDeLinea } from "./preciosVenta";
import { redondear } from "./redondeo";
import type { IvaRegimen } from "./regimenIva";
import type { AgrupacionAlbaran } from "./facturacionBloque";
import type { PropuestaCabecera } from "./cabeceraVenta";
import type { CondicionPortes } from "./tipos";
import { cantidadCon } from "./unidades";

export type TipoOrigen = "Albarán" | "Pedido" | "Presupuesto";

/** La línea de un pedido o de un presupuesto que se entrega con esta, o la de un albarán que se factura. */
export interface OrigenLinea {
  tipo: TipoOrigen;
  id: string;
  lineaId: string;
  numero: string;
  /** Lo que le faltaba al recuperarla. Sin valor en las que el documento ya tenía. */
  pendiente?: number;
  /** De una línea guardada de un pedido, lo que es del presupuesto. Lo demás se pidió de más. */
  tomaba?: number;
  /** De lo entregado, el pedido del que salió. */
  pedido?: string | null;
  /** El cliente que lo recibe, si lo paga otro. */
  recibe?: string;
}

export interface LineaEnAlbaran extends PrecioDeLinea {
  clave: string;
  /** La que ya tenía el albarán. */
  id?: string;
  origen?: OrigenLinea;
  descripcion: string;
  codigoIva: string;
  /** Lo paga un cliente al que no le va igual el IVA: el que traía ya no vale y le toca el de su régimen. */
  ivaDeNuevo?: boolean;
  /** Vacío: el que toque. */
  lote: string;
  esKit: boolean;
  kit?: KitDeLinea | null;
  referenciaCliente?: string | null;
  /** Lo que ya está en alguna factura: no se cambia. */
  facturada: number;
  /** Lo que le suman los cargos y abonos del albarán, si ya no se van a repartir de nuevo. */
  suman?: number;
  /** De un pedido, si ya ha salido o se ha facturado algo: ni el artículo, ni el precio, ni el IVA cambian. */
  movida?: boolean;
  /** Lo que ya ha salido o se ha facturado: no se pide menos. */
  minima?: number;
  /** Lo que ya no se va a entregar: ni se espera ni se cobra. */
  anulada?: number;
  /** De una factura periódica: en cada una lleva el precio que tenga el cliente ese día. Si no, siempre este. */
  segunTarifa?: boolean;
  /** Algo que no está en el catálogo y es un servicio: no lleva recargo de equivalencia. */
  servicio?: boolean;
  /** Los cargos y abonos que la empresa aplica siempre ya se le pusieron en el documento del que vino. Sin decirlo, a las que se recuperan. */
  conLosDeSiempre?: boolean;
  /** Los conceptos adicionales de su artículo ya se le pusieron: es de la copia de otro documento. */
  conSusCargos?: boolean;
}

let siguiente = 0;
const clave = () => `l${++siguiente}`;

const SUELTA = { esKit: false, facturada: 0, lote: "", descuento: 0 };

/** Un artículo buscado o leído, con el precio de su ficha hasta que llegue el del cliente. */
export const lineaDeArticulo = (a: Articulo, cantidad = 1, lote = "", suNombre?: string | null): LineaEnAlbaran => ({
  ...SUELTA, clave: clave(), productoId: a.id, descripcion: suNombre ?? a.delCliente?.nombre ?? a.nombre, nombreArticulo: a.nombre, cantidad, precioUnitario: a.precioUnitario, codigoIva: a.codigoIva, esKit: !!a.esCompuesto, lote,
});

/** Algo que no está en el catálogo: se describe y se le pone precio a mano. */
export const lineaLibre = (codigoIva: string): LineaEnAlbaran => ({ ...SUELTA, clave: clave(), productoId: "", descripcion: "", cantidad: 1, precioUnitario: null, codigoIva, aMano: true });

/**
 * Una línea del albarán guardado, con el número del pedido o del presupuesto del que salió. Su precio va sin los cargos y abonos del albarán, que se reparten al guardar.
 * @param repartidos Con algo facturado ya no se reparten: la línea se queda con los suyos.
 */
export function lineaDeAlbaran(l: LineaAlbaran, numeros: { pedidos: { id: string; numero: string }[]; presupuestos?: { id: string; numero: string }[] }, repartidos = false): LineaEnAlbaran {
  const de = (tipo: TipoOrigen, id: string | null | undefined, lineaId: string | null | undefined, lista: { id: string; numero: string }[] = []): OrigenLinea | undefined =>
    id && lineaId ? { tipo, id, lineaId, numero: lista.find((d) => d.id === id)?.numero ?? "" } : undefined;
  return {
    ...SUELTA, clave: l.id, id: l.id, productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: l.cantidad, precioUnitario: l.precioSinCargos === undefined ? l.precioUnitario : l.precioSinCargos,
    suman: repartidos ? sumanAlPrecio(l.precioUnitario, l.precioSinCargos) : undefined, descuento: l.porcentajeDescuento, codigoIva: l.codigoIva, fijado: true, lote: l.lote ?? "", esKit: !!l.kit, kit: l.kit, referenciaCliente: l.referenciaCliente, facturada: l.cantidadFacturada,
    origen: de("Pedido", l.pedidoId, l.lineaPedidoId, numeros.pedidos) ?? de("Presupuesto", l.presupuestoId, l.lineaPresupuestoId, numeros.presupuestos),
  };
}

// ---------------------------------------------------------------------------- Recuperar de pedidos y presupuestos

export interface LineaRecuperable {
  id: string;
  productoId: string | null;
  descripcion: string;
  cantidad: number;
  cantidadServida: number;
  pendienteServir: number;
  precioUnitario: number;
  porcentajeDescuento: number;
  codigoIva: string;
  referenciaCliente: string | null;
  esKit: boolean;
  /** De lo entregado, el pedido del que salió y con qué número lo pidió el cliente. */
  pedidoNumero?: string | null;
  suReferencia?: string | null;
  /** Se entregó sin precio y aún no lo tiene. */
  sinPrecio?: boolean;
}

/** Un pedido con algo por servir, un presupuesto abierto o, para facturarlo, un albarán. */
export interface DocumentoRecuperable extends ConMoneda {
  id: string;
  tipo: TipoOrigen;
  numeroCompleto: string;
  fecha: string;
  /** Hasta cuándo vale un presupuesto. */
  validez: string | null;
  total: number;
  comercialId: string | null;
  almacenId: string | null;
  direccionEnvio: string | null;
  incoterm: string | null;
  transportistaId: string | null;
  portes: CondicionPortes;
  centroCosteId: string | null;
  formaPagoId?: string | null;
  observaciones: string | null;
  lineas: LineaRecuperable[];
  /** Cuándo quiere el cliente el pedido, si se ha acordado. */
  fechaEntrega?: string | null;
  /** El número que le ha puesto el cliente al pedido. */
  referencia?: string | null;
  /** A quién se dirigía el presupuesto. */
  atencionDe?: string | null;
  notasInternas?: string | null;
  /** De un presupuesto, los cargos y abonos aparte que pasan al pedido. */
  cargos?: CargoVenta[];
  /** Por qué aún no se puede facturar un albarán. */
  impedimento?: string | null;
  /** El que lo recibe y, si es otro, el que lo paga. */
  cliente?: ClientePagador | null;
  facturarA?: ClientePagador | null;
}

/** GET /albaranes-venta/nuevo: con qué se empieza un albarán de un cliente. */
export interface ParaAlbaran {
  propuesta: PropuestaCabecera;
  documentos: DocumentoRecuperable[];
  /** Cómo quiere el cliente sus albaranes. */
  albaranes?: AgrupacionAlbaran;
}

export const lineaRecuperada = (d: Pick<DocumentoRecuperable, "id" | "tipo" | "numeroCompleto" | "cliente" | "facturarA">, l: LineaRecuperable, cantidad = l.pendienteServir): LineaEnAlbaran => ({
  ...SUELTA, clave: clave(), productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad, precioUnitario: l.precioUnitario, descuento: l.porcentajeDescuento, codigoIva: l.codigoIva, fijado: true,
  esKit: l.esKit, referenciaCliente: l.referenciaCliente, origen: { tipo: d.tipo, id: d.id, lineaId: l.id, numero: d.numeroCompleto, pendiente: l.pendienteServir, ...(l.pedidoNumero && { pedido: l.pedidoNumero }), ...(d.facturarA && d.cliente && { recibe: d.cliente.nombre }) },
});

/** El cliente quiere un albarán por pedido y aquí van varios. Null si no hay nada que decir. */
export function avisoVariosPedidos(albaranes: AgrupacionAlbaran | undefined, lineas: Pick<LineaEnAlbaran, "origen">[]): string | null {
  if (albaranes !== "UnoPorPedido") return null;
  const pedidos = [...new Set(lineas.flatMap((l) => (l.origen?.tipo === "Pedido" ? [l.origen.numero] : [])))];
  return pedidos.length > 1 ? `El cliente tiene configurado un albarán por pedido y este incluye ${pedidos.slice(0, -1).join(", ")} y ${pedidos.slice(-1)[0]}.` : null;
}

const redondo = (n: number) => redondear(n, 3);
const sumaDe = (lineas: Pick<LineaEnAlbaran, "origen" | "cantidad">[], lineaId: string, cuanto = (l: Pick<LineaEnAlbaran, "origen" | "cantidad">) => Number(l.cantidad) || 0) =>
  lineas.reduce((t, l) => (l.origen?.lineaId === lineaId ? t + cuanto(l) : t), 0);

/**
 * Lo que aún se puede entregar o pedir de una línea de un documento: lo que le falta, más lo que este ya se llevaba, menos lo que se ha puesto en él.
 * @param guardadas Las líneas que el albarán o el pedido ya tenía.
 */
export const quedaPorEntregar = (l: Pick<LineaRecuperable, "id" | "pendienteServir">, puestas: LineaEnAlbaran[], guardadas: LineaEnAlbaran[] = []) =>
  Math.max(0, redondo(l.pendienteServir + sumaDe(guardadas, l.id, (g) => g.origen?.tomaba ?? (Number(g.cantidad) || 0)) - sumaDe(puestas, l.id)));

/** Las líneas con las que se recuperan. Lo que ya estaba sin lote elegido suma en su línea. */
export function conRecuperadas(lineas: LineaEnAlbaran[], nuevas: LineaEnAlbaran[]): LineaEnAlbaran[] {
  const todas = [...lineas];
  for (const n of nuevas) {
    const i = todas.findIndex((l) => l.origen?.lineaId === n.origen?.lineaId && !l.lote && l.facturada === 0 && !l.anulada);
    if (i < 0) todas.push(n);
    else todas[i] = { ...todas[i], cantidad: redondo((Number(todas[i].cantidad) || 0) + n.cantidad) };
  }
  return todas;
}

/** Las líneas con lo leído: suma en la que ya lleva ese artículo con ese lote, o se añade. */
export function conLeida(lineas: LineaEnAlbaran[], leido: ArticuloLeido): LineaEnAlbaran[] {
  const lote = (leido.producto.seguimiento === "Serie" ? leido.serie ?? leido.lote : leido.lote) ?? "";
  const i = lineas.findIndex((l) => l.productoId === leido.producto.id && l.lote === lote && l.facturada === 0 && l.origen?.tipo !== "Albarán");
  return i >= 0 ? lineas.map((l, j) => (j === i ? { ...l, cantidad: redondo((Number(l.cantidad) || 0) + leido.cantidad) } : l))
    : [...lineas, lineaDeArticulo(leido.producto, leido.cantidad, lote, leido.delCliente?.nombre)];
}

// ---------------------------------------------------------------------------- Lotes y existencias

export interface LoteParaServir {
  lote: string;
  cantidad: number;
  caducidad: string | null;
  estado: "Servible" | "PocaVida" | "Caducado";
}

/** Lo que este albarán ya había sacado de un artículo, que vuelve si se quita. */
export type YaSalido = { productoId: string; lote: string | null; cantidad: number }[];
export const yaSalido = (lineas: LineaAlbaran[]): YaSalido =>
  lineas.flatMap((l) => {
    if (l.kit || !l.productoId) return [];
    const conLote = l.lotes.filter((x) => x.productoId === l.productoId);
    const resto = redondo(l.cantidad - conLote.reduce((t, x) => t + x.cantidad, 0));
    return [...conLote.map((x) => ({ productoId: x.productoId, lote: x.lote, cantidad: x.cantidad })), ...(resto > 0 ? [{ productoId: l.productoId, lote: null, cantidad: resto }] : [])];
  });

const huecosDe = (d: DisponibilidadArticulo | null | undefined, almacenId: string) =>
  (Array.isArray(d?.porAlmacen) ? d.porAlmacen : []).filter((a) => !almacenId || a.almacenId === almacenId).flatMap((a) => a.huecos ?? []).filter((h) => h.cantidad > 0 && !h.retenido && h.estado !== "Retenido" && h.estado !== "FueraDeVentas");

/** Los lotes de los que se puede servir, en el orden en que salen, con lo que este albarán ya se había llevado. */
export function lotesParaServir(productoId: string, d: DisponibilidadArticulo | null | undefined, almacenId: string, salido: YaSalido = []): LoteParaServir[] {
  const lotes = new Map<string, LoteParaServir>();
  const sumar = (lote: string, cantidad: number, caducidad: string | null, estado: LoteParaServir["estado"]) => {
    const x = lotes.get(lote);
    lotes.set(lote, x ? { ...x, cantidad: redondo(x.cantidad + cantidad) } : { lote, cantidad, caducidad, estado });
  };
  for (const h of huecosDe(d, almacenId)) if (h.lote) sumar(h.lote, h.cantidad, h.caducidad, h.estado as LoteParaServir["estado"]);
  for (const s of salido) if (s.productoId === productoId && s.lote) sumar(s.lote, s.cantidad, null, "Servible");
  return [...lotes.values()];
}

export const describirLoteParaServir = (l: LoteParaServir, unidad?: string | null) =>
  `${l.lote}${l.caducidad ? `, ${l.estado === "Caducado" ? "caducó" : "caduca"} ${fecha(l.caducidad)}` : ""}: ${cantidadCon(l.cantidad, unidad)}`;

/**
 * Cuánto hay de lo que pide una línea y cuánto piden entre todas las del mismo artículo (y lote, si se ha elegido). Lo caducado solo cuenta eligiéndolo.
 */
export function existenciasPara(l: LineaEnAlbaran, lineas: LineaEnAlbaran[], d: DisponibilidadArticulo | null | undefined, almacenId: string, salido: YaSalido = []) {
  const suyo = (x: { lote: string | null }) => !l.lote || x.lote === l.lote;
  const enAlmacen = huecosDe(d, almacenId).filter((h) => suyo(h) && (l.lote || h.estado === "Servible")).reduce((t, h) => t + h.cantidad, 0);
  const hay = redondo(enAlmacen + salido.filter((s) => s.productoId === l.productoId && suyo(s)).reduce((t, s) => t + s.cantidad, 0));
  const piden = redondo(lineas.filter((x) => x.productoId === l.productoId && suyo({ lote: x.lote || null })).reduce((t, x) => t + (Number(x.cantidad) || 0), 0));
  return { hay, piden };
}

/**
 * Cuánto queda libre de un artículo para un pedido, con lo que él ya tiene reservado, y cuánto le falta para lo que aún no ha salido.
 * @param pedidas Las líneas que el pedido ya tenía.
 */
export function libresPara(productoId: string, lineas: LineaEnAlbaran[], d: DisponibilidadArticulo | null | undefined, almacenId: string, pedidas: { id: string; productoId?: string | null; cantidadServida: number; cantidadAnulada?: number; reservado?: number | null }[] = []) {
  const almacenes = Array.isArray(d?.porAlmacen) ? d.porAlmacen.filter((a) => !almacenId || a.almacenId === almacenId) : [];
  const suyas = pedidas.filter((p) => p.productoId === productoId);
  const hay = Math.max(0, redondo(almacenes.reduce((t, a) => t + Math.max(0, a.disponible), 0) + suyas.reduce((t, p) => t + (p.reservado ?? 0), 0)));
  const piden = lineas.filter((l) => l.productoId === productoId).reduce((t, l) => t + Math.max(0, seCobran(l) - (suyas.find((p) => p.id === l.id)?.cantidadServida ?? 0)), 0);
  return { hay, faltan: Math.max(0, redondo(piden - hay)) };
}

/** Parte una línea para servirla de dos lotes: en la primera se queda lo que hay del suyo y en la otra, sin lote elegido, el resto. */
export function partida(lineas: LineaEnAlbaran[], cual: string, hayDelLote: number | null): LineaEnAlbaran[] {
  const i = lineas.findIndex((l) => l.clave === cual);
  if (i < 0) return lineas;
  const l = lineas[i];
  const total = Number(l.cantidad) || 0;
  const primera = hayDelLote !== null && hayDelLote > 0 && hayDelLote < total ? hayDelLote : total;
  return [...lineas.slice(0, i), { ...l, cantidad: primera }, { ...l, clave: clave(), id: undefined, facturada: 0, lote: "", cantidad: redondo(total - primera) }, ...lineas.slice(i + 1)];
}

// ---------------------------------------------------------------------------- Importes y lo que se manda

/** El precio que lleva la línea, con los cargos y abonos que ya no se van a repartir de nuevo. */
export const precioConLosSuyos = (l: Pick<LineaEnAlbaran, "precioUnitario" | "suman">): number | null => (l.precioUnitario === null ? null : redondear(l.precioUnitario + (l.suman ?? 0), 6));

/** Cuántas se cobran: lo que se pide menos lo que ya no se va a entregar. */
export const seCobran = (l: Pick<LineaEnAlbaran, "cantidad" | "anulada">) => redondo((Number(l.cantidad) || 0) - (l.anulada ?? 0));

/** La base de una línea con lo escrito; null si va sin precio. */
export const baseDeLinea = (l: Pick<LineaEnAlbaran, "cantidad" | "anulada" | "precioUnitario" | "descuento" | "suman">): number | null =>
  l.precioUnitario === null ? null : redondear(seCobran(l) * precioConLosSuyos(l)! * (1 - (Number(l.descuento) || 0) / 100));

/** El IVA con el que se guarda una línea: el del régimen de quien lo paga, salvo en las que ya lo traían resuelto, de su pedido o del propio documento. */
export const ivaDeLinea = (l: LineaEnAlbaran, impuestos: readonly Impuesto[], ivaRegimen?: IvaRegimen | null) =>
  l.fijado && !l.ivaDeNuevo && (!!l.id || l.origen?.tipo !== "Presupuesto") ? l.codigoIva : codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen);

/** La que sigue a la tarifa va sin precio: lo pone el servidor, que es quien lo sabe aunque la pantalla aún lo esté pidiendo. */
export function cuerpoLineaAlbaran(l: LineaEnAlbaran, codigoIva = l.codigoIva) {
  const elSuyo = !l.fijado && !!l.productoId && !l.aMano;
  const precio = elSuyo ? null : l.precioUnitario;
  const de = l.id ? undefined : l.origen;
  return {
    id: l.id ?? null, productoId: l.productoId || null, descripcion: (l.nombreArticulo && l.descripcion === l.nombreArticulo ? "" : l.descripcion.trim()) || null, cantidad: Number(l.cantidad) || 0,
    precioUnitario: precio, porcentajeDescuento: precio === null ? null : Number(l.descuento) || 0, sinPrecio: !elSuyo && precio === null, codigoIva, lote: l.lote || null,
    pedidoId: de?.tipo === "Pedido" ? de.id : null, lineaPedidoId: de?.tipo === "Pedido" ? de.lineaId : null,
    presupuestoId: de?.tipo === "Presupuesto" ? de.id : null, lineaPresupuestoId: de?.tipo === "Presupuesto" ? de.lineaId : null,
  };
}

/** Las líneas, en el mismo orden, para calcular el albarán con sus cargos y abonos. */
export const lineasPorCalcular = (lineas: LineaEnAlbaran[], iva: (l: LineaEnAlbaran) => string): LineaPorCalcular[] =>
  lineas.map((l) => {
    const { productoId, descripcion, precioUnitario, porcentajeDescuento, codigoIva, sinPrecio } = cuerpoLineaAlbaran(l, iva(l));
    return {
      clave: l.clave, productoId, descripcion: descripcion ?? (productoId ? null : "Sin descripción"), cantidad: seCobran(l), precioUnitario: precioUnitario === null ? null : precioConLosSuyos(l), porcentajeDescuento, codigoIva, sinPrecio,
      deOtroDocumento: l.conLosDeSiempre ?? !!l.origen, conSusCargos: !!l.id || !!l.conSusCargos, ...(l.origen?.tipo === "Albarán" && { precioFijo: true }),
    };
  });

/** Lo que impide guardar las líneas; null si están bien. */
export function faltaEnLineas(lineas: LineaEnAlbaran[]): string | null {
  if (lineas.length === 0) return "Añade un artículo o las líneas de un pedido.";
  const sinDescribir = lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  if (sinDescribir >= 0) return `Indica la descripción de la línea ${sinDescribir + 1}.`;
  const sinCantidad = lineas.find((l) => !(Number(l.cantidad) > 0));
  return sinCantidad ? `Indica la cantidad de «${sinCantidad.descripcion}».` : null;
}
