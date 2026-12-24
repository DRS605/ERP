// El precio de cada línea de un documento de venta: el que le toca al cliente ese día por esa cantidad, salvo que se cambie a mano.
import { useEffect, type Dispatch, type SetStateAction } from "react";
import { api } from "./cliente";
import { EN_EUROS, monedaParaCalcular, type MonedaEnUso } from "./moneda";
import { useToast } from "./toast";
import type { PrecioResuelto } from "./tarifas";

export interface PrecioDeLinea {
  productoId: string;
  cantidad: number;
  /** Null: se entrega sin precio y se le pondrá después. */
  precioUnitario: number | null;
  descuento: number;
  /** Lleva el precio que se acordó en su pedido o en su presupuesto, o el que ya tenía: no sigue a la tarifa. */
  fijado?: boolean;
  /** El precio o el descuento los ha puesto una persona: se respetan aunque cambien el cliente, la cantidad o la fecha. */
  aMano?: boolean;
  /** El precio que le toca. */
  tarifa?: PrecioResuelto;
  /** El que ya tenía el documento que se está cambiando: vale aunque su tarifa no deje poner otro. */
  acordado?: { precio: number | null; descuento: number };
  descripcion?: string;
  /** Nuestro nombre del artículo, al ponerlo en la línea. */
  nombreArticulo?: string;
}

const neto = (precio: number, descuento: number) => precio * (1 - descuento / 100);

/** Si la línea lleva el precio que le toca, aunque esté escrito de otra forma (con el descuento aparte o ya quitado). */
export const llevaElSuyo = (l: PrecioDeLinea, t: PrecioResuelto): boolean =>
  Math.abs(neto(Number(l.precioUnitario) || 0, Number(l.descuento) || 0) - neto(t.precioSinDescuento, t.descuentoPorcentaje)) <= 0.0001;

/** La línea con el precio que le toca. */
export const conElSuyo = <L extends PrecioDeLinea>(l: L, t: PrecioResuelto): L =>
  ({ ...l, tarifa: t, aMano: false, acordado: undefined, precioUnitario: t.precioSinDescuento, descuento: t.descuentoPorcentaje });

function conTarifa<L extends PrecioDeLinea>(l: L, t: PrecioResuelto): L {
  const elAcordado = l.acordado !== undefined && l.acordado.precio === l.precioUnitario && l.acordado.descuento === l.descuento;
  return l.aMano && !llevaElSuyo(l, t) && (t.permiteCambiar || elAcordado) ? { ...l, tarifa: t } : conElSuyo(l, t);
}

/** La línea con el nombre que le da el cliente al artículo, si no se ha escrito otra cosa. */
function conNombre<L extends PrecioDeLinea>(l: L, t: PrecioResuelto): L {
  const propuestas = [l.nombreArticulo, l.tarifa?.delCliente?.nombre];
  if (!l.nombreArticulo || !propuestas.includes(l.descripcion)) return l;
  return { ...l, descripcion: t.delCliente?.nombre ?? l.nombreArticulo };
}

interface LineaPedida { productoId: string; cantidad: number }
/** Las líneas con los precios recibidos. Las que han cambiado mientras se pedían se quedan como están: vendrán en la siguiente. */
export const conPrecios = <L extends PrecioDeLinea>(lineas: L[], pedidas: LineaPedida[], precios: PrecioResuelto[]): L[] =>
  lineas.map((l) => {
    const i = pedidas.findIndex((p) => p.productoId === l.productoId && p.cantidad === Number(l.cantidad));
    return l.fijado || i < 0 || i >= precios.length ? l : conTarifa(conNombre(l, precios[i]), precios[i]);
  });

/**
 * Pone a cada línea con artículo su precio y su descuento, y los vuelve a pedir cuando cambian el artículo, la cantidad, el cliente
 * o la fecha.
 * @param facturarAId Quién lo paga: de él depende que el impuesto de los envases vaya aparte.
 * @param moneda En la que está el documento: los precios llegan en ella. Sin saber su cambio no se piden.
 */
export function usePreciosVenta<L extends PrecioDeLinea>(lineas: L[], cambiar: Dispatch<SetStateAction<L[]>>, clienteId: string, fecha: string, facturarAId?: string,
  moneda: MonedaEnUso = EN_EUROS) {
  const toast = useToast();
  const clave = JSON.stringify(lineas.filter((l) => l.productoId && !l.fijado && Number(l.cantidad) > 0).map((l) => ({ productoId: l.productoId, cantidad: Number(l.cantidad) })));
  const enCual = moneda.aplicado === null ? "" : JSON.stringify(monedaParaCalcular(moneda));
  useEffect(() => {
    const pedidas = JSON.parse(clave) as LineaPedida[];
    if (pedidas.length === 0 || !enCual) return;
    let vigente = true;
    const espera = setTimeout(() => {
      api.post<PrecioResuelto[]>("/precios-venta", { clienteId: clienteId || null, facturarAId, fecha: fecha || null, ...JSON.parse(enCual), lineas: pedidas })
        .then((precios) => { if (vigente) cambiar((ls) => conPrecios(ls, pedidas, precios)); })
        .catch((e: Error) => { if (vigente) toast(`No se han podido leer los precios del cliente: ${e.message}`, "err"); });
    }, 150);
    return () => { vigente = false; clearTimeout(espera); };
  }, [clave, clienteId, fecha, facturarAId, enCual, cambiar, toast]);
}
