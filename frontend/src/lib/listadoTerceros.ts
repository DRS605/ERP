import { api } from "./cliente";
import type { TipoAcreedor } from "./tipos";

/** Qué terceros se listan (GET /informes/terceros?clase=…). */
export type ClaseListado = "Clientes" | "Proveedores" | "Acreedores" | "ProveedoresYAcreedores";

/** Cómo se agrupan los terceros del listado. Comercial y zona, solo en clientes. */
export type AgrupacionListado = "Ninguna" | "Comercial" | "Zona" | "Tipo" | "Provincia" | "Pais";

/** Orden de los terceros dentro de cada grupo. */
export type OrdenListado = "Nombre" | "Codigo" | "CodigoPostal" | "Poblacion";

/** Terceros de alta, de baja o todos. */
export type EstadoListado = "Alta" | "Baja" | "Todos";

/** Los clientes potenciales (aún sin ventas) se incluyen, se listan solos o se excluyen. */
export type PotencialesListado = "Incluir" | "Solo" | "Excluir";

export type NivelBloqueo = "Bloqueo" | "Aviso";

/** Consentimiento de comunicaciones comerciales del tercero (art. 21 LSSI). */
export type ComunicacionesTercero = "SinIndicar" | "Acepta" | "Rechaza";

/** Filtro por el consentimiento: «» todos. */
export type ComunicacionesListado = "" | "Acepta" | "SinIndicar" | "Rechaza" | "NoRechaza";

export const COMUNICACIONES_LISTADO: { valor: ComunicacionesListado; nombre: string }[] = [
  { valor: "", nombre: "Todos" },
  { valor: "Acepta", nombre: "Aceptan" },
  { valor: "SinIndicar", nombre: "Sin indicar" },
  { valor: "Rechaza", nombre: "No aceptan" },
  { valor: "NoRechaza", nombre: "Todos, excepto los que no aceptan" },
];

export const CLASES: { valor: ClaseListado; nombre: string }[] = [
  { valor: "Clientes", nombre: "Clientes" },
  { valor: "Proveedores", nombre: "Proveedores" },
  { valor: "Acreedores", nombre: "Acreedores" },
  { valor: "ProveedoresYAcreedores", nombre: "Proveedores y acreedores" },
];

const TODAS_AGRUPACIONES: { valor: AgrupacionListado; nombre: string; soloClientes?: boolean }[] = [
  { valor: "Ninguna", nombre: "Sin agrupar" },
  { valor: "Comercial", nombre: "Comercial", soloClientes: true },
  { valor: "Zona", nombre: "Zona de reparto", soloClientes: true },
  { valor: "Tipo", nombre: "Tipo" },
  { valor: "Provincia", nombre: "Provincia" },
  { valor: "Pais", nombre: "País" },
];

/** Agrupaciones que admite la clase: comercial y zona solo existen en los clientes. */
export const agrupacionesDe = (clase: ClaseListado) => TODAS_AGRUPACIONES.filter((a) => clase === "Clientes" || !a.soloClientes);

export const ORDENES: { valor: OrdenListado; nombre: string }[] = [
  { valor: "Nombre", nombre: "Nombre" },
  { valor: "Codigo", nombre: "Código" },
  { valor: "CodigoPostal", nombre: "Código postal" },
  { valor: "Poblacion", nombre: "Población" },
];

export const ESTADOS: { valor: EstadoListado; nombre: string }[] = [
  { valor: "Alta", nombre: "De alta" },
  { valor: "Baja", nombre: "De baja" },
  { valor: "Todos", nombre: "Todos" },
];

export const POTENCIALES: { valor: PotencialesListado; nombre: string }[] = [
  { valor: "Incluir", nombre: "Con potenciales" },
  { valor: "Solo", nombre: "Solo potenciales" },
  { valor: "Excluir", nombre: "Sin potenciales" },
];

/** Valor de comercial, zona o tipo que pide los terceros que no tienen ninguno. */
export const SIN_ASIGNAR = "sin";

export const esDeClientes = (clase: ClaseListado) => clase === "Clientes";
export const conAcreedores = (clase: ClaseListado) => clase === "Acreedores" || clase === "ProveedoresYAcreedores";

/** Nombre de la clase en plural y en minúsculas («proveedores y acreedores»). */
export function plural(clase: ClaseListado): string {
  switch (clase) {
    case "Proveedores":
      return "proveedores";
    case "Acreedores":
      return "acreedores";
    case "ProveedoresYAcreedores":
      return "proveedores y acreedores";
    default:
      return "clientes";
  }
}

/** «1 cliente», «3 proveedores», «2 terceros» (proveedores y acreedores juntos). */
export function cuenta(n: number, clase: ClaseListado): string {
  const [uno, varios] =
    clase === "Clientes" ? ["cliente", "clientes"] : clase === "Proveedores" ? ["proveedor", "proveedores"] : clase === "Acreedores" ? ["acreedor", "acreedores"] : ["tercero", "terceros"];
  return `${n} ${n === 1 ? uno : varios}`;
}

export interface LineaListadoTerceros {
  id: string;
  sujetoId: string | null;
  codigo: string | null;
  nombre: string;
  nombreComercial: string | null;
  nif: string | null;
  calle: string | null;
  codigoPostal: string | null;
  poblacion: string | null;
  provincia: string | null;
  pais: string | null;
  telefono: string | null;
  movil: string | null;
  email: string | null;
  web: string | null;
  contacto: string | null;
  comercialId: string | null;
  comercial: string | null;
  zonaId: string | null;
  zona: string | null;
  tipo: string | null;
  formaPago: string | null;
  activo: boolean;
  fechaAlta: string | null;
  fechaBaja: string | null;
  potencial: boolean;
  esAcreedor: boolean;
  tipoAcreedor: TipoAcreedor | null;
  bloqueo: NivelBloqueo | null;
  motivoBloqueo: string | null;
  /** Si acepta comunicaciones comerciales y desde cuándo. */
  comunicaciones?: ComunicacionesTercero;
  fechaComunicaciones?: string | null;
  /** Domicilio en una línea («Calle, CP Población (Provincia)»). */
  domicilio: string | null;
}

export interface GrupoListadoTerceros {
  clave: string;
  nombre: string;
  terceros: LineaListadoTerceros[];
}

export interface ResumenListadoTerceros {
  total: number;
  conEmail: number;
  conTelefono: number;
  conBloqueo: number;
  deBaja: number;
  potenciales: number;
}

/** Listado de terceros (GET /informes/terceros). */
export interface ListadoTerceros {
  clase: ClaseListado;
  titulo: string;
  fecha: string;
  agrupacion: AgrupacionListado;
  orden: OrdenListado;
  filtros: string[];
  grupos: GrupoListadoTerceros[];
  resumen: ResumenListadoTerceros;
}

/** Filtros de la pantalla tal como se editan. El email: «» todos, «si» con email, «no» sin email. */
export interface FiltrosListado {
  clase: ClaseListado;
  texto: string;
  comercial: string;
  zona: string;
  tipo: string;
  provincia: string;
  pais: string;
  cpDesde: string;
  cpHasta: string;
  altaDesde: string;
  altaHasta: string;
  estado: EstadoListado;
  potenciales: PotencialesListado;
  tipoAcreedor: TipoAcreedor | "";
  soloBloqueados: boolean;
  email: "" | "si" | "no";
  comunicaciones: ComunicacionesListado;
  agrupar: AgrupacionListado;
  orden: OrdenListado;
}

export const filtrosListadoIniciales = (clase: ClaseListado = "Clientes"): FiltrosListado => ({
  clase,
  texto: "",
  comercial: "",
  zona: "",
  tipo: "",
  provincia: "",
  pais: "",
  cpDesde: "",
  cpHasta: "",
  altaDesde: "",
  altaHasta: "",
  estado: "Alta",
  potenciales: "Incluir",
  tipoAcreedor: "",
  soloBloqueados: false,
  email: "",
  comunicaciones: "",
  agrupar: "Ninguna",
  orden: "Nombre",
});

/** La clase del parámetro de la dirección (?clase=proveedores), o null si no es ninguna. */
export function claseDeTexto(texto: string | null | undefined): ClaseListado | null {
  const t = (texto ?? "").trim().toLowerCase();
  return CLASES.find((c) => c.valor.toLowerCase() === t)?.valor ?? null;
}

/**
 * Cambia la clase y quita lo que no se aplica a la nueva: comercial, zona y potenciales son de clientes; el tipo de
 * acreedor, de acreedores; el tipo de tercero depende de la clase.
 */
export function cambiarClase(f: FiltrosListado, clase: ClaseListado): FiltrosListado {
  if (f.clase === clase) return f;
  const clientes = esDeClientes(clase);
  return {
    ...f,
    clase,
    comercial: clientes ? f.comercial : "",
    zona: clientes ? f.zona : "",
    potenciales: clientes ? f.potenciales : "Incluir",
    tipo: esDeClientes(f.clase) === clientes ? f.tipo : "",
    tipoAcreedor: conAcreedores(clase) ? f.tipoAcreedor : "",
    agrupar: agrupacionesDe(clase).some((a) => a.valor === f.agrupar) ? f.agrupar : "Ninguna",
  };
}

/** ¿Están al revés el código postal o las fechas de alta? Entonces no se consulta. */
export function rangoInvalido(f: FiltrosListado): string | null {
  if (f.cpDesde.trim() && f.cpHasta.trim() && f.cpDesde.trim() > f.cpHasta.trim()) return "El código postal inicial es posterior al final.";
  if (f.altaDesde && f.altaHasta && f.altaDesde > f.altaHasta) return "La fecha de alta inicial es posterior a la final.";
  return null;
}

/** Consulta de la API (sin «?» si no hay nada); solo lleva lo que se ha cambiado y lo que se aplica a la clase. */
export function consultaListado(f: FiltrosListado): string {
  const p = new URLSearchParams();
  const clientes = esDeClientes(f.clase);
  if (!clientes) p.set("clase", f.clase);
  if (f.texto.trim()) p.set("texto", f.texto.trim());
  if (clientes && f.comercial) p.set("comercial", f.comercial);
  if (clientes && f.zona) p.set("zona", f.zona);
  if (f.tipo) p.set("tipo", f.tipo);
  if (f.provincia) p.set("provincia", f.provincia);
  if (f.pais) p.set("pais", f.pais);
  if (f.cpDesde.trim()) p.set("cpDesde", f.cpDesde.trim());
  if (f.cpHasta.trim()) p.set("cpHasta", f.cpHasta.trim());
  if (f.altaDesde) p.set("altaDesde", f.altaDesde);
  if (f.altaHasta) p.set("altaHasta", f.altaHasta);
  if (f.estado !== "Alta") p.set("estado", f.estado);
  if (clientes && f.potenciales !== "Incluir") p.set("potenciales", f.potenciales);
  if (conAcreedores(f.clase) && f.tipoAcreedor) p.set("tipoAcreedor", f.tipoAcreedor);
  if (f.soloBloqueados) p.set("soloBloqueados", "true");
  if (f.email) p.set("conEmail", f.email === "si" ? "true" : "false");
  if (f.comunicaciones) p.set("comunicaciones", f.comunicaciones);
  if (f.agrupar !== "Ninguna") p.set("agrupar", f.agrupar);
  if (f.orden !== "Nombre") p.set("orden", f.orden);
  const q = p.toString();
  return q ? `?${q}` : "";
}

/** ¿Hay algún filtro puesto (sin contar la clase, la agrupación ni el orden)? */
export const hayFiltros = (f: FiltrosListado) =>
  consultaListado({ ...f, agrupar: "Ninguna", orden: "Nombre" }) !== consultaListado(filtrosListadoIniciales(f.clase));

/** Ficha del tercero: la del cliente, la del acreedor o la del proveedor. */
export function rutaFicha(l: LineaListadoTerceros, clase: ClaseListado): string {
  if (esDeClientes(clase)) return `/clientes/${l.id}`;
  return `${l.esAcreedor ? "/acreedores" : "/proveedores"}/${l.id}`;
}

export type FormatoListado = "pdf" | "detalle" | "csv";

/** Nombre del archivo («listado-clientes-20261221.pdf», «detalle-proveedores-y-acreedores-20261221.pdf»). */
export function nombreArchivoListado(listado: Pick<ListadoTerceros, "clase" | "fecha">, formato: FormatoListado): string {
  const que = formato === "detalle" ? "detalle" : "listado";
  const ext = formato === "csv" ? "csv" : "pdf";
  return `${que}-${plural(listado.clase).replace(/ /g, "-")}-${listado.fecha.slice(0, 10).replace(/-/g, "")}.${ext}`;
}

/** Ruta de la API del impreso, del detalle o de la exportación con los mismos filtros. */
export function rutaDescarga(formato: FormatoListado, consulta: string, unaPorPagina = false): string {
  if (formato !== "detalle") return `/informes/terceros/${formato}${consulta}`;
  const extra = unaPorPagina ? `${consulta ? "&" : "?"}unaPorPagina=true` : "";
  return `/informes/terceros/detalle/pdf${consulta}${extra}`;
}

// ---- Etiquetas de correspondencia (T7e3b) ----

/** Formato de hoja A4 de etiquetas (GET /informes/terceros/etiquetas/formatos). */
export interface FormatoEtiquetas {
  codigo: string;
  nombre: string;
  columnas: number;
  filas: number;
  ancho: number;
  alto: number;
  porHoja: number;
}

export type DireccionEtiqueta = "Fiscal" | "Envio";

/** Cómo se imprimen las etiquetas. */
export interface OpcionesEtiquetas {
  formato: string;
  direccion: DireccionEtiqueta;
  conContacto: boolean;
  nombreComercial: boolean;
  posicion: number;
  copias: number;
}

export const opcionesEtiquetasIniciales = (): OpcionesEtiquetas => ({
  formato: "70x37",
  direccion: "Fiscal",
  conContacto: true,
  nombreComercial: false,
  posicion: 1,
  copias: 1,
});

export interface EtiquetaTercero {
  id: string;
  codigo: string | null;
  nombre: string;
  lineas: string[];
  deEnvio: boolean;
}

/** Etiquetas de los terceros del listado (GET /informes/terceros/etiquetas). */
export interface EtiquetasTerceros {
  titulo: string;
  formato: FormatoEtiquetas;
  direccion: DireccionEtiqueta;
  posicion: number;
  copias: number;
  etiquetas: EtiquetaTercero[];
  sinDireccion: string[];
  totalEtiquetas: number;
  hojas: number;
}

/** Añade parámetros a una consulta que puede venir vacía o con «?». */
function anadir(consulta: string, p: URLSearchParams): string {
  const extra = p.toString();
  if (!extra) return consulta;
  return consulta ? `${consulta}&${extra}` : `?${extra}`;
}

/** Consulta de las etiquetas: los filtros del listado y solo las opciones distintas de las de partida. */
export function consultaEtiquetas(consulta: string, o: OpcionesEtiquetas): string {
  const d = opcionesEtiquetasIniciales();
  const p = new URLSearchParams();
  if (o.formato !== d.formato) p.set("formato", o.formato);
  if (o.direccion !== d.direccion) p.set("direccion", o.direccion);
  if (!o.conContacto) p.set("conContacto", "false");
  if (o.nombreComercial) p.set("nombreComercial", "true");
  if (o.posicion !== 1) p.set("posicion", String(o.posicion));
  if (o.copias !== 1) p.set("copias", String(o.copias));
  return anadir(consulta, p);
}

// ---- Mailing (T7e3b) ----

export interface DestinatarioMailing {
  id: string;
  codigo: string | null;
  nombre: string;
  email: string;
  contacto: string | null;
  poblacion: string | null;
  provincia: string | null;
  comunicaciones: ComunicacionesTercero;
  fechaComunicaciones: string | null;
}

/** Destinatarios del mailing a los terceros del listado (GET /informes/terceros/mailing). */
export interface MailingTerceros {
  titulo: string;
  incluyeSinIndicar: boolean;
  total: number;
  destinatarios: DestinatarioMailing[];
  excluidos: { rechazan: number; sinConsentimiento: number; sinEmail: number; repetidos: number; total: number };
}

export function consultaMailing(consulta: string, incluirSinIndicar: boolean): string {
  const p = new URLSearchParams();
  if (incluirSinIndicar) p.set("incluirSinIndicar", "true");
  return anadir(consulta, p);
}

/** Los emails para pegar en «CCO»: separados por «; ». */
export const listaEmails = (m: Pick<MailingTerceros, "destinatarios">) => m.destinatarios.map((d) => d.email).join("; ");

/** «etiquetas-clientes-20261221.pdf», «mailing-proveedores-20261221.csv». */
export function nombreArchivoCorrespondencia(que: "etiquetas" | "mailing", clase: ClaseListado, fechaIso: string): string {
  return `${que}-${plural(clase).replace(/ /g, "-")}-${fechaIso.slice(0, 10).replace(/-/g, "")}.${que === "etiquetas" ? "pdf" : "csv"}`;
}

/** Descarga el listado (PDF), el detalle de datos (PDF) o la exportación (CSV). */
export async function descargarListado(ruta: string, archivo: string, body?: unknown) {
  const blob = await (body === undefined ? api.archivo(ruta) : api.archivo(ruta, body));
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = archivo;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
