// Existencias y movimientos de almacén, y los consumos internos.
import type { Dispatch, SetStateAction } from "react";
import type { OrdenSalidaLote, SeguimientoArticulo } from "./articulos";
import type { ArticuloLeido } from "./codigosBarras";
import { cantidad, fecha } from "./format";
import { cantidadCon } from "./unidades";

export interface Almacen {
  id: string;
  codigo: string;
  nombre: string;
  activo: boolean;
  tipo?: "Propio" | "Deposito" | "Movil" | "Transito";
  bloqueado?: boolean;
  motivoBloqueo?: string | null;
  /** El de la empresa: adonde va, y de donde sale, lo que no dice almacén. */
  esPrincipal?: boolean;
  sirveVentas?: boolean;
}
export interface ArticuloStock {
  id: string;
  referencia: string;
  nombre: string;
  unidad?: string;
  controlarStock?: boolean;
  seguimiento?: SeguimientoArticulo;
  vidaUtilDias?: number | null;
  diasMinimosVida?: number | null;
  salidaLotes?: OrdenSalidaLote;
}

export interface Ubicacion { id: string; almacenId: string; codigo: string; nombre: string | null; activa?: boolean; bloqueada?: boolean }
/** Donde se puede guardar algo: ni de baja ni bloqueada. */
export const ubicacionesDeEntrada = <U extends Ubicacion>(lista: U[]) => lista.filter((u) => u.activa !== false && !u.bloqueada);
export const nombreUbicacion = (u: Pick<Ubicacion, "codigo" | "nombre">) => (u.nombre && u.nombre !== u.codigo ? `${u.codigo} · ${u.nombre}` : u.codigo);

/** Lo que hay de un artículo en una ubicación y un lote de un almacén. */
export interface Hueco {
  ubicacionId: string | null;
  ubicacion: string | null;
  lote: string | null;
  caducidad: string | null;
  /** Cuándo entró el lote por primera vez. */
  entrada: string | null;
  cantidad: number;
  estado: "Servible" | "PocaVida" | "Caducado" | "Retenido" | "FueraDeVentas";
  /** Por qué no se sirve: su almacén o su ubicación están bloqueados, o es de cuarentena. */
  retenido?: string | null;
  /** La ficha del lote. */
  loteId?: string | null;
  /** Lo reservado justo de aquí: con su lote o su ubicación. */
  apartado?: number;
}
export interface DisponibilidadAlmacen {
  almacenId: string;
  almacenNombre: string;
  fisico: number;
  reservado: number;
  disponible: number;
  noServible: number;
  /** En el orden en que sale; lo que no se sirve, al final. */
  huecos: Hueco[] | null;
}
/** Respuesta de GET /inventario/disponibilidad/{id}. */
export interface DisponibilidadArticulo { fisicoTotal: number; reservadoTotal: number; disponibleTotal: number; porAlmacen: DisponibilidadAlmacen[] }

export const ESTADO_HUECO: Record<Hueco["estado"], string> = { Servible: "", PocaVida: "Vida útil baja", Caducado: "Caducado", Retenido: "Bloqueado", FueraDeVentas: "Sin venta a clientes" };
export const claveHueco = (h: Pick<Hueco, "ubicacionId" | "lote">) => `${h.ubicacionId ?? ""}|${h.lote ?? ""}`;
/** Un hueco para elegirlo: «A-01 · lote L-22, caduca 03/01/2027: 40 kg». */
export const describirHueco = (h: Hueco, unidad?: string | null) =>
  `${[h.ubicacion ?? (h.lote ? "" : "Sin ubicación"), h.lote && `lote ${h.lote}`].filter(Boolean).join(" · ")}${h.caducidad ? `, ${h.estado === "Caducado" ? "caducó" : "caduca"} ${fecha(h.caducidad)}` : ""}${h.retenido ? `, ${h.retenido}` : ""}: ${cantidadCon(h.cantidad, unidad)}${h.apartado ? `, ${cantidad(h.apartado)} en reservas` : ""}`;

/** Nombre legible de cada tipo de movimiento del libro de existencias. */
export const TIPO_MOVIMIENTO: Record<string, string> = {
  Entrada: "Entrada", Salida: "Salida", Ajuste: "Ajuste", TraspasoSalida: "Traspaso (salida)", TraspasoEntrada: "Traspaso (entrada)",
  Consumo: "Consumo", Venta: "Venta", DevolucionVenta: "Devolución de venta", DevolucionCompra: "Devolución a proveedor",
};
/** Un consumo en positivo es lo que vuelve al anularlo. */
export const nombreMovimiento = (m: { tipo: string; cantidad: number }) => (m.tipo === "Consumo" && m.cantidad > 0 ? "Consumo anulado" : TIPO_MOVIMIENTO[m.tipo] ?? m.tipo);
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
  /** El documento de almacén del que es: se anula con él. */
  documentoId?: string | null;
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
