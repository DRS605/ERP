import { api } from "./cliente";
import type { CondicionPortes } from "./tipos";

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

export interface LineaCartaPorte {
  descripcion: string;
  bultos: number;
  pesoKg: number;
  lote: string | null;
  embalaje: string | null;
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
  lugarOrigen: string;
  lugarDestino: string;
  fechaCarga: string | null;
  fechaEntrega: string | null;
  portes: CondicionPortes;
  temperatura: string | null;
  observaciones: string | null;
  albaranId: string | null;
  totalBultos: number;
  totalPesoKg: number;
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
}

export interface FilaMercancia {
  clave: string;
  descripcion: string;
  lote: string;
  embalaje: string;
  bultos: string;
  pesoKg: string;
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
  temperatura: string;
  observaciones: string;
  lineas: FilaMercancia[];
}

let contador = 0;
const nuevaClave = () => `m${++contador}`;

export const mercanciaVacia = (): FilaMercancia => ({ clave: nuevaClave(), descripcion: "", lote: "", embalaje: "", bultos: "", pesoKg: "" });

/** Hoy en la zona del navegador, como AAAA-MM-DD. */
export function hoyIso(ahora = new Date()): string {
  const dos = (n: number) => String(n).padStart(2, "0");
  return `${ahora.getFullYear()}-${dos(ahora.getMonth() + 1)}-${dos(ahora.getDate())}`;
}

export const formularioVacio = (hoy = hoyIso()): FormularioCarta => ({
  fechaExpedicion: hoy, destinatarioClienteId: "", destinatarioNombre: "", destinatarioNif: "", destinatarioDomicilio: "", lugarOrigen: "",
  lugarDestino: "", fechaCarga: hoy, fechaEntrega: "", portes: "NoAplica", modalidad: "Carretera", transportistaId: "", transportistaNombre: "",
  transportistaNif: "", transportistaDomicilio: "", transportistaAutorizacion: "", vehiculoId: "", matricula: "", remolqueId: "",
  matriculaRemolque: "", conductorId: "", conductorNombre: "", conductorDocumento: "", temperatura: "", observaciones: "", lineas: [mercanciaVacia()],
});

const numeroTexto = (n: number) => (n ? String(n).replace(".", ",") : "");

export function formularioDe(c: CartaPorte): FormularioCarta {
  return {
    fechaExpedicion: c.fechaExpedicion, destinatarioClienteId: c.destinatarioClienteId ?? "", destinatarioNombre: c.destinatarioNombre,
    destinatarioNif: c.destinatarioNif ?? "", destinatarioDomicilio: c.destinatarioDomicilio ?? "", lugarOrigen: c.lugarOrigen,
    lugarDestino: c.lugarDestino, fechaCarga: c.fechaCarga ?? "", fechaEntrega: c.fechaEntrega ?? "", portes: c.portes, modalidad: c.modalidad,
    transportistaId: c.transportistaId ?? "", transportistaNombre: c.transportistaNombre ?? "", transportistaNif: c.transportistaNif ?? "",
    transportistaDomicilio: c.transportistaDomicilio ?? "", transportistaAutorizacion: c.transportistaAutorizacion ?? "", vehiculoId: "",
    matricula: c.matricula ?? "", remolqueId: "", matriculaRemolque: c.matriculaRemolque ?? "", conductorId: "", conductorNombre: c.conductorNombre ?? "",
    conductorDocumento: c.conductorDocumento ?? "", temperatura: c.temperatura ?? "", observaciones: c.observaciones ?? "",
    lineas: c.lineas.length
      ? c.lineas.map((l) => ({ clave: nuevaClave(), descripcion: l.descripcion, lote: l.lote ?? "", embalaje: l.embalaje ?? "", bultos: String(l.bultos), pesoKg: numeroTexto(l.pesoKg) }))
      : [mercanciaVacia()],
  };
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
  const lineas = f.lineas.filter((l) => l.descripcion.trim() || l.bultos.trim() || l.pesoKg.trim());
  if (!lineas.some((l) => l.descripcion.trim())) throw new ErrorCarta("Añade al menos una mercancía con su descripción.", "mercancias");
  const mercancias = lineas.map((l, i) => {
    if (!l.descripcion.trim()) throw new ErrorCarta(`Mercancía ${i + 1}: escribe qué es.`, "mercancias");
    const bultos = leerNumero(l.bultos);
    const peso = leerNumero(l.pesoKg);
    if (Number.isNaN(bultos) || !Number.isInteger(bultos) || bultos < 0) throw new ErrorCarta(`Mercancía ${i + 1}: los bultos han de ser un número entero.`, "mercancias");
    if (Number.isNaN(peso) || peso < 0) throw new ErrorCarta(`Mercancía ${i + 1}: el peso no es un número válido.`, "mercancias");
    return { descripcion: l.descripcion.trim(), lote: texto(l.lote), embalaje: texto(l.embalaje), bultos, pesoKg: peso };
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
    temperatura: texto(f.temperatura),
    observaciones: texto(f.observaciones),
    lineas: mercancias,
  };
}

/** Pestaña del campo al que se refiere un error del servidor. */
export function pestanaCarta(mensaje: string): string {
  const m = mensaje.toLowerCase();
  if (/mercanc|bultos|peso/.test(m)) return "mercancias";
  if (/transportista|vehículo|remolque|matrícula|conductor|dni|nie|temperatura/.test(m)) return "transporte";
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

/** Descarga el PDF de la carta (con la sesión: no vale un enlace directo). */
export async function descargarCarta(c: Pick<CartaPorte, "id" | "numeroCompleto">) {
  const blob = await api.archivo(`/cartas-porte/${c.id}/pdf`);
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = `carta-porte-${c.numeroCompleto.replace(/\//g, "-")}.pdf`;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
