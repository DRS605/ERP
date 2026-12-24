// Lo que valen las existencias, lo que entra y sale de ellas y lo que rotan: tipos de la API y cómo se cuentan.
import { anioActual, hoyIso } from "./hoy";
import { rutaOrigen } from "./documentosAlmacen";

/** Una cantidad y lo que vale. Lo que sale, en negativo. */
export interface Movido { cantidad: number; importe: number }

export type ClaseMovimiento = "Compra" | "Fabricado" | "OtraEntrada" | "Venta" | "Componente" | "Consumo" | "Baja" | "Regularizacion" | "TraspasoEntrada" | "TraspasoSalida";
const CLASES: Record<ClaseMovimiento, string> = {
  Compra: "Compra", Fabricado: "Fabricado", OtraEntrada: "Otra entrada", Venta: "Venta", Componente: "Consumido en fabricación", Consumo: "Consumo interno", Baja: "Baja", Regularizacion: "Regularización",
  TraspasoEntrada: "Traspaso desde otro almacén", TraspasoSalida: "Traspaso a otro almacén",
};
/** Lo que entra con una clase de salida, o al revés, es que se devuelve o se deshace. */
export function nombreClase(l: Pick<LineaKardex, "clase" | "cantidad">): string {
  if (l.clase === "Venta" && l.cantidad > 0) return "Devolución de cliente";
  if (l.clase === "Compra" && l.cantidad < 0) return "Devolución a proveedor";
  return CLASES[l.clase] ?? l.clase;
}

// ------------------------------------------------------------------ Kardex
export interface LineaKardex {
  id: string;
  fecha: string;
  clase: ClaseMovimiento;
  almacenId: string;
  almacen: string | null;
  ubicacion: string | null;
  lote: string | null;
  motivo: string | null;
  referencia: string | null;
  usuario: string | null;
  origenTipo: string | null;
  origenId: string | null;
  cantidad: number;
  /** A cuánto va cada unidad, con el método de la empresa. */
  coste: number;
  importe: number;
  /** Lo que queda después, y lo que vale. */
  saldo: number;
  valor: number;
}
/** Respuesta de GET /inventario/kardex/{id}. */
export interface Kardex {
  desde: string | null;
  hasta: string | null;
  metodo: string;
  saldoInicial: number;
  valorInicial: number;
  entradas: Movido;
  salidas: Movido;
  cambioDeValor: number;
  saldoFinal: number;
  valorFinal: number;
  lineas: LineaKardex[];
}
export interface FiltrosKardex { desde: string; hasta: string; almacenId: string; lote: string }
/** El documento del que sale una línea; null si no tiene ficha propia. */
export const rutaLinea = (l: LineaKardex) => rutaOrigen({ origenTipo: l.origenTipo, origenId: l.origenId });

// ------------------------------------------------------------------ Valoración
export type DetalleValoracion = "Articulo" | "ArticuloAlmacen" | "Sitio" | "Familia" | "Almacen";
export const DETALLES_VALORACION: [DetalleValoracion, string][] = [
  ["Articulo", "Por artículo"], ["ArticuloAlmacen", "Por artículo y almacén"], ["Sitio", "Por ubicación y lote"], ["Familia", "Por familia"], ["Almacen", "Por almacén"],
];
export interface RenglonValoracion {
  /** Null = el renglón es de una familia o de un almacén. */
  productoId: string | null;
  codigo: string | null;
  nombre: string;
  familia: string | null;
  unidad: string | null;
  almacen: string | null;
  ubicacion: string | null;
  lote: string | null;
  loteId: string | null;
  caducidad: string | null;
  cantidad: number | null;
  coste: number | null;
  valor: number;
  /** A cuánto entró ese lote. */
  costeLote: number | null;
  /** Parte del total. */
  porcentaje: number;
  articulos: number;
}
export interface ValoracionAlmacen { fecha: string; metodo: string; detalle: DetalleValoracion; filtros: string[]; filas: RenglonValoracion[]; valor: number; articulos: number; negativos: number; sinCoste: number }

// ------------------------------------------------------------------ Entradas y salidas
export type ColumnaMovido = "compras" | "fabricado" | "otrasEntradas" | "ventas" | "componentes" | "consumos" | "bajas" | "regularizaciones" | "traspasos";
/** En el orden en que se leen, con su nombre. */
export const COLUMNAS_MOVIDO: [ColumnaMovido, string][] = [
  ["compras", "Compras"], ["fabricado", "Fabricado"], ["otrasEntradas", "Otras entradas"], ["ventas", "Ventas"], ["componentes", "En fabricar"], ["consumos", "Consumos"], ["bajas", "Bajas"],
  ["regularizaciones", "Regularizado"], ["traspasos", "Traspasos"],
];
export type RenglonMovimientos = Record<ColumnaMovido | "inicial" | "final", Movido> & {
  /** Null = es de una familia: solo valen los importes. */
  productoId: string | null;
  codigo: string | null;
  nombre: string;
  familia: string | null;
  unidad: string | null;
  articulos: number;
  /** Lo que ha cambiado el valor de lo que ya había, porque se compró a otro precio. */
  cambioDeValor: number;
};
export interface MovimientosDePeriodo { desde: string; hasta: string; metodo: string; filtros: string[]; filas: RenglonMovimientos[]; total: RenglonMovimientos }

/** Lo que entró y lo que salió, sumado de todas sus columnas. */
export function entradoYSalido(r: RenglonMovimientos): { entradas: number; salidas: number } {
  const importes = COLUMNAS_MOVIDO.map(([clave]) => r[clave].importe);
  return { entradas: importes.filter((i) => i > 0).reduce((t, i) => t + i, 0), salidas: importes.filter((i) => i < 0).reduce((t, i) => t + i, 0) };
}

// ------------------------------------------------------------------ Rotación
export interface RenglonRotacion {
  productoId: string;
  codigo: string | null;
  articulo: string;
  familia: string | null;
  unidad: string;
  hay: number;
  valor: number;
  medio: number;
  valorMedio: number;
  salidas: number;
  costeSalidas: number;
  /** Los días contados: desde el primero del periodo en que lo hubo. */
  dias: number;
  /** Veces al año. Null si no ha habido existencias o se han contado pocos días. */
  rotacion: number | null;
  /** Días para los que hay. Null si no ha salido nada o se han contado pocos días. */
  cobertura: number | null;
  ultimaEntrada: string | null;
  ultimaSalida: string | null;
  diasParado: number | null;
}
/** Con menos días contados no se dice lo que rotaría en un año. */
export const DIAS_MINIMOS = 15;
export interface RotacionAlmacen { desde: string; hasta: string; metodo: string; filtros: string[]; filas: RenglonRotacion[]; valor: number; valorMedio: number; costeSalidas: number; rotacion: number | null; sinSalidas: number }
/** Días sin salir por los que se puede filtrar. */
export const PARADOS: [string, string][] = [["30", "Más de un mes sin movimiento"], ["90", "Más de tres meses sin movimiento"], ["180", "Más de seis meses sin movimiento"], ["365", "Más de un año sin movimiento"]];

/** Lo que va de año, que es como empiezan los informes de un periodo. */
export const esteAnio = () => ({ desde: `${anioActual()}-01-01`, hasta: hoyIso() });

/** Respuesta de POST /inventario/existencias/negativas/preparar: un borrador por almacén. */
export interface NegativosPreparados { documentoId: string; almacenId: string; almacen: string; negativos: number; lineas: number }
