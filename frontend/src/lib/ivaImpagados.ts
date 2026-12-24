// El IVA de las facturas que no se cobran: cuál se puede recuperar de Hacienda, qué falta para poder y lo que ya se ha recuperado.
import type { ImportesFactura } from "./facturas";
import { fecha } from "./format";

export type EstadoIvaImpagado = "SePuede" | "FaltaReclamar" | "AunNo" | "FueraDePlazo" | "NoProcede";
export type MedioReclamacion = "Judicial" | "Notarial" | "Fehaciente" | "Certificado";
export type MotivoVolver = "Acuerdo" | "Desistimiento" | "Cobro" | "ConcursoConcluido";

/** Una vez que se le ha reclamado el cobro al cliente. */
export interface ReclamacionCobro { id: string; fecha: string; medio: MedioReclamacion; referencia: string | null; notas: string | null }
/** Una parte de lo que se debe: un vencimiento, con su propio plazo. */
export interface TramoImpagado { vence: string; importe: number; desde: string | null; hasta: string; estado: EstadoIvaImpagado }
export interface SituacionIva {
  estado: EstadoIvaImpagado;
  /** Por el concurso del cliente. Si no, por ser incobrable. */
  porConcurso: boolean;
  /** Qué falta o por qué no se puede. */
  motivo: string | null;
  desde: string | null;
  hasta: string | null;
  /** De lo que debe, lo que está en ese caso, con su base y su impuesto. */
  importe: number;
  base: number;
  cuota: number;
  tramos: TramoImpagado[];
}
/** Una factura sin cobrar (GET /iva-impagados). Los importes, en su moneda. */
export interface IvaImpagado {
  facturaId: string;
  numero: string;
  fecha: string;
  clienteId: string;
  clienteNombre: string;
  divisa: string;
  total: number;
  /** Cuándo vencía lo primero que falta. */
  vence: string;
  pendiente: number;
  situacion: SituacionIva;
  reclamaciones: ReclamacionCobro[];
  garantizado: number;
  enConcurso: boolean;
  esAdministracion: boolean;
}
export interface IvaImpagados {
  /** Hay que esperar un año en vez de seis meses. */
  granEmpresa: boolean;
  ventasAnteriores: number;
  facturas: IvaImpagado[];
}

export interface DocumentoCitado { id: string; numero: string; fecha: string }
/** Una rectificativa con la que se ha recuperado IVA (GET /iva-impagados/recuperaciones). */
export interface RecuperacionIva {
  id: string;
  numero: string;
  tipo: "R2" | "R3";
  fecha: string;
  clienteId: string | null;
  clienteNombre: string;
  divisa: string;
  base: number;
  cuota: number;
  credito: number;
  facturas: DocumentoCitado[];
  enviadaEn: string | null;
  comunicarHasta: string;
  comunicacion: { fecha: string; justificante: string | null } | null;
  /** Lo que debía el cliente cuyo IVA sigue recuperado, y ese IVA. */
  queda: number;
  quedaCuota: number;
  /** Lo que un particular ha pagado después sin que se le haya vuelto a repercutir. */
  cobradoDespues: number;
  concursoConcluido: boolean;
  repercutidas: DocumentoCitado[];
}

/** Cómo quedaría una de las rectificativas. */
export interface RectificativaImpagoPrevista {
  serie: string;
  tipo: string;
  fecha: string;
  lineas: { descripcion: string; base: number; porcentajeIva: number }[];
  importes: ImportesFactura;
  credito: number;
  divisa: string;
  avisos: string[];
}
export interface RecuperacionPrevista { clienteId: string; clienteNombre: string; porConcurso: boolean; facturaIds: string[]; rectificativa: RectificativaImpagoPrevista }
export interface RecuperacionesHechas { hechas: DocumentoCitado[]; fallos: { clienteNombre: string; motivo: string }[] }

export const ESTADOS_IVA: Record<EstadoIvaImpagado, { nombre: string; clase: string }> = {
  SePuede: { nombre: "Se puede recuperar", clase: "ok" },
  FaltaReclamar: { nombre: "Falta reclamar", clase: "warn" },
  AunNo: { nombre: "Más adelante", clase: "info" },
  FueraDePlazo: { nombre: "Fuera de plazo", clase: "err" },
  NoProcede: { nombre: "No procede", clase: "" },
};

/** Cómo se le reclama a un cliente. A un ente público no se le reclama: hace falta su certificado. */
export const MEDIOS_RECLAMACION: { valor: MedioReclamacion; nombre: string }[] = [
  { valor: "Fehaciente", nombre: "Burofax u otro medio que deja constancia" },
  { valor: "Notarial", nombre: "Requerimiento notarial" },
  { valor: "Judicial", nombre: "Demanda judicial" },
  { valor: "Certificado", nombre: "Certificado del interventor o tesorero del ente público" },
];
export const nombreMedio = (medio: MedioReclamacion) => MEDIOS_RECLAMACION.find((m) => m.valor === medio)?.nombre ?? medio;

/** Por qué se vuelve a repercutir. Lo de un concurso solo se repercute si acaba de una de las maneras de la ley. */
export const MOTIVOS_VOLVER: { valor: MotivoVolver; nombre: string }[] = [
  { valor: "Acuerdo", nombre: "Hay un acuerdo de cobro con el cliente" },
  { valor: "Desistimiento", nombre: "Se deja de reclamar" },
  { valor: "Cobro", nombre: "Es un particular y ha pagado" },
  { valor: "ConcursoConcluido", nombre: "Se ha concluido su concurso" },
];

/** Se puede hacer algo, ahora o más adelante. */
export const tieneRemedio = (e: EstadoIvaImpagado) => e !== "NoProcede" && e !== "FueraDePlazo";

/** Qué día hay que tener en cuenta: hasta cuándo se puede, o desde cuándo. */
export function plazoIva(s: SituacionIva): string {
  if (s.estado === "AunNo") return s.desde ? `Desde el ${fecha(s.desde)}` : "";
  return s.hasta && s.estado !== "NoProcede" ? `Hasta el ${fecha(s.hasta)}` : "";
}

/** Lo que queda por hacer con una rectificativa ya emitida. Null si nada. */
export function faltaPorHacer(r: RecuperacionIva, hoy: string): { texto: string; urge: boolean } | null {
  if (r.concursoConcluido) return { texto: "Su concurso se ha concluido: hay que volver a repercutirle el IVA.", urge: true };
  if (r.cobradoDespues > 0) return { texto: "Es un particular y ha pagado después: hay que volver a repercutirle el IVA de lo que ha pagado.", urge: true };
  if (!r.comunicacion) return hoy > r.comunicarHasta ? { texto: `Tenía que comunicarse a Hacienda hasta el ${fecha(r.comunicarHasta)}.`, urge: true } : { texto: `Falta comunicarla a Hacienda, hasta el ${fecha(r.comunicarHasta)}.`, urge: false };
  return r.enviadaEn ? null : { texto: "Falta enviársela al cliente.", urge: false };
}
