// Cambios de precio de venta entre dos días: en las fichas de los artículos, en las tarifas y en los precios especiales.
import { hoyIso } from "./cartasPorte";
import type { CambioPrecio, ProcesoPrecio } from "./tarifas";

/** De qué es el precio. */
export type OrigenCambio = "Ficha" | "Tarifa" | "Cliente" | "TipoCliente";
export type SituacionCambio = "Todas" | "Suben" | "Bajan" | "Nuevos" | "Quitados" | "Otros";
export type AgrupacionCambios = "Dia" | "Origen" | "Articulo" | "Familia" | "Usuario" | "Ninguna";

export interface CambioLista {
  de: OrigenCambio;
  deId: string | null;
  deNombre: string;
  divisa: string;
  conIva: boolean;
  familia: string | null;
  situacion: Exclude<SituacionCambio, "Todas">;
  cambio: CambioPrecio & { productoId: string | null; familiaId: string | null; sustituye: boolean };
}

export interface ResumenCambios { cambios: number; suben: number; bajan: number; nuevos: number; quitados: number; otros: number }

export interface CambiosDePrecio {
  desde: string;
  hasta: string;
  /** De quién son, si se ha pedido uno. */
  deNombre: string | null;
  articulo: string | null;
  agrupacion: AgrupacionCambios;
  filtros: string[];
  grupos: { clave: string; nombre: string; cambios: CambioLista[] }[];
  resumen: ResumenCambios;
  /** Cuántos cumplen los filtros, aunque no vengan todos. */
  total: number;
  /** Quiénes han cambiado precios esos días. */
  usuarios: string[];
}

export const ORIGENES: { valor: OrigenCambio | ""; nombre: string }[] = [
  { valor: "", nombre: "Todos" },
  { valor: "Tarifa", nombre: "Las tarifas" },
  { valor: "Cliente", nombre: "Los clientes" },
  { valor: "TipoCliente", nombre: "Los tipos de cliente" },
  { valor: "Ficha", nombre: "La ficha del artículo" },
];

export const AGRUPACIONES: { valor: AgrupacionCambios; nombre: string }[] = [
  { valor: "Dia", nombre: "Día" },
  { valor: "Origen", nombre: "Tarifa o cliente" },
  { valor: "Articulo", nombre: "Artículo" },
  { valor: "Familia", nombre: "Familia" },
  { valor: "Usuario", nombre: "Quién los cambió" },
  { valor: "Ninguna", nombre: "Sin agrupar" },
];

export const SITUACIONES_CAMBIO: { valor: SituacionCambio; nombre: string; cuenta: keyof ResumenCambios }[] = [
  { valor: "Todas", nombre: "Todos", cuenta: "cambios" },
  { valor: "Suben", nombre: "Suben", cuenta: "suben" },
  { valor: "Bajan", nombre: "Bajan", cuenta: "bajan" },
  { valor: "Nuevos", nombre: "Nuevos", cuenta: "nuevos" },
  { valor: "Quitados", nombre: "Quitados", cuenta: "quitados" },
  { valor: "Otros", nombre: "Otros", cuenta: "otros" },
];

export interface FiltrosCambios {
  desde: string;
  hasta: string;
  /** Vacío: de todo. */
  de: OrigenCambio | "";
  /** La tarifa, el cliente o el tipo. Vacío: todos. */
  id: string;
  articulo: string;
  familia: string;
  texto: string;
  usuario: string;
  proceso: ProcesoPrecio | "";
  situacion: SituacionCambio;
  agrupar: AgrupacionCambios;
}

/** Cuándo se cambió, con la hora de la península, que es la que marca el día del informe: «22/12/2026 16:22». */
export function cuandoCambio(instante: string): string {
  const p = Object.fromEntries(
    new Intl.DateTimeFormat("es-ES", { timeZone: "Europe/Madrid", year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit", hourCycle: "h23" })
      .formatToParts(new Date(instante)).map((x) => [x.type, x.value]),
  );
  return `${p.day}/${p.month}/${p.year} ${p.hour}:${p.minute}`;
}

/** Hace unos días, contando desde otro. */
export function diasAntes(iso: string, dias: number): string {
  const d = new Date(`${iso}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() - dias);
  return d.toISOString().slice(0, 10);
}

export const filtrosCambiosIniciales = (de: Partial<Pick<FiltrosCambios, "de" | "id" | "articulo">> = {}, hoy = hoyIso()): FiltrosCambios => ({
  // De uno solo se quiere ver su historia; de todos, lo último.
  desde: diasAntes(hoy, de.id || de.articulo ? 365 : 30), hasta: hoy, de: "", id: "", articulo: "", familia: "", texto: "", usuario: "", proceso: "", situacion: "Todas", agrupar: "Dia", ...de,
});

/** De qué son los cambios que pide la dirección: «?tarifa=…», «?cliente=…», «?tipoCliente=…» y «?articulo=…». */
export function cambiosDeLaRuta(p: URLSearchParams): Pick<FiltrosCambios, "de" | "id" | "articulo"> {
  const [de, id] = ([["Tarifa", p.get("tarifa")], ["Cliente", p.get("cliente")], ["TipoCliente", p.get("tipoCliente")]] as const).find(([, v]) => v) ?? ["", ""];
  return { de, id: id ?? "", articulo: p.get("articulo") ?? "" };
}

export function consultaCambios(f: FiltrosCambios, limite?: number): string {
  const p = new URLSearchParams();
  for (const [clave, valor] of [["desde", f.desde], ["hasta", f.hasta], ["de", f.de], ["id", f.id], ["articulo", f.articulo], ["familia", f.familia], ["texto", f.texto.trim()], ["usuario", f.usuario], ["proceso", f.proceso]] as const) {
    if (valor) p.set(clave, valor);
  }
  if (f.situacion !== "Todas") p.set("situacion", f.situacion);
  p.set("agrupar", f.agrupar);
  if (limite) p.set("limite", String(limite));
  return `?${p.toString()}`;
}

export const hayFiltrosCambios = (f: FiltrosCambios) => !!(f.de || f.id || f.articulo || f.familia || f.texto.trim() || f.usuario || f.proceso || f.situacion !== "Todas");

export const cuantosCambios = (n: number) => (n === 1 ? "1 cambio" : `${n.toLocaleString("es-ES")} cambios`);
