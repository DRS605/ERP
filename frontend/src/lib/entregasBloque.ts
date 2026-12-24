// Entregar pedidos en bloque: la propuesta de la API, qué se pide y cómo se dice en pantalla.
import { hoyIso } from "./hoy";

export type QueSeEntrega = "LoQueHay" | "SoloCompletos" | "Todo";

/** Cuánto se entrega según lo que hay en el almacén. */
export const QUE_SE_ENTREGA: { valor: QueSeEntrega; nombre: string }[] = [
  { valor: "LoQueHay", nombre: "Existencias disponibles de cada pedido" },
  { valor: "SoloCompletos", nombre: "Solo los pedidos completos" },
  { valor: "Todo", nombre: "Cantidad completa, sin comprobar existencias" },
];

export interface PedidoAEntregar { id: string; numeroCompleto: string; fecha: string; fechaEntrega: string | null; entera: boolean; referencia?: string | null }
export interface LineaAEntregar {
  pedidoId: string;
  lineaPedidoId: string;
  productoId: string | null;
  codigo: string | null;
  descripcion: string;
  unidad: string | null;
  pendiente: number;
  /** Lo que se le puede dar. Null: no sale del almacén. */
  hay: number | null;
  cantidad: number;
  base: number;
}
export interface EntregaPropuesta {
  clave: string;
  clienteId: string;
  clienteNombre: string;
  /** El cliente al que se factura, si es otro. */
  facturarANombre?: string | null;
  destino: string | null;
  almacen: string | null;
  transportista: string | null;
  pedidos: PedidoAEntregar[];
  lineas: LineaAEntregar[];
  /** En euros. */
  base: number;
  /** En la moneda de sus pedidos, si es otra. */
  divisa?: string;
  baseDivisa?: number | null;
  kilos: number | null;
  /** Lleva algo cuya ficha no dice lo que pesa. */
  sinPeso: boolean;
  avisos: string[];
  /** Lo que se envía tal cual para hacer el albarán. */
  peticion: unknown;
}
export interface PedidoFuera { id: string; numeroCompleto: string; fecha: string; fechaEntrega: string | null; clienteNombre: string; motivo: string; elegido: boolean }
export interface PropuestaEntregas { fecha: string; entregas: EntregaPropuesta[]; fuera: PedidoFuera[]; masTarde: number; sinPreparar: number }

/** Cómo ha ido uno de los albaranes de un bloque. */
export interface AlbaranDeBloque { albaranId: string | null; numeroCompleto: string | null; base: number | null; error: string | null; codigoError: string | null }

/** Cuántos se piden a la vez: pocos, para ver por dónde va y poder parar. */
export const DE_CADA_VEZ = 5;

export interface FiltrosEntregas {
  fecha: string;
  hasta: string;
  clienteId: string;
  tipoCliente: string;
  zonaId: string;
  comercialId: string;
  almacenId: string;
  transportistaId: string;
  entregar: QueSeEntrega;
  juntar: boolean;
}
export const filtrosEntregas = (): FiltrosEntregas => ({
  fecha: hoyIso(), hasta: "", clienteId: "", tipoCliente: "", zonaId: "", comercialId: "", almacenId: "", transportistaId: "", entregar: "LoQueHay", juntar: false,
});

/** Lo que se quiere entregar de algunas líneas, por su identificador, y de qué pedido son. */
export type Cantidades = Record<string, { pedidoId: string; cantidad: number }>;

/**
 * Lo que se envía para preparar los albaranes: lo que no se elige va a null.
 * @param pedidos Solo estos, elegidos en otra pantalla. Vacío = todos los pendientes.
 */
export const cuerpoEntregas = (f: FiltrosEntregas, pedidosFuera: string[], cantidades: Cantidades, pedidos: string[] = []) => ({
  ...Object.fromEntries(Object.entries(f).map(([clave, valor]) => [clave, valor === "" ? null : valor])),
  pedidosFuera: pedidosFuera.length > 0 ? pedidosFuera : null,
  ...(pedidos.length > 0 ? { pedidos } : {}),
  cantidades: Object.keys(cantidades).length > 0 ? Object.entries(cantidades).map(([lineaPedidoId, c]) => ({ lineaPedidoId, cantidad: c.cantidad })) : null,
});

/** El día más próximo de los pedidos de una entrega que lo tienen acordado, si lo hay. */
export const primeraEntrega = (e: EntregaPropuesta) => e.pedidos.map((p) => p.fechaEntrega).filter((f): f is string => f !== null).sort()[0] ?? null;

/** Se le va a entregar menos de lo que tiene pendiente. */
export const vaEnParte = (e: EntregaPropuesta) => e.pedidos.some((p) => !p.entera);
