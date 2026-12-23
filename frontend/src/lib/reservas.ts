// Las reservas de existencias y la consulta de existencias: tipos de la API y cómo se leen.
import { cantidad, fecha } from "./format";
import type { Hueco } from "./movimientosStock";
import { cantidadCon } from "./unidades";

export type EstadoReserva = "Activa" | "Vencida" | "Servida" | "Liberada";
/** Respuesta de GET /inventario/reservas. */
export interface Reserva {
  id: string;
  productoId: string;
  codigo: string | null;
  articulo: string | null;
  unidad: string | null;
  almacenId: string;
  almacenNombre: string;
  ubicacionId: string | null;
  ubicacion: string | null;
  lote: string | null;
  loteId: string | null;
  caducidad: string | null;
  /** Lo que queda reservado. */
  cantidad: number;
  servido: number;
  /** Lo que ya no hay para ella: su lote o su almacén se han quedado cortos. */
  sinCubrir: number;
  origenTipo: string;
  origenId: string | null;
  /** El número del pedido o para qué es. */
  referencia: string | null;
  clienteId: string | null;
  cliente: string | null;
  observaciones: string | null;
  estado: EstadoReserva;
  venceEl: string | null;
  creadoEn: string;
  usuario: string | null;
  resueltaEn: string | null;
  resueltaPorNombre: string | null;
  /** La salida de almacén con la que se entregó. */
  documentoId: string | null;
}
export interface ListaReservas { reservas: Reserva[]; hayMas: boolean }

export type FiltroEstado = "Pendiente" | EstadoReserva | "";
export const ESTADOS_FILTRO: { valor: FiltroEstado; nombre: string }[] = [
  { valor: "Pendiente", nombre: "Pendientes" }, { valor: "Activa", nombre: "Vigentes" }, { valor: "Vencida", nombre: "Vencidas" }, { valor: "Servida", nombre: "Entregadas" }, { valor: "Liberada", nombre: "Liberadas" },
  { valor: "", nombre: "Todas" },
];

/** La de un pedido de venta sale con su albarán; las demás se entregan desde aquí. */
export const esDePedido = (r: Pick<Reserva, "origenTipo">) => r.origenTipo === "PedidoVenta";
export const pendiente = (r: Pick<Reserva, "estado">) => r.estado === "Activa" || r.estado === "Vencida";
export const paraQue = (r: Pick<Reserva, "referencia" | "origenTipo">) => r.referencia ?? (esDePedido(r) ? "Un pedido de venta" : "");
/** «Central · A-01», y el lote aparte. */
export const dondeEsta = (r: Pick<Reserva, "almacenNombre" | "ubicacion">) => [r.almacenNombre, r.ubicacion].filter(Boolean).join(" · ");

export function estadoReserva(r: Reserva): { nombre: string; clase: string; detalle?: string } {
  if (r.estado === "Vencida") return { nombre: "Vencida", clase: "err", detalle: "Ya no aparta nada" };
  if (r.estado === "Servida") return { nombre: "Entregada", clase: "ok" };
  if (r.estado === "Liberada") return { nombre: "Liberada", clase: "" };
  if (r.sinCubrir > 0) return { nombre: r.sinCubrir >= r.cantidad ? "Sin mercancía" : `Faltan ${cantidad(r.sinCubrir)}`, clase: "warn", detalle: "Lo que se reservó ha salido por otro lado" };
  return { nombre: "Vigente", clase: "info" };
}

/** «12 cajas de Naranja»: para preguntar o contar lo hecho. */
export const queReserva = (r: Pick<Reserva, "cantidad" | "unidad" | "articulo" | "codigo">) => `${cantidadCon(r.cantidad, r.unidad)} de ${r.articulo ?? r.codigo ?? "este artículo"}`;

/** Cuánto se le puede dar a una reserva de un sitio: lo que hay, menos lo que otras tienen apartado de ahí. Lo suyo cuenta como libre. */
export const libreEn = (h: Pick<Hueco, "cantidad" | "apartado">, suyo = 0) => Math.max(0, Math.round((h.cantidad - (h.apartado ?? 0) + suyo) * 1000) / 1000);

// ---------------------------------------------------------------------------- Existencias

export type DetalleExistencias = "Articulo" | "Almacen" | "Sitio";
export type CualesExistencias = "ConExistencias" | "Todas" | "SinExistencias" | "SinDisponible" | "Negativas" | "BajoMinimo" | "Faltara";
export const CUALES: { valor: CualesExistencias; nombre: string }[] = [
  { valor: "ConExistencias", nombre: "Lo que hay" }, { valor: "Todas", nombre: "Todos los artículos" }, { valor: "SinExistencias", nombre: "Agotados" }, { valor: "SinDisponible", nombre: "Sin nada disponible" },
  { valor: "BajoMinimo", nombre: "Por debajo del mínimo" }, { valor: "Faltara", nombre: "Faltará para lo pedido" }, { valor: "Negativas", nombre: "En negativo" },
];

/** Un renglón de GET /inventario/existencias: de un artículo, de uno en un almacén o de uno en un sitio. */
export interface RenglonExistencias {
  productoId: string;
  codigo: string | null;
  articulo: string;
  unidad: string;
  familia: string | null;
  almacenId: string | null;
  almacen: string | null;
  ubicacionId: string | null;
  ubicacion: string | null;
  lote: string | null;
  loteId: string | null;
  caducidad: string | null;
  estado: Hueco["estado"] | null;
  retenido: string | null;
  fisico: number;
  reservado: number;
  noServible: number;
  disponible: number;
  porServir: number;
  paraFabricar: number;
  porRecibir: number;
  enFabricacion: number;
  enTraspaso: number;
  previsto: number;
  minimo: number | null;
  coste: number | null;
  valor: number | null;
}
export interface Existencias { fecha: string; detalle: DetalleExistencias; filtros: string[]; filas: RenglonExistencias[]; valor: number; hayMas: boolean }

export type ClasePrevision = "PedidoCompra" | "PedidoVenta" | "Fabricacion" | "ComponenteFabricacion" | "Traspaso";
export const CLASES_PREVISION: Record<ClasePrevision, string> = {
  PedidoCompra: "Pedido de compra", PedidoVenta: "Pedido de venta", Fabricacion: "Se fabrica", ComponenteFabricacion: "Para fabricar", Traspaso: "Traspaso",
};
/** Respuesta de GET /inventario/prevision/{id}. */
export interface PrevisionArticulo {
  servible: number;
  reservadoAMano: number;
  porServir: number;
  paraFabricar: number;
  porRecibir: number;
  enFabricacion: number;
  enTraspaso: number;
  previsto: number;
  documentos: { clase: ClasePrevision; documentoId: string; numero: string; fecha: string; tercero: string | null; almacen: string | null; cantidad: number; reservado: number; queda: number }[];
}

/** De dónde sale el previsto: «hay 12; llegan 5; salen 20». */
export function cuentaPrevista(p: Pick<PrevisionArticulo, "servible" | "reservadoAMano" | "porServir" | "paraFabricar" | "porRecibir" | "enFabricacion" | "enTraspaso">, unidad?: string | null): string {
  const partes: [number, string][] = [
    [p.porRecibir, "por recibir"], [p.enFabricacion, "en fabricación"], [p.enTraspaso, "de camino"], [-p.porServir, "pedidos por clientes"], [-p.paraFabricar, "para fabricar"], [-p.reservadoAMano, "en otras reservas"],
  ];
  return [`${cantidadCon(p.servible, unidad)} para servir`, ...partes.filter(([n]) => n !== 0).map(([n, que]) => `${n > 0 ? "+" : "−"} ${cantidad(Math.abs(n))} ${que}`)].join(" ");
}

/** «caduca el 03/01/2027», o en pasado. */
export const textoCaducidad = (dia: string, estado?: string | null) => `${estado === "Caducado" ? "Caducó" : "Caduca"} el ${fecha(dia)}`;
