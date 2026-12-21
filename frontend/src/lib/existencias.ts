// Regularización de existencias: lo que valen a una fecha, cuenta por cuenta, y el histórico de las contabilizadas.

export interface LineaExistencias {
  cuenta: string;
  nombre: string;
  cuentaVariacion: string;
  nombreVariacion: string;
  /** Saldo en libros antes de regularizar. */
  inicial: number;
  /** Lo que valen sus artículos con el método de la empresa. */
  calculado: number;
  /** Lo que queda en libros. */
  final: number;
  articulos: number;
}
export interface ArticuloValorado {
  productoId: string;
  referencia: string | null;
  nombre: string;
  cantidad: number;
  costeUnitario: number;
  valor: number;
  cuenta: string;
}
export interface PrevisionExistencias {
  fecha: string;
  metodo: string;
  inicial: number;
  final: number;
  lineas: LineaExistencias[];
  articulos: ArticuloValorado[];
  avisos: string[];
  /** Por qué no se puede contabilizar a esa fecha; null si se puede. */
  impedimento: string | null;
}
export interface Regularizacion {
  id: string;
  fecha: string;
  metodo: string;
  inicial: number;
  final: number;
  estado: "Contabilizada" | "Anulada";
  asientoNumero: number;
  anulacionNumero: number | null;
}
export interface DetalleRegularizacion {
  regularizacion: Regularizacion;
  lineas: LineaExistencias[];
  articulos: ArticuloValorado[];
}

const METODOS: Record<string, string> = { Estandar: "precio estándar", UltimaCompra: "última compra", Pmp: "precio medio ponderado", Fifo: "FIFO" };
export const nombreMetodo = (metodo: string) => METODOS[metodo] ?? metodo;

/** El último día del mes anterior: lo normal es regularizar meses ya terminados. */
export function finDeMesAnterior(hoy = new Date()): string {
  const d = new Date(Date.UTC(hoy.getFullYear(), hoy.getMonth(), 0));
  return d.toISOString().slice(0, 10);
}

/** Por qué un artículo sale con valor 0. */
export const motivoSinValor = (a: ArticuloValorado) => (a.cantidad < 0 ? "Stock negativo: no se valora" : a.valor === 0 ? "Sin coste" : "");
