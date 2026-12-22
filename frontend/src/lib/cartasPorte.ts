import { api } from "./cliente";
import type { CondicionPortes } from "./tipos";
import { hoyIso } from "./hoy";
import { puntosAdr, PUNTOS_MAXIMOS, type MedidaAdr, type RegimenAdr } from "./peligrosas";
import { guardarFichero, type Deca, type EstadoDeca, type ExencionDeca } from "./deca";

// T7c2b: carta de porte como documento de control del transporte (Orden FOM/2861/2012), con el transportista, el
// vehículo, el remolque y el conductor elegidos de la ficha del transportista.

export type ModalidadTransporte = "Carretera" | "Agencia" | "MediosPropios";
export type EstadoCartaPorte = "Emitida" | "Anulada";

export const MODALIDADES: { valor: ModalidadTransporte; nombre: string }[] = [
  { valor: "Carretera", nombre: "Transporte por carretera" },
  { valor: "Agencia", nombre: "Agencia de transporte" },
  { valor: "MediosPropios", nombre: "Medios propios" },
];
export const nombreModalidad = (m: ModalidadTransporte) => MODALIDADES.find((x) => x.valor === m)?.nombre ?? m;

export const PORTES: { valor: CondicionPortes; nombre: string }[] = [
  { valor: "NoAplica", nombre: "Sin indicar" },
  { valor: "Pagados", nombre: "Pagados" },
  { valor: "Debidos", nombre: "Debidos" },
];

/** La mercancía peligrosa de una línea. */
export interface AdrLinea {
  /** En el orden del ADR: «UN 1263 PINTURA, 3, II, (D/E)». */
  texto: string;
  numeroOnu: string | null;
  categoria: number | null;
  /** Litros o kilos en total. */
  cantidad: number | null;
  medida: MedidaAdr;
  regimen: RegimenAdr;
}

export interface LineaCartaPorte {
  descripcion: string;
  bultos: number;
  pesoKg: number;
  lote: string | null;
  embalaje: string | null;
  /** El artículo del que salen sus datos; null si se escribió. */
  productoId: string | null;
  cantidad: number | null;
  unidad: string | null;
  volumenM3: number | null;
  adr: AdrLinea | null;
}

/** Lo que lleva de una categoría de transporte. `puntos` null = no tiene exención. */
export interface CategoriaAdr {
  categoria: number;
  litros: number;
  kilos: number;
  puntos: number | null;
}

export interface ResumenAdr {
  categorias: CategoriaAdr[];
  puntos: number;
  /** Hacen falta el certificado ADR del conductor y los paneles naranja. */
  pideAdr: boolean;
  kilosLimitada: number;
}

export interface CartaPorte {
  id: string;
  numeroCompleto: string;
  serie: string | null;
  fechaExpedicion: string;
  estado: EstadoCartaPorte;
  motivoAnulacion: string | null;
  anuladaEn: string | null;
  remitenteNombre: string;
  remitenteNif: string | null;
  remitenteDomicilio: string | null;
  destinatarioClienteId: string | null;
  destinatarioNombre: string;
  destinatarioNif: string | null;
  destinatarioDomicilio: string | null;
  modalidad: ModalidadTransporte;
  transportistaId: string | null;
  transportistaNombre: string | null;
  transportistaNif: string | null;
  transportistaDomicilio: string | null;
  transportistaAutorizacion: string | null;
  matricula: string | null;
  vehiculoDescripcion: string | null;
  requiereRemolque: boolean;
  matriculaRemolque: string | null;
  remolqueDescripcion: string | null;
  conductorNombre: string | null;
  conductorDocumento: string | null;
  conductorAdrHasta: string | null;
  lugarOrigen: string;
  lugarDestino: string;
  fechaCarga: string | null;
  fechaEntrega: string | null;
  portes: CondicionPortes;
  temperatura: string | null;
  observaciones: string | null;
  autorizacionEspecial: string | null;
  exencionDeca: ExencionDeca;
  estadoDeca: EstadoDeca;
  /** El documento electrónico de control, si se ha emitido. */
  deca: Deca | null;
  albaranId: string | null;
  albaranNumero: string | null;
  totalBultos: number;
  totalPesoKg: number;
  totalVolumenM3: number | null;
  adr: ResumenAdr | null;
  datosPendientes: string[];
  creadoEn: string;
  actualizadoEn: string;
  lineas: LineaCartaPorte[];
}

export interface CartaPorteResumen {
  id: string;
  numeroCompleto: string;
  fechaExpedicion: string;
  estado: EstadoCartaPorte;
  destinatarioNombre: string;
  lugarDestino: string;
  modalidad: ModalidadTransporte;
  transportistaNombre: string | null;
  matricula: string | null;
  matriculaRemolque: string | null;
  conductorNombre: string | null;
  fechaCarga: string | null;
  totalBultos: number;
  totalPesoKg: number;
  datosPendientes: number;
  albaranNumero: string | null;
  /** Lleva mercancía peligrosa que no está exenta. */
  llevaAdr: boolean;
  estadoDeca: EstadoDeca;
}

/** Un albarán de venta sin carta de porte (GET /cartas-porte/albaranes). */
export interface AlbaranSinCarta {
  id: string;
  numeroCompleto: string;
  fecha: string;
  referencia: string | null;
  clienteNombre: string;
  direccionEnvio: string | null;
  transportistaNombre: string | null;
  lineas: number;
}

/** La carta que sale de un albarán, sin guardar (GET /cartas-porte/propuesta). */
export interface PropuestaCarta {
  carta: CartaPorte;
  yaEmitidas: { id: string; numeroCompleto: string; fechaExpedicion: string }[];
}

/** La mercancía peligrosa mientras se edita. */
export interface FilaAdr {
  texto: string;
  numeroOnu: string;
  categoria: string;
  cantidad: string;
  medida: MedidaAdr;
  regimen: RegimenAdr;
}

export interface FilaMercancia {
  clave: string;
  /** Vacío: escrita. */
  productoId: string;
  descripcion: string;
  cantidad: string;
  unidad: string;
  lote: string;
  embalaje: string;
  bultos: string;
  pesoKg: string;
  volumenM3: string;
  adr: FilaAdr | null;
}

/** Lo que se edita en la ficha. Un id vacío (cliente, transportista, vehículo…) significa «escrito a mano». */
export interface FormularioCarta {
  fechaExpedicion: string;
  destinatarioClienteId: string;
  destinatarioNombre: string;
  destinatarioNif: string;
  destinatarioDomicilio: string;
  lugarOrigen: string;
  lugarDestino: string;
  fechaCarga: string;
  fechaEntrega: string;
  portes: CondicionPortes;
  modalidad: ModalidadTransporte;
  transportistaId: string;
  transportistaNombre: string;
  transportistaNif: string;
  transportistaDomicilio: string;
  transportistaAutorizacion: string;
  vehiculoId: string;
  matricula: string;
  remolqueId: string;
  matriculaRemolque: string;
  conductorId: string;
  conductorNombre: string;
  conductorDocumento: string;
  conductorAdrHasta: string;
  temperatura: string;
  observaciones: string;
  autorizacionEspecial: string;
  exencionDeca: ExencionDeca;
  /** El albarán del que sale; vacío si no sale de ninguno. */
  albaranId: string;
  lineas: FilaMercancia[];
}

let contador = 0;
const nuevaClave = () => `m${++contador}`;

export const mercanciaVacia = (): FilaMercancia => ({
  clave: nuevaClave(), productoId: "", descripcion: "", cantidad: "", unidad: "", lote: "", embalaje: "", bultos: "", pesoKg: "", volumenM3: "", adr: null,
});
export const adrVacio = (): FilaAdr => ({ texto: "", numeroOnu: "", categoria: "", cantidad: "", medida: "Kilos", regimen: "Completo" });

/** Sin nada escrito: no se guarda. */
export const mercanciaSinDatos = (l: FilaMercancia) => ![l.descripcion, l.cantidad, l.lote, l.embalaje, l.bultos, l.pesoKg, l.volumenM3, l.adr?.texto ?? ""].some((v) => v.trim());

export const formularioVacio = (hoy = hoyIso()): FormularioCarta => ({
  fechaExpedicion: hoy, destinatarioClienteId: "", destinatarioNombre: "", destinatarioNif: "", destinatarioDomicilio: "", lugarOrigen: "",
  lugarDestino: "", fechaCarga: hoy, fechaEntrega: "", portes: "NoAplica", modalidad: "Carretera", transportistaId: "", transportistaNombre: "",
  transportistaNif: "", transportistaDomicilio: "", transportistaAutorizacion: "", vehiculoId: "", matricula: "", remolqueId: "",
  matriculaRemolque: "", conductorId: "", conductorNombre: "", conductorDocumento: "", conductorAdrHasta: "", temperatura: "", observaciones: "",
  autorizacionEspecial: "", exencionDeca: "Ninguna", albaranId: "",
  lineas: [mercanciaVacia()],
});

export const numeroTexto = (n: number | null) => (n ? String(n).replace(".", ",") : "");

/** Una línea de la carta para editarla. */
export const filaMercancia = (l: LineaCartaPorte): FilaMercancia => ({
  clave: nuevaClave(), productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: numeroTexto(l.cantidad), unidad: l.unidad ?? "", lote: l.lote ?? "", embalaje: l.embalaje ?? "",
  bultos: String(l.bultos), pesoKg: numeroTexto(l.pesoKg), volumenM3: numeroTexto(l.volumenM3), adr: l.adr && filaAdr(l.adr),
});
export const filaAdr = (a: AdrLinea): FilaAdr => ({
  texto: a.texto, numeroOnu: a.numeroOnu ?? "", categoria: a.categoria === null ? "" : String(a.categoria), cantidad: numeroTexto(a.cantidad), medida: a.medida, regimen: a.regimen,
});

/** El número ONU de una mercancía peligrosa: el que se lee en su descripción. */
const onuDe = (a: FilaAdr) => /\bUN\s*(\d{4})\b/i.exec(a.texto)?.[1] ?? null;

/** Lo que suma el vehículo de mercancías peligrosas. Null = no lleva ninguna. */
export function resumenAdr(lineas: FilaMercancia[]): ResumenAdr | null {
  const peligrosas = lineas.filter((l) => l.adr);
  if (!peligrosas.length) return null;
  const valor = (t: string) => leerNumero(t) || 0;
  const categorias = new Map<number, CategoriaAdr>();
  for (const { adr } of peligrosas) {
    if (!adr || adr.regimen !== "Completo" || adr.categoria === "") continue;
    const categoria = Number(adr.categoria);
    const lleva = valor(adr.cantidad);
    const porUnidad = puntosAdr(categoria, onuDe(adr));
    const suma = categorias.get(categoria) ?? { categoria, litros: 0, kilos: 0, puntos: porUnidad === null ? null : 0 };
    if (adr.medida === "Litros") suma.litros += lleva;
    else suma.kilos += lleva;
    if (porUnidad !== null) suma.puntos = (suma.puntos ?? 0) + porUnidad * lleva;
    categorias.set(categoria, suma);
  }
  const todas = [...categorias.values()].sort((a, b) => a.categoria - b.categoria);
  const puntos = todas.reduce((s, c) => s + (c.puntos ?? 0), 0);
  return {
    categorias: todas,
    puntos,
    pideAdr: puntos > PUNTOS_MAXIMOS || todas.some((c) => c.puntos === null),
    kilosLimitada: peligrosas.filter((l) => l.adr?.regimen === "CantidadLimitada").reduce((s, l) => s + valor(l.pesoKg), 0),
  };
}

export function formularioDe(c: CartaPorte): FormularioCarta {
  return {
    fechaExpedicion: c.fechaExpedicion, destinatarioClienteId: c.destinatarioClienteId ?? "", destinatarioNombre: c.destinatarioNombre,
    destinatarioNif: c.destinatarioNif ?? "", destinatarioDomicilio: c.destinatarioDomicilio ?? "", lugarOrigen: c.lugarOrigen,
    lugarDestino: c.lugarDestino, fechaCarga: c.fechaCarga ?? "", fechaEntrega: c.fechaEntrega ?? "", portes: c.portes, modalidad: c.modalidad,
    transportistaId: c.transportistaId ?? "", transportistaNombre: c.transportistaNombre ?? "", transportistaNif: c.transportistaNif ?? "",
    transportistaDomicilio: c.transportistaDomicilio ?? "", transportistaAutorizacion: c.transportistaAutorizacion ?? "", vehiculoId: "",
    matricula: c.matricula ?? "", remolqueId: "", matriculaRemolque: c.matriculaRemolque ?? "", conductorId: "", conductorNombre: c.conductorNombre ?? "",
    conductorDocumento: c.conductorDocumento ?? "", conductorAdrHasta: c.conductorAdrHasta ?? "", temperatura: c.temperatura ?? "", observaciones: c.observaciones ?? "",
    autorizacionEspecial: c.autorizacionEspecial ?? "", exencionDeca: c.exencionDeca, albaranId: c.albaranId ?? "",
    lineas: c.lineas.length ? c.lineas.map(filaMercancia) : [mercanciaVacia()],
  };
}

/** Si la ficha dice algo distinto de lo guardado. Un vehículo o un conductor de la flota cuenta por su matrícula o su nombre. */
export function haCambiado(f: FormularioCarta, c: CartaPorte): boolean {
  const comparable = (x: FormularioCarta) =>
    JSON.stringify({ ...x, vehiculoId: "", remolqueId: "", conductorId: "", lineas: x.lineas.filter((l) => !mercanciaSinDatos(l)).map((l) => ({ ...l, clave: "" })) });
  return comparable(f) !== comparable(formularioDe(c));
}

/** Número escrito a la española: «1.234,5» y «1234,5» → 1234.5; «250.5» → 250.5; vacío → 0. NaN si no es un número. */
export function leerNumero(texto: string): number {
  const t = texto.trim().replace(/\s/g, "");
  if (!t) return 0;
  if (t.includes(",")) return Number(t.replace(/\./g, "").replace(",", "."));
  if (/^\d{1,3}(\.\d{3})+$/.test(t)) return Number(t.replace(/\./g, ""));
  return Number(t);
}

/** Error de la ficha con la pestaña del campo a corregir. */
export class ErrorCarta extends Error {
  constructor(
    message: string,
    public readonly pestana: string,
  ) {
    super(message);
    this.name = "ErrorCarta";
  }
}

const texto = (v: string) => (v.trim() ? v.trim() : null);

/** Cuerpo para crear o corregir la carta. Lo elegido de un maestro va por id; lo escrito, como texto. */
export function cuerpoCarta(f: FormularioCarta) {
  if (!f.destinatarioClienteId && !f.destinatarioNombre.trim()) throw new ErrorCarta("Indica el destinatario: elige un cliente o escribe su nombre.", "datos");
  if (f.fechaCarga && f.fechaEntrega && f.fechaEntrega < f.fechaCarga) throw new ErrorCarta("La entrega no puede ser anterior a la carga.", "datos");
  const lineas = f.lineas.filter((l) => !mercanciaSinDatos(l));
  if (!lineas.some((l) => l.descripcion.trim())) throw new ErrorCarta("Añade al menos una mercancía con su descripción.", "mercancias");
  const mercancias = lineas.map((l, i) => {
    if (!l.descripcion.trim()) throw new ErrorCarta(`Mercancía ${i + 1}: escribe qué es.`, "mercancias");
    const bultos = leerNumero(l.bultos);
    const peso = leerNumero(l.pesoKg);
    if (Number.isNaN(bultos) || !Number.isInteger(bultos) || bultos < 0) throw new ErrorCarta(`Mercancía ${i + 1}: los bultos han de ser un número entero.`, "mercancias");
    if (Number.isNaN(peso) || peso < 0) throw new ErrorCarta(`Mercancía ${i + 1}: el peso no es un número válido.`, "mercancias");
    const positivo = (v: string, que: string) => {
      if (!v.trim()) return null;
      const n = leerNumero(v);
      if (Number.isNaN(n) || n < 0) throw new ErrorCarta(`Mercancía ${i + 1}: ${que} no es un número válido.`, "mercancias");
      return n;
    };
    const cantidad = positivo(l.cantidad, "la cantidad");
    const volumenM3 = positivo(l.volumenM3, "el volumen");
    if (l.adr && !l.adr.texto.trim())
      throw new ErrorCarta(`Mercancía ${i + 1}: escribe la mercancía peligrosa como va en la carta de porte: «UN 1263 PINTURA, 3, II, (D/E)».`, "mercancias");
    const adr = l.adr && {
      texto: l.adr.texto.trim(), numeroOnu: onuDe(l.adr), categoria: l.adr.categoria === "" ? null : Number(l.adr.categoria),
      cantidad: positivo(l.adr.cantidad, "la cantidad de mercancía peligrosa"), medida: l.adr.medida, regimen: l.adr.regimen,
    };
    return {
      descripcion: l.descripcion.trim(), lote: texto(l.lote), embalaje: texto(l.embalaje), bultos, pesoKg: peso, productoId: l.productoId || null, cantidad,
      unidad: cantidad === null ? null : texto(l.unidad), volumenM3, adr,
    };
  });
  const maestro = !!f.transportistaId;
  return {
    fechaExpedicion: f.fechaExpedicion || null,
    destinatarioClienteId: f.destinatarioClienteId || null,
    destinatarioNombre: f.destinatarioClienteId ? null : texto(f.destinatarioNombre),
    destinatarioNif: f.destinatarioClienteId ? null : texto(f.destinatarioNif),
    destinatarioDomicilio: f.destinatarioClienteId ? null : texto(f.destinatarioDomicilio),
    lugarOrigen: texto(f.lugarOrigen),
    lugarDestino: texto(f.lugarDestino),
    fechaCarga: f.fechaCarga || null,
    fechaEntrega: f.fechaEntrega || null,
    portes: f.portes,
    modalidad: f.modalidad,
    transportistaId: f.transportistaId || null,
    transportistaNombre: maestro ? null : texto(f.transportistaNombre),
    transportistaNif: maestro ? null : texto(f.transportistaNif),
    transportistaDomicilio: maestro ? null : texto(f.transportistaDomicilio),
    transportistaAutorizacion: maestro ? null : texto(f.transportistaAutorizacion),
    vehiculoId: f.vehiculoId || null,
    matricula: f.vehiculoId ? null : texto(f.matricula),
    remolqueId: f.remolqueId || null,
    matriculaRemolque: f.remolqueId ? null : texto(f.matriculaRemolque),
    conductorId: f.conductorId || null,
    conductorNombre: f.conductorId ? null : texto(f.conductorNombre),
    conductorDocumento: f.conductorId ? null : texto(f.conductorDocumento),
    conductorAdrHasta: f.conductorId ? null : f.conductorAdrHasta || null,
    temperatura: texto(f.temperatura),
    observaciones: texto(f.observaciones),
    autorizacionEspecial: texto(f.autorizacionEspecial),
    exencionDeca: f.exencionDeca,
    albaranId: f.albaranId || null,
    lineas: mercancias,
  };
}

/** Pestaña del campo al que se refiere un error del servidor. */
export function pestanaCarta(mensaje: string): string {
  const m = mensaje.toLowerCase();
  if (/mercanc|bultos|peso|volumen/.test(m)) return "mercancias";
  if (/transportista|autorización especial|agencia|vehículo|remolque|matrícula|conductor|dni|nie|temperatura/.test(m)) return "transporte";
  if (/observaciones/.test(m)) return "notas";
  return "datos";
}

/** Domicilio en una línea, igual que en la carta: «Calle, CP Población (Provincia)», con el país si no es España. */
export function domicilio(d: { calle?: string | null; codigoPostal?: string | null; poblacion?: string | null; provincia?: string | null; pais?: string | null }): string {
  const lugarBase = [d.codigoPostal, d.poblacion].map((s) => (s ?? "").trim()).filter(Boolean).join(" ");
  const provincia = (d.provincia ?? "").trim();
  const lugar = provincia && provincia.toLowerCase() !== (d.poblacion ?? "").trim().toLowerCase() ? (lugarBase ? `${lugarBase} (${provincia})` : provincia) : lugarBase;
  const pais = (d.pais ?? "").trim().toUpperCase();
  return [(d.calle ?? "").trim(), lugar, pais && pais !== "ES" ? pais : ""].filter(Boolean).join(", ");
}

/** Kilos a la española, hasta gramos. */
export const kilos = (n: number) => `${n.toLocaleString("es-ES", { maximumFractionDigits: 3 })} kg`;

/** Descarga el PDF de la carta, o el del DeCA si se ha emitido (con la sesión: no vale un enlace directo). */
export async function descargarCarta(c: Pick<CartaPorte, "id" | "numeroCompleto" | "estadoDeca">) {
  const nombre = c.estadoDeca === "Emitido" ? "DeCA" : "carta-porte";
  guardarFichero(await api.archivo(`/cartas-porte/${c.id}/pdf`), `${nombre}-${c.numeroCompleto.replace(/\//g, "-")}.pdf`);
}
