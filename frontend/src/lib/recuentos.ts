// Recuentos de inventario: tipos de la API, qué se elige para contar y qué se ha cambiado al anotar.
import { cantidadCon } from "./unidades";

export type EstadoRecuento = "Abierto" | "Contado" | "Aplicado" | "Anulado";
export const ESTADOS_RECUENTO: Record<EstadoRecuento, { nombre: string; clase: string }> = {
  Abierto: { nombre: "Contando", clase: "info" },
  Contado: { nombre: "Por revisar", clase: "warn" },
  Aplicado: { nombre: "Regularizado", clase: "ok" },
  Anulado: { nombre: "Anulado", clase: "err" },
};
export const estadoRecuento = (e: string) => ESTADOS_RECUENTO[e as EstadoRecuento] ?? { nombre: e, clase: "" };

export interface LineaRecuento {
  id: string;
  orden: number;
  productoId: string;
  codigo: string | null;
  articulo: string;
  unidad: string | null;
  ubicacionId: string | null;
  ubicacionCodigo: string | null;
  zona: string | null;
  lote: string | null;
  caducidad: string | null;
  trazabilidad: "Ninguna" | "Lote" | "Serie";
  /** Null si se cuenta a ciegas. */
  stockTeorico: number | null;
  /** Lo que hay ahora, si no es lo de la foto: se ha movido después. */
  stockActual: number | null;
  cantidadContada: number | null;
  contada: boolean;
  diferencia: number;
  /** Lo que se contó la vez anterior, si se ha mandado contar otra vez. */
  conteoAnterior: number | null;
  /** No estaba en la hoja: ha aparecido al contar. */
  anadida: boolean;
  contadoPorNombre: string | null;
  contadoEn: string | null;
  observaciones: string | null;
  costeUnitario: number | null;
  importe: number | null;
}

export interface Recuento {
  id: string;
  numero: string;
  almacenId: string;
  almacenNombre: string;
  descripcion: string | null;
  /** Qué se cuenta; null si es todo el almacén. */
  alcance: string | null;
  fecha: string;
  estado: EstadoRecuento;
  ciego: boolean;
  almacenEnMarcha: boolean;
  /** Se está contando a ciegas: ni lo que dice el programa ni las diferencias salen todavía. */
  sinVerTeorico: boolean;
  creadoPorNombre: string | null;
  creadoEn: string;
  aplicadoPorNombre: string | null;
  aplicadoEn: string | null;
  sinContarACero: boolean;
  regularizacionId: string | null;
  regularizacionNumero: string | null;
  regularizacionAnulada: boolean;
  lineas: number;
  contadas: number;
  conDiferencia: number;
  diferenciaNeta: number;
  falta: number;
  sobra: number;
  detalle?: LineaRecuento[];
}

/** Lo que saldría, antes de abrirlo. */
export interface AlcanceRecuento { lineas: number; articulos: number; ubicaciones: number; nuncaContados: number; alcance: string | null }

export interface FormularioRecuento {
  almacenId: string;
  fecha: string;
  descripcion: string;
  zona: string;
  ubicacionDesde: string;
  ubicacionHasta: string;
  familias: string[];
  articulos: { id: string; nombre: string }[];
  sinContarDesde: string;
  cuantos: string;
  incluirSinStock: boolean;
  ciego: boolean;
  almacenEnMarcha: boolean;
}
export const formularioRecuento = (almacenId: string, hoy: string): FormularioRecuento => ({
  almacenId, fecha: hoy, descripcion: "", zona: "", ubicacionDesde: "", ubicacionHasta: "", familias: [], articulos: [], sinContarDesde: "", cuantos: "", incluirSinStock: false, ciego: false, almacenEnMarcha: false,
});
export const cuerpoRecuento = (f: FormularioRecuento, hoy: string) => ({
  almacenId: f.almacenId, fecha: f.fecha || null, descripcion: f.descripcion.trim() || null, zona: f.zona || null, ubicacionDesde: f.ubicacionDesde || null, ubicacionHasta: f.ubicacionHasta || null,
  familias: f.familias, articulos: f.articulos.map((a) => a.id), sinContarDesde: f.sinContarDesde || null, cuantos: f.cuantos.trim() ? Number(f.cuantos) : null,
  incluirSinStock: f.incluirSinStock, ciego: f.ciego,
  // Con la foto de un día pasado no se puede comparar con lo que hay al anotar.
  almacenEnMarcha: f.almacenEnMarcha && (!f.fecha || f.fecha >= hoy),
});

const cuenta = (n: number, uno: string, varios: string) => `${n} ${n === 1 ? uno : varios}`;
/** «Salen 42 líneas de 30 artículos en 12 ubicaciones. 5 no se han contado nunca.» */
export function textoAlcance(a: AlcanceRecuento): string {
  if (a.lineas === 0) return "No hay nada que contar con lo elegido.";
  const donde = a.ubicaciones > 0 ? ` en ${cuenta(a.ubicaciones, "ubicación", "ubicaciones")}` : "";
  const nunca = a.nuncaContados === 0 ? "" : a.nuncaContados === a.articulos ? (a.articulos === 1 ? " No se ha contado nunca." : " No se han contado nunca.") : ` ${cuenta(a.nuncaContados, "no se ha contado nunca", "no se han contado nunca")}.`;
  return `${a.lineas === 1 ? "Sale" : "Salen"} ${cuenta(a.lineas, "línea", "líneas")} de ${cuenta(a.articulos, "artículo", "artículos")}${donde}.${nunca}`;
}

/** Lo escrito en una línea y aún sin guardar. */
export interface Apunte { cantidad?: string; observaciones?: string }
export type Apuntes = Record<string, Apunte>;

export const escrito = (l: LineaRecuento, a?: Apunte) => a?.cantidad ?? (l.cantidadContada === null ? "" : String(l.cantidadContada));
/** Lo contado, contando con lo que aún no se ha guardado; null si no se ha contado o lo escrito no es un número. */
export function contado(l: LineaRecuento, a?: Apunte): number | null {
  const texto = escrito(l, a).trim();
  const n = Number(texto);
  return texto === "" || Number.isNaN(n) ? null : n;
}
const mil = (n: number) => Math.round(n * 1000) / 1000;
/** Lo que falta o sobra; null si no se puede decir (sin contar o a ciegas). */
export function diferencia(l: LineaRecuento, a?: Apunte): number | null {
  const n = contado(l, a);
  if (n === null || l.stockTeorico === null) return null;
  return a?.cantidad === undefined ? l.diferencia : mil(n - l.stockTeorico);
}

/** Solo lo que ha cambiado: dos personas pueden contar a la vez el mismo recuento sin pisarse. */
export function porGuardar(lineas: LineaRecuento[], apuntes: Apuntes) {
  return lineas.flatMap((l) => {
    const a = apuntes[l.id];
    if (!a) return [];
    const observaciones = (a.observaciones ?? l.observaciones ?? "").trim() || null;
    const texto = escrito(l, a).trim();
    const n = texto === "" ? null : Number(texto);
    return n === l.cantidadContada && observaciones === (l.observaciones ?? null) ? [] : [{ lineaId: l.id, cantidad: n, observaciones, codigo: l.codigo ?? l.articulo }];
  });
}

export type Ver = "todo" | "faltan" | "contado" | "difieren";
export interface FiltroLineas { ver: Ver; ubicacion: string; texto: string }
/** Lo que no tiene ubicación, en el filtro por ubicación. */
export const SIN_UBICACION = "-";
const llano = (t: string) => t.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase();

/** Las líneas que se enseñan. Lo que se acaba de escribir sigue a la vista hasta que se guarda. */
export function lineasVistas(lineas: LineaRecuento[], f: FiltroLineas, apuntes: Apuntes): LineaRecuento[] {
  const busca = llano(f.texto.trim());
  return lineas.filter((l) => {
    if (f.ubicacion && (l.ubicacionCodigo ?? SIN_UBICACION) !== f.ubicacion) return false;
    if (busca && !llano([l.codigo, l.articulo, l.lote, l.ubicacionCodigo].filter(Boolean).join(" ")).includes(busca)) return false;
    if (f.ver === "faltan") return !l.contada || !!apuntes[l.id];
    if (f.ver === "contado") return contado(l, apuntes[l.id]) !== null;
    return f.ver !== "difieren" || (diferencia(l, apuntes[l.id]) ?? 0) !== 0;
  });
}

/** La línea a la que se suma una lectura; el motivo si no está claro; null si no está en el recuento. */
export function lineaLeida(lineas: LineaRecuento[], productoId: string, lote: string | null, ubicacion: string): LineaRecuento | string | null {
  const suyas = lineas.filter((l) => l.productoId === productoId && (!lote || l.lote === lote) && (!ubicacion || (l.ubicacionCodigo ?? SIN_UBICACION) === ubicacion));
  if (suyas.length <= 1) return suyas[0] ?? null;
  const sitios = new Set(suyas.map((l) => l.ubicacionCodigo));
  return sitios.size > 1 ? "Está en varias ubicaciones: elige en cuál estás." : "Tiene varios lotes: anota el suyo a mano.";
}

/** Dónde está y de qué lote es: «A-01 · lote L-22». */
export const sitioDe = (l: Pick<LineaRecuento, "ubicacionCodigo" | "lote" | "trazabilidad">) =>
  [l.ubicacionCodigo, l.lote && `${l.trazabilidad === "Serie" ? "nº de serie" : "lote"} ${l.lote}`].filter(Boolean).join(" · ");
export const conSigno = (n: number, unidad: string | null) => `${n > 0 ? "+" : ""}${cantidadCon(n, unidad)}`;
