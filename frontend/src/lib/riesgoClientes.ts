import { api } from "./cliente";
import type { EstadoRiesgo } from "./tipos";

/** Cómo se agrupan los clientes del informe de riesgo (GET /informes/riesgo-clientes?agrupar=…). */
export type AgrupacionRiesgo = "Ninguna" | "Comercial" | "Zona" | "Tipo" | "Estado";

/** Orden de los clientes dentro de cada grupo. */
export type OrdenRiesgo = "Consumo" | "Riesgo" | "Vencido" | "Antiguedad" | "Nombre" | "Codigo";

export type NivelBloqueo = "Bloqueo" | "Aviso";

export const AGRUPACIONES: { valor: AgrupacionRiesgo; nombre: string }[] = [
  { valor: "Ninguna", nombre: "Sin agrupar" },
  { valor: "Comercial", nombre: "Comercial" },
  { valor: "Zona", nombre: "Zona de reparto" },
  { valor: "Tipo", nombre: "Tipo de cliente" },
  { valor: "Estado", nombre: "Estado del riesgo" },
];

export const ORDENES: { valor: OrdenRiesgo; nombre: string }[] = [
  { valor: "Consumo", nombre: "Consumo del límite" },
  { valor: "Riesgo", nombre: "Riesgo" },
  { valor: "Vencido", nombre: "Importe vencido" },
  { valor: "Antiguedad", nombre: "Días de vencimiento" },
  { valor: "Nombre", nombre: "Nombre" },
  { valor: "Codigo", nombre: "Código" },
];

/** Estados en el orden en que se piden y se agrupan: lo más urgente primero. */
export const ESTADOS_FILTRO: { valor: EstadoRiesgo; nombre: string }[] = [
  { valor: "Superado", nombre: "Límite superado" },
  { valor: "CercaDelLimite", nombre: "Cerca del límite" },
  { valor: "Holgado", nombre: "Holgado" },
  { valor: "SinLimite", nombre: "Sin límite" },
];

/** Valor de comercial, zona o tipo que pide los clientes que no tienen ninguno. */
export const SIN_ASIGNAR = "sin";

export interface LineaInformeRiesgo {
  clienteId: string;
  codigo: string | null;
  nombre: string;
  poblacion: string | null;
  comercialId: string | null;
  comercial: string | null;
  zonaId: string | null;
  zona: string | null;
  tipo: string | null;
  activo: boolean;
  limite: number | null;
  avalVigente: number;
  vencido: number;
  diasVencido: number;
  porVencer: number;
  abonosPendientes: number;
  carteraInicial: number;
  servidoSinFacturar: number;
  pedidoSinServir: number;
  riesgo: number;
  disponible: number | null;
  porcentajeConsumido: number | null;
  descubierto: number;
  estado: EstadoRiesgo;
  bloqueo: NivelBloqueo | null;
  motivoBloqueo: string | null;
}

export interface TotalesInformeRiesgo {
  clientes: number;
  limite: number;
  avalVigente: number;
  vencido: number;
  porVencer: number;
  servidoSinFacturar: number;
  pedidoSinServir: number;
  riesgo: number;
  descubierto: number;
  superados: number;
  cercaDelLimite: number;
  conVencido: number;
  bloqueados: number;
}

export interface GrupoInformeRiesgo {
  clave: string;
  nombre: string;
  clientes: LineaInformeRiesgo[];
  totales: TotalesInformeRiesgo;
}

/** Informe de riesgo de clientes (GET /informes/riesgo-clientes). */
export interface InformeRiesgoClientes {
  aLaFecha: string;
  incluyeServidoSinFacturar: boolean;
  incluyePedidosSinServir: boolean;
  agrupacion: AgrupacionRiesgo;
  filtros: string[];
  grupos: GrupoInformeRiesgo[];
  totales: TotalesInformeRiesgo;
}

/** Filtros de la pantalla, tal como se editan (los importes y días, como texto del campo). */
export interface FiltrosRiesgo {
  comercial: string;
  zona: string;
  tipo: string;
  estados: EstadoRiesgo[];
  soloVencido: boolean;
  soloLimite: boolean;
  soloBloqueados: boolean;
  bajas: boolean;
  riesgoMinimo: string;
  diasMinimo: string;
  agrupar: AgrupacionRiesgo;
  orden: OrdenRiesgo;
}

export const filtrosRiesgoIniciales = (): FiltrosRiesgo => ({
  comercial: "",
  zona: "",
  tipo: "",
  estados: [],
  soloVencido: false,
  soloLimite: false,
  soloBloqueados: false,
  bajas: false,
  riesgoMinimo: "",
  diasMinimo: "",
  agrupar: "Ninguna",
  orden: "Consumo",
});

/** Número del campo («1.500,50», «1500.5») o null si está vacío o no es un número. */
export function numeroDeCampo(texto: string): number | null {
  const limpio = texto.trim().replace(/\s/g, "");
  if (!limpio) return null;
  const normal = limpio.includes(",") ? limpio.replace(/\./g, "").replace(",", ".") : limpio;
  const n = Number(normal);
  return Number.isFinite(n) ? n : null;
}

/** Consulta de la API para los filtros (sin «?» si no hay ninguno); solo lleva lo que se ha cambiado. */
export function consultaRiesgo(f: FiltrosRiesgo): string {
  const p = new URLSearchParams();
  if (f.comercial) p.set("comercial", f.comercial);
  if (f.zona) p.set("zona", f.zona);
  if (f.tipo) p.set("tipo", f.tipo);
  if (f.estados.length > 0) p.set("estados", f.estados.join(","));
  if (f.soloVencido) p.set("soloVencido", "true");
  if (f.soloLimite) p.set("soloLimite", "true");
  if (f.soloBloqueados) p.set("soloBloqueados", "true");
  if (f.bajas) p.set("bajas", "true");
  const riesgo = numeroDeCampo(f.riesgoMinimo);
  if (riesgo != null && riesgo > 0) p.set("riesgoMinimo", String(riesgo));
  const dias = numeroDeCampo(f.diasMinimo);
  if (dias != null && dias > 0) p.set("diasMinimo", String(Math.trunc(dias)));
  if (f.agrupar !== "Ninguna") p.set("agrupar", f.agrupar);
  if (f.orden !== "Consumo") p.set("orden", f.orden);
  const q = p.toString();
  return q ? `?${q}` : "";
}

/** Nombre del archivo del impreso o de la exportación («riesgo-clientes-20261221.pdf»). */
export const nombreArchivoRiesgo = (aLaFecha: string, ext: "pdf" | "csv") => `riesgo-clientes-${aLaFecha.slice(0, 10).replace(/-/g, "")}.${ext}`;

/** Descarga el impreso (PDF) o la exportación (CSV) del informe con los mismos filtros. */
export async function descargarInformeRiesgo(formato: "pdf" | "csv", consulta: string, archivo: string) {
  const blob = await api.archivo(`/informes/riesgo-clientes/${formato}${consulta}`);
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = archivo;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
