// Pedidos de compra: sus datos, las líneas que se escriben en un pedido nuevo y lo que se propone para cada una según las
// condiciones del proveedor.
import { useEffect, useState } from "react";
import { api } from "./cliente";
import { nuevaClave } from "./articulos";
import type { ArticuloLeido } from "./codigosBarras";
import { cantidad, eurPrecio } from "./format";
import { numeroDeTexto } from "./tabla";
import type { CondicionPortes } from "./tipos";
import { cantidadCon, mismaUnidad, unidadPara } from "./unidades";

export interface LineaPedido {
  id: string; productoId: string | null; descripcion: string; cantidad: number; precioUnitario: number;
  descuento?: number; descuento2?: number; referenciaProveedor?: string | null;
  importe: number; cantidadRecibida: number; cantidadFacturada: number; pendienteRecibir: number;
  /** Unidad en la que se pide y las unidades base que contenía al pedirla. */
  unidad?: string | null; factorUnidad?: number;
}
export interface Pedido {
  id: string; estado: string; ejercicio: number; numero: number; numeroCompleto: string;
  proveedorId: string | null; proveedorTexto: string; fecha: string; solicitudOrigenId: string | null;
  total: number; recibidoCompleto: boolean; lineas: LineaPedido[]; centroCosteId?: string | null;
  incoterm?: string | null; portes?: CondicionPortes; transportistaId?: string | null; transportistaNombre?: string | null; observaciones?: string | null;
  /** Gastos (facturas del proveedor) que han facturado el pedido, del primero al último. */
  gastoIds?: string[];
  /** Si hay algo por facturar: lo recibido sin facturar o, si no hay recepciones, el pedido entero. */
  hayQueFacturar?: boolean;
}
export interface ProductoCompra {
  id: string; referencia: string; nombre: string; precioCompra?: number; seCompra?: boolean;
  unidad?: string; unidadCompra?: string | null; factorCompra?: number; unidades?: { unidad: string; factor: number }[] | null;
}

/** Lo que se propone al pedir un artículo a un proveedor (GET /compras/precio). Los precios, en euros y por `unidad`. */
export interface PropuestaCompra {
  referencia: string | null; unidad: string; factor: number; precio: number; descuento: number; descuento2: number; precioNeto: number;
  /** Proveedor: de sus condiciones. Ficha: del precio de compra del artículo, porque él no tiene uno que valga ese día. */
  origen: "Proveedor" | "Ficha";
  divisa: string | null; faltaCambio: boolean; precioDesde: string | null; tramoDesde: number;
  unidadPedido: string; cantidadMinima: number; multiplo: number; plazoEntregaDias: number;
}

/** Un precio del pedido que no es el que tenía el proveedor (GET /compras/pedidos/{id}/cambios-precio). */
export interface CambioPrecio { lineaId: string; productoId: string; articulo: string; unidad: string; anterior: number | null; nuevo: number; }
export interface CambiosPrecio { actualizar: boolean; cambios: CambioPrecio[]; }

/** Una línea que se está escribiendo. */
export interface LineaForm {
  clave: string;
  productoId: string;
  descripcion: string;
  referencia: string;
  cantidad: string;
  unidad: string;
  precioUnitario: string;
  /** «10», o «40+5» si el segundo se aplica a lo que queda tras el primero. */
  descuento: string;
  /** Lo que ha escrito el usuario: la propuesta del proveedor ya no lo cambia. */
  aMano: { precio?: boolean; unidad?: boolean; referencia?: boolean };
  propuesta: PropuestaCompra | null;
  /** Se está preguntando el precio de lo que hay escrito. */
  leyendo: boolean;
}

export const lineaVacia = (): LineaForm => ({
  clave: nuevaClave(), productoId: "", descripcion: "", referencia: "", cantidad: "1", unidad: "", precioUnitario: "", descuento: "", aMano: {}, propuesta: null, leyendo: false,
});

/** Los decimales de un precio de compra: 12,35 € cada mil unidades son 0,01235 € cada una. */
export const DECIMALES_PRECIO = 6;
const redondear = (n: number, decimales: number) => Math.round((n + Number.EPSILON) * 10 ** decimales) / 10 ** decimales;
const precioTexto = (n: number) => String(redondear(n, DECIMALES_PRECIO));
/** El precio de una línea, con los decimales que tenga. */
export const eurLinea = (n: number) => eurPrecio(n, DECIMALES_PRECIO);

/** Unidades en las que se puede pedir un artículo, con las unidades base que contiene cada una. */
export function unidadesDeProducto(p: ProductoCompra): { unidad: string; factor: number }[] {
  const lista = [{ unidad: p.unidad ?? "ud", factor: 1 }, ...(p.unidades ?? [])];
  if (p.unidadCompra && !lista.some((u) => mismaUnidad(u.unidad, p.unidadCompra))) lista.push({ unidad: p.unidadCompra, factor: p.factorCompra || 1 });
  return lista;
}
export const factorDeProducto = (p: ProductoCompra | undefined, unidad: string) => (p && unidadesDeProducto(p).find((u) => mismaUnidad(u.unidad, unidad))?.factor) || 1;

/** Los descuentos escritos en un campo: «10», «40+5», «7,5 %». Null si no se entienden o no van de 0 a 100. */
export function leerDescuento(texto: string): [number, number] | null {
  if (!texto.trim()) return [0, 0];
  const partes = texto.split("+").map((p) => numeroDeTexto(p));
  if (partes.length > 2 || partes.some((p) => p === null || p < 0 || p > 100)) return null;
  return [partes[0]!, partes[1] ?? 0];
}
export const textoDescuento = (uno?: number, dos?: number) => (uno || dos ? [uno || 0, dos].filter((d, i) => i === 0 || d).map((d) => String(d).replace(".", ",")).join("+") : "");

const conDescuento = (precio: number, [uno, dos]: [number, number]) => precio * (1 - uno / 100) * (1 - dos / 100);

/** Lo que suma una línea, con sus descuentos y redondeada al céntimo. */
export function importeLinea(l: LineaForm): number {
  return redondear((Number(l.cantidad) || 0) * conDescuento(Number(l.precioUnitario) || 0, leerDescuento(l.descuento) ?? [0, 0]), 2);
}

/** Elegir el artículo de una línea: con lo de su ficha mientras llega lo del proveedor. */
export function conArticulo(l: LineaForm, p: ProductoCompra | undefined): LineaForm {
  const base = { ...l, aMano: {}, propuesta: null, leyendo: false, referencia: "", descuento: "" };
  if (!p) return { ...base, productoId: "", unidad: "" };
  const unidad = p.unidadCompra ?? p.unidad ?? "";
  return { ...base, productoId: p.id, descripcion: p.nombre, unidad, precioUnitario: p.precioCompra != null ? precioTexto(p.precioCompra * factorDeProducto(p, unidad)) : "" };
}

/** Cambiar la unidad: un precio escrito a mano pasa a la nueva (1,50 € la caja de 6 son 0,25 € la botella). */
export function conUnidad(l: LineaForm, unidad: string, p: ProductoCompra | undefined): LineaForm {
  const factor = factorDeProducto(p, unidad) / factorDeProducto(p, l.unidad);
  const precioUnitario = p && l.precioUnitario !== "" && factor !== 1 ? precioTexto(Number(l.precioUnitario) * factor) : l.precioUnitario;
  return { ...l, unidad, precioUnitario, aMano: { ...l.aMano, unidad: true } };
}

/** Pone en la línea lo que propone el proveedor, menos lo que el usuario ha escrito. */
export function conPropuesta(l: LineaForm, propuesta: PropuestaCompra | null): LineaForm {
  if (!propuesta) return { ...l, propuesta, leyendo: false };
  return {
    ...l, propuesta, leyendo: false,
    unidad: l.aMano.unidad ? l.unidad : propuesta.unidad,
    referencia: l.aMano.referencia ? l.referencia : propuesta.referencia ?? "",
    ...(l.aMano.precio ? {} : { precioUnitario: precioTexto(propuesta.precio), descuento: textoDescuento(propuesta.descuento, propuesta.descuento2) }),
  };
}

/** Lo leído con el lector: suma a la línea que ya lleva el artículo en esa unidad o entra en una nueva. */
export function conLeido(lineas: LineaForm[], leido: ArticuloLeido): LineaForm[] {
  const p = leido.producto;
  const leida = leido.cantidad / (leido.factor || 1);
  const suya = lineas.findIndex((l) => l.productoId === p.id && mismaUnidad(l.unidad, leido.unidad));
  if (suya >= 0) return lineas.map((l, i) => (i === suya ? { ...l, cantidad: String((Number(l.cantidad) || 0) + leida) } : l));
  const nueva: LineaForm = {
    ...lineaVacia(), productoId: p.id, descripcion: p.nombre, cantidad: String(leida), unidad: leido.unidad, precioUnitario: precioTexto(p.precioCompra * (leido.factor || 1)), aMano: { unidad: true },
  };
  const vacia = lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  return vacia >= 0 ? lineas.map((l, i) => (i === vacia ? nueva : l)) : [...lineas, nueva];
}

/** Si lo que se pide no llega a lo que sirve el proveedor, o no es uno de sus múltiplos, lo que habría que pedirle, en su unidad. */
export function cantidadQueSirve(l: LineaForm, p: ProductoCompra | undefined): { cantidad: number; unidad: string } | null {
  const x = l.propuesta;
  const pedida = Number(l.cantidad) || 0;
  if (!x || pedida <= 0) return null;
  const enSuUnidad = redondear((pedida * factorDeProducto(p, l.unidad)) / factorDeProducto(p, x.unidadPedido), 6);
  let sirve = Math.max(enSuUnidad, x.cantidadMinima);
  if (x.multiplo > 0) sirve = Math.ceil(redondear(sirve / x.multiplo, 6)) * x.multiplo;
  return redondear(sirve, 3) === redondear(enSuUnidad, 3) ? null : { cantidad: redondear(sirve, 3), unidad: x.unidadPedido };
}

/** Cómo sirve el proveedor: «Sirve un mínimo de 10 cajas, de 5 en 5», «Sirve cajas sin partir». */
export function comoSirve(x: PropuestaCompra): string {
  const minimo = x.cantidadMinima > 0 ? `un mínimo de ${cantidadCon(x.cantidadMinima, x.unidadPedido)}` : "";
  // De 1 en 1 son enteras: no parte una caja.
  const multiplo = x.multiplo <= 0 ? "" : x.multiplo === 1 ? "sin partir" : `de ${cantidad(x.multiplo)} en ${cantidad(x.multiplo)}`;
  return `Sirve ${[minimo || unidadPara(2, x.unidadPedido), multiplo].filter(Boolean).join(minimo ? ", " : " ")}`;
}

/** Lo que se envía a la API de una línea. Lo que aún se está preguntando va sin decir: lo pone el servidor con las mismas condiciones. */
export function cuerpoLinea(l: LineaForm, n: number) {
  const descuento = leerDescuento(l.descuento);
  if (!descuento) throw new Error(`Línea ${n}: «${l.descuento.trim()}» no es un descuento válido. Indica un porcentaje, o dos con «+»: 40+5.`);
  const porDecir = l.leyendo && !l.aMano.precio;
  const sinPrecio = l.precioUnitario.trim() === "";
  return {
    productoId: l.productoId || null, descripcion: l.descripcion.trim(), cantidad: Number(l.cantidad) || 0,
    unidad: (l.leyendo && !l.aMano.unidad ? null : l.unidad) || null,
    precioUnitario: porDecir || (sinPrecio && l.productoId) ? null : Number(l.precioUnitario) || 0,
    descuento: porDecir ? null : descuento[0], descuento2: porDecir ? null : descuento[1],
    referenciaProveedor: l.leyendo && !l.aMano.referencia ? null : l.referencia.trim(),
  };
}

export interface ConsultaPrecio { productoId: string; proveedorId: string; cantidad: number; unidad: string | null; fecha: string; }

export function leerPropuesta(c: ConsultaPrecio): Promise<PropuestaCompra | null> {
  const q = new URLSearchParams({ productoId: c.productoId, cantidad: String(c.cantidad) });
  if (c.proveedorId) q.set("proveedorId", c.proveedorId);
  if (c.unidad) q.set("unidad", c.unidad);
  if (c.fecha) q.set("fecha", c.fecha);
  return api.get<PropuestaCompra>(`/compras/precio?${q}`).then((p) => (p && typeof p.precio === "number" ? p : null));
}

/** Pregunta el precio cuando cambia lo que se pide, sin preguntar por cada tecla, y descarta las respuestas atrasadas. */
export function usePropuestaCompra(consulta: ConsultaPrecio | null, onPropuesta: (p: PropuestaCompra | null) => void, onLeyendo?: () => void) {
  const clave = consulta && JSON.stringify(consulta);
  useEffect(() => {
    if (!consulta) return;
    let vigente = true;
    onLeyendo?.();
    const espera = setTimeout(() => {
      leerPropuesta(consulta).catch(() => null).then((p) => vigente && onPropuesta(p));
    }, 200);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
    // Solo cuando cambia lo que se pregunta.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [clave]);
}

/** Los precios del pedido que cambian respecto a los del proveedor, al abrir la recepción. */
export function useCambiosPrecio(pedidoId: string): CambiosPrecio | null {
  const [cambios, setCambios] = useState<CambiosPrecio | null>(null);
  useEffect(() => {
    let vigente = true;
    api.get<CambiosPrecio>(`/compras/pedidos/${pedidoId}/cambios-precio`).then((c) => vigente && Array.isArray(c?.cambios) && setCambios(c)).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [pedidoId]);
  return cambios;
}
