import type { SeguimientoArticulo } from "./articulos";
import { mismaUnidad } from "./unidades";

// Etiquetas de artículos con su código de barras (A8c): en hojas adhesivas o en rollo.

export interface FormatoEtiqueta {
  codigo: string;
  nombre: string;
  columnas: number;
  filas: number;
  ancho: number;
  alto: number;
  porHoja: number;
  /** De una impresora de etiquetas: sale una por hoja. */
  esRollo: boolean;
}

export type PrecioEnEtiqueta = "Ninguno" | "ConIva" | "SinIva";

export interface OpcionesEtiquetasArticulos {
  /** El de una hoja o un rollo, o «rollo-60x35» para uno de otra medida. */
  formato: string;
  /** En qué etiqueta de la primera hoja se empieza. */
  posicion: number;
  nombre: boolean;
  codigo: boolean;
  codigoBarras: boolean;
  /** Los que no tienen código de barras llevan su código en barras. */
  codigoSiFalta: boolean;
  marca: boolean;
  precio: PrecioEnEtiqueta;
  /** Vacío: el de venta normal. */
  tarifaId: string;
  precioPorKilo: boolean;
}

export interface UnidadParaEtiquetar { unidad: string; factor: number; codigoBarras: string | null }

/** Un artículo elegido (POST /productos/etiquetas/articulos): de uno con variantes vienen sus variantes. */
export interface ArticuloParaEtiquetar {
  id: string;
  codigo: string | null;
  nombre: string;
  stock: number;
  seguimiento: SeguimientoArticulo;
  /** La suya, la primera. */
  unidades: UnidadParaEtiquetar[];
}

/** Lo que se quiere etiquetar cuando ya se sabe: la caja, el lote que acaba de llegar… */
export interface EtiquetaPedida {
  productoId: string;
  unidad?: string | null;
  copias?: number;
  /** Las unidades del artículo que lleva la suya: si ya no se maneja en ella, se etiqueta cada una. */
  factor?: number;
  lote?: string | null;
  caducidad?: string | null;
}

export interface FilaEtiqueta { clave: number; articulo: ArticuloParaEtiquetar; unidad: string; copias: string; lote: string; caducidad: string }

export interface EtiquetasPrevistas { etiquetas: number; hojas: number; avisos: string[]; muestra: string | null }

export const MAXIMO_ETIQUETAS = 5000;

const INICIALES: OpcionesEtiquetasArticulos = {
  formato: "70x37", posicion: 1, nombre: true, codigo: true, codigoBarras: true, codigoSiFalta: true, marca: false, precio: "ConIva", tarifaId: "", precioPorKilo: false,
};

// La hoja o el rollo que hay en la impresora no cambia de un día a otro: se recuerda en este navegador.
const RECORDADAS = "etiquetas.articulos";
export function opcionesRecordadas(): OpcionesEtiquetasArticulos {
  try {
    const guardadas: unknown = JSON.parse(localStorage.getItem(RECORDADAS) ?? "{}");
    return { ...INICIALES, ...(guardadas && typeof guardadas === "object" ? guardadas : {}), posicion: 1 };
  } catch {
    return INICIALES;
  }
}
export function recordarOpciones(o: OpcionesEtiquetasArticulos) {
  try {
    localStorage.setItem(RECORDADAS, JSON.stringify({ ...o, posicion: 1, tarifaId: "" }));
  } catch {
    // Sin almacenamiento, no se recuerdan.
  }
}

/** Ancho y alto de «rollo-60x35»; null si el formato no es de un rollo con su medida. */
export function medidaDeRollo(formato: string): { ancho: string; alto: string } | null {
  const m = /^rollo-([\d.,]*)x([\d.,]*)$/.exec(formato);
  return m ? { ancho: m[1], alto: m[2] } : null;
}
export const rolloDe = (ancho: string, alto: string) => `rollo-${ancho.trim().replace(",", ".")}x${alto.trim().replace(",", ".")}`;

/** Las filas con las que se empieza: lo pedido o, sin nada pedido, una etiqueta de cada artículo. */
export function filasIniciales(articulos: ArticuloParaEtiquetar[], pedidas: EtiquetaPedida[] = []): FilaEtiqueta[] {
  const fila = (articulo: ArticuloParaEtiquetar, p?: EtiquetaPedida) => {
    const suya = p?.unidad ? articulo.unidades.find((u) => mismaUnidad(u.unidad, p.unidad)) : undefined;
    return {
      articulo,
      unidad: suya?.unidad ?? articulo.unidades[0]?.unidad ?? "",
      copias: String(Math.max(1, Math.ceil((p?.copias ?? 1) * (p?.unidad && !suya ? p.factor ?? 1 : 1)))),
      lote: p?.lote ?? "",
      caducidad: p?.caducidad?.slice(0, 10) ?? "",
    };
  };
  return articulos.flatMap((a) => {
    const suyas = pedidas.filter((p) => p.productoId === a.id);
    return suyas.length > 0 ? suyas.map((p) => fila(a, p)) : [fila(a)];
  }).map((f, clave) => ({ clave, ...f }));
}

/** Una por cada unidad que hay: las cajas, las que se llenan. */
export function copiasPorExistencias(f: FilaEtiqueta): number {
  const factor = f.articulo.unidades.find((u) => u.unidad === f.unidad)?.factor || 1;
  const hay = Math.max(0, f.articulo.stock) / factor;
  return factor === 1 ? Math.ceil(hay) : Math.floor(hay + 1e-9);
}

export const copiasDe = (f: Pick<FilaEtiqueta, "copias">) => Math.max(0, Math.floor(Number(f.copias) || 0));

export function peticionEtiquetas(filas: FilaEtiqueta[], o: OpcionesEtiquetasArticulos) {
  return {
    lineas: filas.filter((f) => copiasDe(f) > 0).map((f) => ({ productoId: f.articulo.id, unidad: f.unidad || null, copias: copiasDe(f), lote: f.lote.trim() || null, caducidad: f.caducidad || null })),
    opciones: { ...o, tarifaId: o.tarifaId || null },
  };
}

export const cuantasEtiquetas = (n: number) => `${n.toLocaleString("es-ES")} ${n === 1 ? "etiqueta" : "etiquetas"}`;

