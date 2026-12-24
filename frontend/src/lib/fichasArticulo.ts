/** Un dato de la ficha del artículo que se puede importar, exportar o cambiar en muchos a la vez (GET /productos/campos). */
export interface CampoFicha {
  clave: string;
  nombre: string;
  grupo: string;
  clase: "Texto" | "TextoLargo" | "Numero" | "SiNo" | "Opcion" | "Familia" | "Marca" | "Fabricante" | "Proveedor" | "Actividad" | "Actividades" | "Unidad" | "Iva" | "CentroCoste" | "Fecha";
  ayuda: string | null;
  opciones: string[];
  enBloque: boolean;
  exportable: boolean;
}

export type EstadoFicha = "Nueva" | "Cambia" | "Igual" | "Omitida" | "Error";
export interface CambioDeCampo { campo: string; antes: string | null; despues: string | null }
export interface FichaTratada {
  fila: number;
  estado: EstadoFicha;
  productoId: string | null;
  codigo: string | null;
  nombre: string;
  cambios: CambioDeCampo[];
  avisos: string[];
  error: string | null;
}

/** Qué ha pasado, o pasaría, con cada ficha. `filas` trae las primeras de cada clase. */
export interface ResultadoFichas {
  total: number;
  correctas: number;
  importadas: number;
  previsualizacion: boolean;
  errores: { fila: number; mensaje: string }[];
  nuevos: number;
  cambian: number;
  iguales: number;
  omitidos: number;
  filas: FichaTratada[];
}

export interface LecturaArticulos extends ResultadoFichas {
  columnas: { indice: number; nombre: string; ejemplo: string | null }[];
  /** En qué columna está cada dato, por su clave. */
  mapa: Partial<Record<string, number>>;
  falta: string | null;
}

export const ESTADOS_FICHA: { valor: EstadoFicha; varios: string; uno: string; tono: string; cuantos: (r: ResultadoFichas) => number }[] = [
  { valor: "Nueva", varios: "Nuevos", uno: "Nuevo", tono: "ok", cuantos: (r) => r.nuevos },
  { valor: "Cambia", varios: "Cambian", uno: "Cambia", tono: "info", cuantos: (r) => r.cambian },
  { valor: "Error", varios: "Con error", uno: "Error", tono: "err", cuantos: (r) => r.errores.length },
  { valor: "Omitida", varios: "Omitidos", uno: "Omitido", tono: "warn", cuantos: (r) => r.omitidos },
  { valor: "Igual", varios: "Sin cambios", uno: "Sin cambios", tono: "", cuantos: (r) => r.iguales },
];

const numero = (n: number) => n.toLocaleString("es-ES");
export const cuantosArticulos = (n: number) => (n === 1 ? "1 artículo" : `${numero(n)} artículos`);

/** Lo que se ha hecho: «3 artículos dados de alta y 12 cambiados. 2 filas con error se han quedado sin importar.» */
export function resumenFichas(r: ResultadoFichas, sin = "importar"): string {
  const hechos = [
    r.nuevos > 0 && `${cuantosArticulos(r.nuevos)} ${r.nuevos === 1 ? "dado" : "dados"} de alta`,
    r.cambian > 0 && `${r.nuevos > 0 ? numero(r.cambian) : cuantosArticulos(r.cambian)} ${r.cambian === 1 ? "cambiado" : "cambiados"}`,
  ].filter(Boolean).join(" y ");
  const mal = r.errores.length;
  const error = mal === 0 ? "" : ` ${numero(mal)} con error ${mal === 1 ? "se ha" : "se han"} quedado sin ${sin}.`;
  return `${hechos || "No ha cambiado ningún artículo"}.${error}`;
}

/** Los artículos sobre los que se trabaja: esos o todos los de una búsqueda. */
export interface SeleccionArticulos {
  ids?: string[];
  texto?: string;
  familiaId?: string;
  sinFamilia?: boolean;
  incluirInactivos?: boolean;
  uso?: string;
  clase?: string;
  marcaId?: string;
  fabricanteId?: string;
  caracteristicas?: string[];
}

/** De dónde se eligen: los marcados, los que se ven con los filtros de la tabla y todos los de la búsqueda. */
export interface AlcancesArticulos { elegidos: string[]; visibles: string[]; total: number; busqueda: SeleccionArticulos }
export type Alcance = "elegidos" | "visibles" | "busqueda";

export function alcancesDe({ elegidos, visibles, total }: AlcancesArticulos): { valor: Alcance; nombre: string; cuantos: number }[] {
  const opciones: { valor: Alcance; nombre: string; cuantos: number }[] = [];
  if (elegidos.length > 0) opciones.push({ valor: "elegidos", nombre: elegidos.length === 1 ? "Seleccionado" : `Los ${numero(elegidos.length)} seleccionados`, cuantos: elegidos.length });
  if (visibles.length > 0 && visibles.length !== elegidos.length) opciones.push({ valor: "visibles", nombre: visibles.length === 1 ? "Mostrado en la lista" : `Los ${numero(visibles.length)} mostrados en la lista`, cuantos: visibles.length });
  if (total > visibles.length) opciones.push({ valor: "busqueda", nombre: `Los ${numero(total)} de la búsqueda`, cuantos: total });
  return opciones;
}

export const seleccionDe = (a: AlcancesArticulos, alcance: Alcance): SeleccionArticulos => (alcance === "busqueda" ? a.busqueda : { ids: alcance === "elegidos" ? a.elegidos : a.visibles });

/** Los datos por grupo, en el orden de la ficha. */
export function porGrupo(campos: CampoFicha[]): { grupo: string; campos: CampoFicha[] }[] {
  const grupos: { grupo: string; campos: CampoFicha[] }[] = [];
  for (const c of campos) {
    const suyo = grupos.find((g) => g.grupo === c.grupo);
    if (suyo) suyo.campos.push(c);
    else grupos.push({ grupo: c.grupo, campos: [c] });
  }
  return grupos;
}

/** Un dato que se pone en todos: `vacio` lo quita. */
export interface CambioComun { campo: string; valor: string; vacio: boolean }

/** Lo que se manda, o por qué aún no se puede. */
export function valoresComunes(cambios: CambioComun[], campos: CampoFicha[], exigeAlguno = true): { valores: Record<string, string | null> } | { motivo: string } {
  const puestos = cambios.filter((c) => c.campo);
  if (puestos.length === 0) return exigeAlguno ? { motivo: "Selecciona el dato a modificar." } : { valores: {} };
  const falta = puestos.find((c) => !c.vacio && !c.valor.trim());
  if (falta) return { motivo: `Indica el valor de «${campos.find((x) => x.clave === falta.campo)?.nombre ?? falta.campo}».` };
  return { valores: Object.fromEntries(puestos.map((c) => [c.campo, c.vacio ? null : c.valor.trim()])) };
}
