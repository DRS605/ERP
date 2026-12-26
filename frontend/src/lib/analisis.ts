// Análisis de datos: el diseño de un informe (qué se ve y cómo), los periodos relativos, y del resultado que devuelve el servidor a las filas
// de la tabla y a los puntos del gráfico. No depende de un módulo concreto: cada área tiene sus orígenes de datos.
import { eur, eurPrecio, fecha, importe, precioDe } from "./format";
import { finDeMes, hoyIso, inicioDeMes, masDias } from "./hoy";

export type Formato = "Texto" | "Fecha" | "Entero" | "Cantidad" | "Importe" | "Precio" | "Porcentaje";
export type Operador = "Igual" | "Distinto" | "Contiene" | "ConValor" | "SinValor" | "Desde" | "Hasta";
export type OperadorCondicion = "MayorQue" | "MenorQue" | "Entre";
export type Comparacion = "Ninguna" | "AnioAnterior" | "PeriodoAnterior";
export type OrdenSobre = "Actual" | "Anterior" | "Diferencia";
export type Periodo = "mes" | "trimestre" | "anio" | "mes_anterior" | "trimestre_anterior" | "anio_anterior" | "treinta_dias" | "doce_meses" | "proximos_treinta" | "todo" | "fechas";

export interface Dimension { clave: string; nombre: string; grupo: string; esFecha: boolean; conCodigo: boolean; conTexto: boolean }
export interface Medida { clave: string; nombre: string; grupo: string; formato: Formato; aditiva: boolean }
export interface FechaDatos { clave: string; nombre: string; prevista: boolean }
export interface Datos { clave: string; nombre: string; area: string; fechas: FechaDatos[]; dimensiones: Dimension[]; medidas: Medida[] }
export interface Filtro { dimension: string; operador: Operador; valores: string[] }
export interface Condicion { medida: string; operador: OperadorCondicion; valor: number; hasta?: number | null }
export interface Consulta {
  datos: string; filas: string[]; medidas: string[]; columna: string | null; fecha: string | null; desde: string | null; hasta: string | null; comparar: Comparacion;
  filtros: Filtro[]; condiciones: Condicion[]; orden: string | null; ascendente: boolean; ordenSobre: OrdenSobre; limite: number | null; participacion: boolean; abc: boolean;
}
type Parcial<T> = { [K in keyof T]?: T[K] | null };
export interface Predefinido { clave: string; nombre: string; periodo: string; consulta: Parcial<Consulta> & { datos: string } }
export interface Catalogo { datos: Datos[]; informes: Predefinido[] }
/** Un informe guardado por el usuario, o compartido con la empresa. */
export interface Guardado { id: string; nombre: string; configuracionJson: string; compartida: boolean; mia: boolean; actualizadoEn: string }

export interface Valor { clave: string | null; codigo: string | null; nombre: string }
export interface FilaResultado {
  nivel: number; valor: Valor; medidas: (number | null)[]; anteriores: (number | null)[] | null; celdas: (number | null)[][] | null;
  participacion: number | null; acumulado: number | null; clase: string | null; esResto: boolean;
}
export interface FiltroEscrito { dimension: string; nombre: string; operador: Operador; valores: Valor[] }
export interface Resultado {
  datos: string; titulo: string; fecha: { clave: string; nombre: string }; desde: string | null; hasta: string | null; desdeAnterior: string | null; hastaAnterior: string | null;
  dimensiones: Dimension[]; medidas: Medida[]; columna: Dimension | null; columnas: Valor[]; filas: FilaResultado[]; filtros: FiltroEscrito[]; grupos: number; incompleto: boolean;
}
export interface Registros {
  columnas: { clave: string; nombre: string; formato: Formato; aditiva: boolean }[]; filas: { documentoId: string | null; celdas: (string | number | null)[] }[];
  totales: (number | null)[]; documento: string; registros: number;
}

export const MAXIMO_FILAS = 4;
export const MAXIMO_MEDIDAS = 12;

/** Lo que se elige en la pantalla. Las fechas solo se guardan si el periodo es personalizado: los demás se calculan al abrirlo. */
export interface Diseno {
  datos: string; filas: string[]; medidas: string[]; columna: string; fecha: string; periodo: Periodo; desde: string; hasta: string; comparar: Comparacion;
  filtros: Filtro[]; condiciones: Condicion[]; orden: string; ascendente: boolean; ordenSobre: OrdenSobre; limite: number | null; participacion: boolean; abc: boolean; grafico: boolean;
}

export const PERIODOS: { valor: Periodo; nombre: string; prevista?: boolean }[] = [
  { valor: "mes", nombre: "Mes en curso" }, { valor: "trimestre", nombre: "Trimestre en curso" }, { valor: "anio", nombre: "Año en curso" },
  { valor: "mes_anterior", nombre: "Mes anterior" }, { valor: "trimestre_anterior", nombre: "Trimestre anterior" }, { valor: "anio_anterior", nombre: "Año anterior" },
  { valor: "treinta_dias", nombre: "Últimos 30 días" }, { valor: "doce_meses", nombre: "Últimos 12 meses" }, { valor: "proximos_treinta", nombre: "Próximos 30 días", prevista: true },
  { valor: "todo", nombre: "Todas las fechas" }, { valor: "fechas", nombre: "Personalizado" },
];

export const COMPARACIONES: { valor: Comparacion; nombre: string }[] = [
  { valor: "Ninguna", nombre: "Sin comparación" }, { valor: "AnioAnterior", nombre: "Año anterior" }, { valor: "PeriodoAnterior", nombre: "Periodo anterior" },
];

export const OPERADORES: Record<Operador, string> = {
  Igual: "Igual a", Distinto: "Distinto de", Contiene: "Contiene", ConValor: "Con valor", SinValor: "Sin valor", Desde: "Desde", Hasta: "Hasta",
};

export const CONDICIONES: Record<OperadorCondicion, string> = { MayorQue: "Mayor que", MenorQue: "Menor que", Entre: "Entre" };

/** Las fechas de un periodo. El que está en curso acaba hoy, salvo que la fecha pueda ser posterior (una entrega prevista). */
export function fechasDe(d: Pick<Diseno, "periodo" | "desde" | "hasta">, prevista = false, hoy = hoyIso()): { desde: string | null; hasta: string | null } {
  const alMes = -((Number(hoy.slice(5, 7)) - 1) % 3);
  const anio = Number(hoy.slice(0, 4));
  const hasta = (fin: string) => (prevista ? fin : hoy);
  switch (d.periodo) {
    case "mes": return { desde: inicioDeMes(hoy), hasta: hasta(finDeMes(hoy)) };
    case "trimestre": return { desde: inicioDeMes(hoy, alMes), hasta: hasta(finDeMes(hoy, alMes + 2)) };
    case "anio": return { desde: `${anio}-01-01`, hasta: hasta(`${anio}-12-31`) };
    case "mes_anterior": return { desde: inicioDeMes(hoy, -1), hasta: finDeMes(hoy, -1) };
    case "trimestre_anterior": return { desde: inicioDeMes(hoy, alMes - 3), hasta: finDeMes(hoy, alMes - 1) };
    case "anio_anterior": return { desde: `${anio - 1}-01-01`, hasta: `${anio - 1}-12-31` };
    case "treinta_dias": return { desde: masDias(hoy, -29), hasta: hoy };
    case "doce_meses": return { desde: inicioDeMes(hoy, -11), hasta: hoy };
    case "proximos_treinta": return { desde: hoy, hasta: masDias(hoy, 29) };
    case "fechas": return { desde: d.desde || null, hasta: d.hasta || null };
    default: return { desde: null, hasta: null };
  }
}

const esPeriodo = (v: unknown): v is Periodo => PERIODOS.some((p) => p.valor === v);

/** El diseño con el que se empieza en un origen de datos: su primera medida por cliente o proveedor. */
export function disenoNuevo(datos: Datos): Diseno {
  return {
    datos: datos.clave, filas: datos.dimensiones.filter((d) => d.clave === "cliente" || d.clave === "proveedor").map((d) => d.clave), medidas: [datos.medidas[0].clave], columna: "", fecha: "", periodo: "anio", desde: "", hasta: "",
    comparar: "Ninguna", filtros: [], condiciones: [], orden: "", ascendente: false, ordenSobre: "Actual", limite: null, participacion: false, abc: false, grafico: true,
  };
}

/** El de un informe predefinido. */
export function disenoDe({ consulta: c, periodo }: Predefinido): Diseno {
  return {
    datos: c.datos, filas: c.filas ?? [], medidas: c.medidas ?? [], columna: c.columna ?? "", fecha: c.fecha ?? "", periodo: esPeriodo(periodo) ? periodo : "anio", desde: "", hasta: "",
    comparar: c.comparar ?? "Ninguna", filtros: (c.filtros ?? []).map((f) => ({ ...f, valores: f.valores ?? [] })), condiciones: c.condiciones ?? [], orden: c.orden ?? "", ascendente: !!c.ascendente,
    ordenSobre: c.ordenSobre ?? "Actual", limite: c.limite ?? null, participacion: !!c.participacion, abc: !!c.abc, grafico: true,
  };
}

/** El que viene de un informe guardado o de la dirección, quitando lo que ya no exista. Null si no se puede leer. */
export function leerDiseno(json: string, catalogo: Datos[]): Diseno | null {
  let leido: Partial<Diseno>;
  try {
    leido = JSON.parse(json) as Partial<Diseno>;
  } catch {
    return null;
  }
  const datos = catalogo.find((d) => d.clave === leido?.datos);
  if (!datos) return null;
  const dimension = (c?: string) => datos.dimensiones.some((d) => d.clave === c);
  const medida = (c?: string) => datos.medidas.some((m) => m.clave === c);
  const lista = <T,>(v: T[] | undefined) => (Array.isArray(v) ? v : []);
  const base = disenoNuevo(datos);
  const medidas = lista(leido.medidas).filter(medida);
  return coherente({
    ...base, ...leido, datos: datos.clave,
    filas: lista(leido.filas).filter(dimension), medidas: medidas.length ? medidas : base.medidas, columna: dimension(leido.columna) ? leido.columna! : "",
    fecha: datos.fechas.some((f) => f.clave === leido.fecha) ? leido.fecha! : "", periodo: esPeriodo(leido.periodo) ? leido.periodo : "anio",
    filtros: lista(leido.filtros).filter((f) => dimension(f.dimension)), condiciones: lista(leido.condiciones).filter((c) => medida(c.medida)),
  });
}

/** Lo que deja de tener sentido al cambiar otra cosa: el orden por algo que ya no está, comparar sin fechas… */
export function coherente(d: Diseno): Diseno {
  const { desde, hasta } = fechasDe(d);
  const comparar = desde && hasta ? d.comparar : "Ninguna";
  const orden = d.medidas.includes(d.orden) || d.filas.includes(d.orden) ? d.orden : "";
  return {
    ...d, comparar, orden, ordenSobre: comparar === "Ninguna" || d.filas.includes(orden) ? "Actual" : d.ordenSobre, ascendente: orden ? d.ascendente : false,
    columna: d.filas.includes(d.columna) ? "" : d.columna,
  };
}

/** Lo que se pide al servidor. */
export function consultaPara(d: Diseno, datos?: Datos): Consulta {
  const fechaElegida = datos?.fechas.find((f) => f.clave === d.fecha) ?? datos?.fechas[0];
  return {
    datos: d.datos, filas: d.filas, medidas: d.medidas, columna: d.columna || null, fecha: d.fecha || null, ...fechasDe(d, fechaElegida?.prevista), comparar: d.comparar, filtros: d.filtros,
    condiciones: d.filas.length ? d.condiciones : [], orden: d.orden || null, ascendente: d.ascendente, ordenSobre: d.ordenSobre, limite: d.filas.length ? d.limite : null, participacion: d.participacion, abc: d.abc,
  };
}

/** Una cantidad sin decimales de más y con el punto de los miles siempre, para que una columna se lea igual: 3000 → «3.000». */
function cantidad(n: number, decimales: number): string {
  const [entera, resto = ""] = Math.abs(n).toFixed(decimales).split(".");
  const decimal = resto.replace(/0+$/, "");
  return `${n < 0 && (Number(entera) || decimal) ? "−" : ""}${entera.replace(/\B(?=(\d{3})+(?!\d))/g, ".")}${decimal && `,${decimal}`}`;
}

/** Un dato con su unidad: 1234.5 → «1.234,50 €». Vacío si no lo hay. */
export function escribir(v: string | number | null | undefined, formato: Formato): string {
  if (v === null || v === undefined || v === "") return "";
  if (formato === "Fecha") return fecha(String(v));
  if (typeof v !== "number") return String(v);
  return formato === "Importe" ? eur(v) : formato === "Precio" ? eurPrecio(v) : formato === "Porcentaje" ? importe(v, "%") : cantidad(v, formato === "Entero" ? 0 : 3);
}

/** El mismo dato en una columna de cifras: sin repetir el euro. */
export function escribirCifra(v: string | number | null | undefined, formato: Formato): string {
  if (typeof v !== "number") return escribir(v, formato);
  return formato === "Importe" ? importe(v, "").trimEnd() : formato === "Precio" ? precioDe(v, "").trimEnd() : escribir(v, formato);
}

/** Lo que ha subido o bajado, y en qué tanto por ciento. Un porcentaje solo tiene diferencia: en puntos. Lo que se suma o se cuenta y falta en un periodo es cero; un precio, no. */
export function variacion(actual: number | null | undefined, anterior: number | null | undefined, { formato, aditiva }: { formato: Formato; aditiva: boolean }): { diferencia: number | null; porcentaje: number | null } {
  if ((actual == null && anterior == null) || (!aditiva && formato !== "Entero" && (actual == null || anterior == null))) return { diferencia: null, porcentaje: null };
  const [a, b] = [actual ?? 0, anterior ?? 0];
  // Los decimales de las restas en coma flotante: 0,3 − 0,1.
  const diferencia = Number((a - b).toFixed(4));
  return { diferencia, porcentaje: formato === "Porcentaje" || b === 0 ? null : Number((((a - b) / Math.abs(b)) * 100).toFixed(2)) };
}

/** Con su signo también si es positivo: «+12,5 %». */
export const conSigno = (texto: string, n: number | null | undefined): string => (n && n > 0 ? `+${texto}` : texto);

/** Una fila de la tabla con su camino: los valores de los grupos en los que está y el suyo. */
export interface FilaTabla { id: string; fila: FilaResultado; camino: Valor[]; conHijos: boolean }

/** Las filas del resultado, sin el total, con su camino. */
export function filasDeTabla(r: Resultado): FilaTabla[] {
  const camino: Valor[] = [];
  const cuerpo = r.filas.filter((f) => f.nivel > 0);
  return cuerpo.map((fila, i) => {
    camino.length = fila.nivel - 1;
    camino.push(fila.valor);
    return { id: (fila.esResto ? "resto" : "") + camino.map((v) => v.clave ?? "").join("\u0001"), fila, camino: [...camino], conHijos: (cuerpo[i + 1]?.nivel ?? 0) > fila.nivel };
  });
}

/** Las que se ven, dejando fuera lo que está dentro de un grupo plegado. */
export function filasVisibles(filas: FilaTabla[], plegada: (f: FilaTabla) => boolean): FilaTabla[] {
  const salen: FilaTabla[] = [];
  let dentroDe = Infinity;
  for (const f of filas) {
    if (f.fila.nivel > dentroDe) continue;
    dentroDe = f.conHijos && plegada(f) ? f.fila.nivel : Infinity;
    salen.push(f);
  }
  return salen;
}

/** Los filtros que dejan solo los registros de una fila. */
export const filtrosDeFila = (camino: Valor[], dimensiones: { clave: string }[]): Filtro[] =>
  camino.map((v, i) => ({ dimension: dimensiones[i].clave, operador: "Igual", valores: [v.clave ?? ""] }));

/** El diseño con ese valor como único de su dimensión, o fuera de ella. */
export function filtrando(d: Diseno, dimension: string, valor: Valor, excluir: boolean): Diseno {
  const clave = valor.clave ?? "";
  const otros = d.filtros.filter((f) => f.dimension !== dimension || (excluir && f.operador !== "Distinto"));
  const fuera = excluir ? d.filtros.find((f) => f.dimension === dimension && f.operador === "Distinto")?.valores ?? [] : [];
  return coherente({ ...d, filtros: [...otros, { dimension, operador: excluir ? "Distinto" : "Igual", valores: excluir ? [...fuera.filter((v) => v !== clave), clave] : [clave] }] });
}

/** Un filtro para leerlo: «Comercial: Laura Gil, Juan Pérez», «País distinto de: Portugal». */
export function filtroEscrito(f: Pick<FiltroEscrito, "nombre" | "operador" | "valores">): string {
  const valores = f.valores.slice(0, 3).map((v) => v.nombre).join(", ") + (f.valores.length > 3 ? ` y ${f.valores.length - 3} más` : "");
  switch (f.operador) {
    case "ConValor": return `${f.nombre}: con valor`;
    case "SinValor": return `${f.nombre}: sin valor`;
    case "Distinto": return `${f.nombre} distinto de: ${valores}`;
    case "Contiene": return `${f.nombre} contiene: ${valores}`;
    case "Desde": return `${f.nombre} desde: ${valores}`;
    case "Hasta": return `${f.nombre} hasta: ${valores}`;
    default: return `${f.nombre}: ${valores}`;
  }
}

export const condicionEscrita = (c: Condicion, medida: { nombre: string; formato: Formato } | undefined): string => {
  const de = (n: number) => escribir(n, medida?.formato ?? "Cantidad");
  return `${medida?.nombre ?? c.medida} ${c.operador === "Entre" ? `entre ${de(c.valor)} y ${de(c.hasta ?? 0)}` : `${CONDICIONES[c.operador].toLowerCase()} ${de(c.valor)}`}`;
};

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const FICHAS: Record<string, string> = {
  proveedor: "/proveedores", cliente: "/clientes", otro_cliente: "/clientes", comercial: "/comerciales", responsable: "/comerciales", zona: "/zonas-reparto", articulo: "/productos", familia: "/familias", familia_principal: "/familias",
  transportista: "/transportistas", forma_pago: "/formas-pago", marca: "/marcas", almacen: "/almacenes",
};
/** La ficha del maestro de un valor, si la tiene. */
export const fichaDe = (dimension: string, clave: string | null): string | null => (FICHAS[dimension] && clave && GUID.test(clave) ? `${FICHAS[dimension]}/${clave}` : null);

/** Los de varias fechas; si todas son del mismo año no se repite en cada una. */
export function nombresCortos(dimension: { clave: string; esFecha: boolean } | null | undefined, valores: Valor[]): string[] {
  const cortos = valores.map((v) => nombreCorto(dimension, v));
  const anio = / (\d{4})$/;
  const deCada = new Set(cortos.map((c) => anio.exec(c)?.[1]));
  return deCada.size === 1 && !deCada.has(undefined) ? cortos.map((c) => c.replace(anio, "")) : cortos;
}

const MESES = ["Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"];
/** Una fecha en poco sitio: «Septiembre 2026» → «Sep. 2026», «Semana 12 de 2026» → «S12 2026». */
export function nombreCorto(dimension: { clave: string; esFecha: boolean } | null | undefined, v: Valor): string {
  if (!dimension?.esFecha || v.clave === null) return v.nombre;
  const [mes, anio] = v.nombre.split(" ");
  if (MESES.includes(mes)) return `${mes === "Mayo" ? mes : `${mes.slice(0, 3)}.`}${anio ? ` ${anio}` : ""}`;
  return v.nombre.replace(/^Semana (\d+) de /, "S$1 ").replace("T de ", "T ");
}

export interface Punto { clave: string; nombre: string; corto: string; valor: number; anterior: number | null }
export interface DatosGrafico { tipo: "serie" | "barras" | "variacion"; por: string; puntos: Punto[]; comparado: boolean; deCuantos: number }

export const MAXIMO_BARRAS = 10;

/**
 * Lo que se dibuja de una medida: su evolución si hay una fecha en columnas o en la primera dimensión, o los mayores grupos. Si el informe va ordenado
 * por lo que ha subido o bajado, las mayores diferencias.
 */
export function datosGrafico(r: Resultado, medida: number, porDiferencia: boolean): DatosGrafico | null {
  // Si antes no hubo nada, no hay dos series que comparar.
  const comparado = !!r.desdeAnterior && r.filas.some((f) => !!f.anteriores?.[medida]);
  const total = r.filas[0];
  if (r.columna && (r.columna.esFecha || !r.dimensiones.length)) {
    const cortos = nombresCortos(r.columna, r.columnas);
    const puntos = r.columnas.map((v, i) => ({ clave: v.clave ?? "", nombre: v.nombre, corto: cortos[i], valor: total.celdas?.[i]?.[medida] ?? 0, anterior: null }));
    return puntos.length > 1 ? { tipo: r.columna.esFecha ? "serie" : "barras", por: r.columna.nombre, puntos, comparado: false, deCuantos: puntos.length } : null;
  }
  const primera = r.dimensiones[0];
  if (!primera) return null;
  const grupos = r.filas.filter((f) => f.nivel === 1 && !f.esResto);
  let puntos = grupos.map((f) => ({ clave: f.valor.clave ?? "", nombre: f.valor.nombre, corto: f.valor.nombre, valor: f.medidas[medida] ?? 0, anterior: comparado ? f.anteriores?.[medida] ?? null : null }));
  if (puntos.length < 2) return null;
  if (primera.esFecha) {
    puntos = puntos.filter((p) => p.clave).sort((a, b) => (a.clave < b.clave ? -1 : 1));
    const cortos = nombresCortos(primera, puntos.map((p) => ({ clave: p.clave, codigo: null, nombre: p.nombre })));
    puntos = puntos.map((p, i) => ({ ...p, corto: cortos[i] }));
    return { tipo: "serie", por: primera.nombre, puntos, comparado, deCuantos: puntos.length };
  }
  const de = (p: Punto) => (comparado && porDiferencia ? p.valor - (p.anterior ?? 0) : p.valor);
  const mayores = [...puntos].sort((a, b) => Math.abs(de(b)) - Math.abs(de(a))).slice(0, MAXIMO_BARRAS).sort((a, b) => de(b) - de(a));
  return { tipo: comparado && porDiferencia ? "variacion" : "barras", por: primera.nombre, puntos: mayores, comparado, deCuantos: puntos.length };
}

/** Los valores redondos de un eje que cubre de mínimo a máximo, con el cero siempre dentro. */
export function marcasDeEje(minimo: number, maximo: number, cuantas = 4): number[] {
  const [abajo, arriba] = [Math.min(0, minimo), Math.max(0, maximo)];
  if (abajo === arriba) return [0];
  const bruto = (arriba - abajo) / cuantas;
  const potencia = 10 ** Math.floor(Math.log10(bruto));
  const paso = ([1, 2, 2.5, 5, 10].find((m) => m * potencia >= bruto * 0.999) ?? 10) * potencia;
  const marcas: number[] = [];
  for (let i = Math.floor(abajo / paso + 1e-9); i <= Math.ceil(arriba / paso - 1e-9); i++) marcas.push(Number((i * paso).toPrecision(12)));
  return marcas;
}

/** Un número grande en poco sitio, para un eje: 12500 → «12,5 mil», 3200000 → «3,2 M». */
export function abreviado(n: number): string {
  const abs = Math.abs(n);
  return abs >= 1e6 ? `${cantidad(n / 1e6, 2)} M` : abs >= 1e4 ? `${cantidad(n / 1e3, 1)} mil` : cantidad(n, 2);
}

/** «01/01/2026 – 24/12/2026», «Desde 01/01/2026» o «Todas las fechas». */
export const periodoEscrito = (desde: string | null, hasta: string | null): string =>
  desde && hasta ? `${fecha(desde)} – ${fecha(hasta)}` : desde ? `Desde ${fecha(desde)}` : hasta ? `Hasta ${fecha(hasta)}` : "Todas las fechas";

/** Las opciones de una lista reunidas por su grupo, en el orden en que vienen. */
export function porGrupo<T extends { grupo: string }>(lista: T[]): [string, T[]][] {
  const grupos = new Map<string, T[]>();
  for (const x of lista) grupos.set(x.grupo, [...(grupos.get(x.grupo) ?? []), x]);
  return [...grupos];
}

/** Para saber si se ha cambiado algo de cómo se guardó. */
export const igualDiseno = (a: Diseno, b: Diseno): boolean => {
  const plano = (d: Diseno) => JSON.stringify(Object.entries(d).filter(([k]) => d.periodo === "fechas" || (k !== "desde" && k !== "hasta")).sort(([x], [y]) => (x < y ? -1 : 1)));
  return plano(a) === plano(b);
};
