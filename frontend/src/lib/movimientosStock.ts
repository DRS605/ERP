// Existencias y movimientos de almacén, y los consumos internos.
import type { Dispatch, SetStateAction } from "react";
import type { SeguimientoArticulo } from "./articulos";
import type { ArticuloLeido } from "./codigosBarras";
import { cantidadCon } from "./unidades";

export interface Almacen { id: string; codigo: string; nombre: string; activo: boolean; }
export interface ArticuloStock {
  id: string;
  referencia: string;
  nombre: string;
  unidad?: string;
  controlarStock?: boolean;
  seguimiento?: SeguimientoArticulo;
  vidaUtilDias?: number | null;
  diasMinimosVida?: number | null;
}
export interface Existencia {
  productoId: string;
  almacenId: string;
  almacenNombre: string;
  ubicacionId: string | null;
  ubicacionCodigo: string | null;
  cantidad: number;
  lote: string | null;
}

/** Un consumo interno: lo que salió del almacén para gastarlo la propia empresa. */
export interface Consumo {
  id: string;
  fecha: string;
  productoId: string;
  articuloReferencia: string | null;
  articulo: string;
  unidad: string | null;
  almacenId: string;
  almacen: string;
  lote: string | null;
  cantidad: number;
  costeUnitario: number;
  importe: number;
  centroCosteId: string | null;
  centroCoste: string | null;
  proyectoId: string | null;
  proyecto: string | null;
  motivo: string | null;
  referencia: string | null;
  /** Día en que volvió al almacén; null si no se ha anulado. */
  anuladoEl: string | null;
}
export interface DestinosConsumo { centros: { id: string; nombre: string }[]; proyectos: { id: string; nombre: string }[] }
/** Lo que cuesta sacar una cantidad con el método de valoración de la empresa. */
/** A qué coste sale una cantidad y, si el artículo tiene centro de coste por defecto, cuál. */
export interface CosteSalida { metodo: string; cantidad: number; costeUnitario: number; importe: number; centroCosteId?: string | null }

/** Una existencia para elegirla: «General · A-01 · lote L-22: 40 kg». */
export const describirExistencia = (e: Existencia, unidad?: string | null) =>
  `${[e.almacenNombre, e.ubicacionCodigo, e.lote && `lote ${e.lote}`].filter(Boolean).join(" · ")}: ${cantidadCon(e.cantidad, unidad)}`;
export const claveExistencia = (e: Existencia) => [e.almacenId, e.ubicacionId ?? "", e.lote ?? ""].join("|");

/** Al leer un código: pone su artículo y su lote, y suma la cantidad si ya era ese (cada caja leída suma sus unidades). */
export function sumarLeido<F extends { productoId: string; cantidad: string; lote: string }>(setForm: Dispatch<SetStateAction<F>>) {
  return (l: ArticuloLeido) =>
    setForm((f) => {
      const mismo = f.productoId === l.producto.id;
      const lote = (l.producto.seguimiento === "Serie" ? l.serie ?? l.lote : l.lote) ?? (mismo ? f.lote : "");
      return { ...f, productoId: l.producto.id, lote, cantidad: String((mismo && lote === f.lote ? Number(f.cantidad) || 0 : 0) + l.cantidad) };
    });
}
