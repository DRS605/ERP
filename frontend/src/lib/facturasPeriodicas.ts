// Las facturas que se repiten: cada cuánto salen, qué periodo cubre cada una, qué llevan, cómo cambian sus precios y lo que ha salido de ellas.
import { NINGUNO, type CabeceraVenta, type PropuestaCabecera } from "./cabeceraVenta";
import { cargoEscrito, cuerpoCargo, type CargoVenta, type DatosCargo } from "./cargosVenta";
import type { FacturaNuevaPrevista } from "./facturaNueva";
import { fecha } from "./format";
import { anioActual, hoyIso } from "./hoy";
import { cuerpoLineaAlbaran, type LineaEnAlbaran } from "./lineasAlbaran";
import { cuerpoMoneda, monedaEscrita } from "./moneda";
import type { CondicionPortes } from "./tipos";

export type Periodicidad = "Semanal" | "Mensual" | "Bimestral" | "Trimestral" | "Cuatrimestral" | "Semestral" | "Anual";
export type PeriodoFacturado = "Ninguno" | "Corriente" | "Anterior" | "DesdeLaFecha" | "HastaLaFecha";
export type RevisionPrecios = "Ninguna" | "Porcentaje" | "Avisar";
export type EstadoPeriodica = "Activa" | "Pausada" | "Terminada";

export const PERIODICIDADES: { valor: Periodicidad; nombre: string; cada: string }[] = [
  { valor: "Semanal", nombre: "Semanal", cada: "semana" }, { valor: "Mensual", nombre: "Mensual", cada: "mes" }, { valor: "Bimestral", nombre: "Bimestral", cada: "bimestre" },
  { valor: "Trimestral", nombre: "Trimestral", cada: "trimestre" }, { valor: "Cuatrimestral", nombre: "Cuatrimestral", cada: "cuatrimestre" }, { valor: "Semestral", nombre: "Semestral", cada: "semestre" },
  { valor: "Anual", nombre: "Anual", cada: "año" },
];
export const nombrePeriodicidad = (p: string) => PERIODICIDADES.find((x) => x.valor === p)?.nombre ?? p;
/** Qué se puede facturar cada vez: «El mes en curso», «El trimestre anterior»… */
export function periodosDe(p: Periodicidad): { valor: PeriodoFacturado; nombre: string }[] {
  const cada = PERIODICIDADES.find((x) => x.valor === p)?.cada ?? "periodo";
  const [el, un] = cada === "semana" ? ["La", "Una"] : ["El", "Un"];
  return [
    { valor: "Ninguno", nombre: "Sin indicar" }, { valor: "Corriente", nombre: `${el} ${cada} en curso` }, { valor: "Anterior", nombre: `${el} ${cada} anterior` },
    { valor: "DesdeLaFecha", nombre: `${un} ${cada} desde su fecha` }, { valor: "HastaLaFecha", nombre: `${un} ${cada} hasta su fecha` },
  ];
}
export const ESTADOS_PERIODICA: Record<EstadoPeriodica, { nombre: string; clase: string }> = {
  Activa: { nombre: "Activa", clase: "ok" }, Pausada: { nombre: "Pausada", clase: "warn" }, Terminada: { nombre: "Terminada", clase: "" },
};

/** Lo que se puede escribir en una descripción y cambia en cada factura. */
export const MARCAS: { marca: string; nombre: string; conPeriodo?: boolean; conTotal?: boolean }[] = [
  { marca: "{periodo}", nombre: "El periodo", conPeriodo: true }, { marca: "{mes}", nombre: "El mes" }, { marca: "{año}", nombre: "El año" }, { marca: "{desde}", nombre: "Con fecha de inicio", conPeriodo: true },
  { marca: "{hasta}", nombre: "Fecha de fin", conPeriodo: true }, { marca: "{n}", nombre: "El número de cuota" }, { marca: "{total}", nombre: "Número de cuotas", conTotal: true },
];
export const llevaMarcas = (texto: string | null | undefined) => /\{[^{}]+\}/.test(texto ?? "");

// ---------------------------------------------------------------------------- Lo que dice la API

/** Una de las facturas que le tocan. */
export interface Cuota { numero: number; fecha: string; desde: string | null; hasta: string | null }
export type TipoSuceso = "Creada" | "Cambiada" | "Emitida" | "NoEmitida" | "SinFacturar" | "Descartada" | "Saltada" | "Revisada" | "Pausada" | "Reanudada" | "Terminada" | "Correo";
export interface Suceso { en: string; tipo: TipoSuceso; texto: string; quien: string | null; facturaId: string | null }

/** GET /facturas-recurrentes */
export interface PeriodicaEnLista {
  id: string;
  nombre: string;
  clienteId: string;
  clienteNombre: string;
  periodicidad: Periodicidad;
  proximaEmision: string;
  activa: boolean;
  estado: EstadoPeriodica;
  /** En su moneda, como la base. */
  total: number;
  base: number;
  divisa?: string;
  /** Lo que supone al mes sin impuestos, en euros. Null: no hay cambio de su moneda. */
  alMes: number | null;
  segunTarifa?: boolean;
  fechaFin: string | null;
  maximoFacturas: number | null;
  ultimaCuota: number;
  facturasGeneradas: number;
  ultimaEmision: string | null;
  emisionAutomatica: boolean;
  enviarPorCorreo: boolean;
  responsableNombre: string | null;
  tocaEmitir: boolean;
  tocaRevisar: boolean;
  proximaRevision: string | null;
  sinFacturar: number;
  ultimoFallo: string | null;
}

interface CabeceraPeriodica {
  serie?: string | null;
  formaPagoId?: string | null;
  formaPagoNombre?: string | null;
  comercialId?: string | null;
  comercialNombre?: string | null;
  actividadNegocioId?: string | null;
  centroCosteId?: string | null;
  almacenId?: string | null;
  almacenNombre?: string | null;
  transportistaId?: string | null;
  transportistaNombre?: string | null;
  portes?: CondicionPortes | null;
  incoterm?: string | null;
  direccionEnvio?: string | null;
  descuentoProntoPago?: number | null;
  referencia?: string | null;
  observaciones?: string | null;
  notasInternas?: string | null;
}
interface LineaPeriodica {
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  porcentajeDescuento: number;
  codigoIva: string;
  base: number;
  productoId: string | null;
  segunTarifa: boolean;
  servicio?: boolean;
}

/** GET /facturas-recurrentes/{id} */
export interface FacturaPeriodica extends Omit<PeriodicaEnLista, "base" | "alMes" | "segunTarifa" | "tocaEmitir" | "sinFacturar"> {
  porcentajeIrpf: number;
  baseImponible: number;
  diaDelMes: number | null;
  periodo: PeriodoFacturado;
  responsableId: string | null;
  cabecera: CabeceraPeriodica;
  cambioAcordado: number | null;
  /** Null: los que la empresa aplique siempre. */
  cargos: DatosCargo[] | null;
  revision: RevisionPrecios;
  revisionPorcentaje: number | null;
  lineas: LineaPeriodica[];
  /** La que hay que emitir ya. */
  toca: Cuota | null;
  sinFacturar: Cuota[];
  ultimoFalloEn: string | null;
  sucesos: Suceso[];
  creadoEn: string;
}

/** GET /facturas-recurrentes/nueva: lo habitual en el cliente, que es lo que lleva cada factura en lo que no se diga. */
export interface ParaPeriodica {
  propuesta: PropuestaCabecera;
  actividadNegocioId: string | null;
  porcentajeIrpf: number;
  descuentoProntoPago: number;
  recargoEquivalencia: boolean;
  usuarios: { id: string; nombre: string }[];
}

/** POST /facturas-recurrentes/prever */
export interface PeriodicaPrevista {
  factura: FacturaNuevaPrevista | null;
  cuota: Cuota | null;
  /** El de cada línea, con lo que toca ya puesto. */
  textos: string[];
  referencia: string | null;
  observaciones: string | null;
  calendario: (Cuota & { importe: number; cambianPrecios: boolean })[];
  /** Las que ya habrían tocado antes: quedarían sin facturar. */
  atrasadas: number;
}
/** POST /facturas-recurrentes/{id}/emitir */
export interface PeriodicaEmitida { facturaId: string; numero: string; avisos: string[] }

// ---------------------------------------------------------------------------- Lo que se escribe

/** Sin ninguno a propósito, que no es lo mismo que el del cliente. */
export const SIN_INCOTERM = "-";

/** En lo que se deja vacío manda la ficha del cliente el día de cada factura. */
export interface FormularioPeriodica extends Omit<CabeceraVenta, "portes"> {
  nombre: string;
  periodicidad: Periodicidad;
  /** La primera o, al cambiarla, la próxima. */
  proxima: string;
  /** Vacío: el de la fecha. */
  diaDelMes: string;
  periodo: PeriodoFacturado;
  termina: "nunca" | "fecha" | "veces";
  fechaFin: string;
  veces: string;
  portes: CondicionPortes | "";
  serie: string;
  actividadId: string;
  irpf: string;
  prontoPago: string;
  /** Salen las observaciones de la ficha del cliente. */
  observacionesDelCliente: boolean;
  emisionAutomatica: boolean;
  enviarPorCorreo: boolean;
  /** Vacío: a nadie. Null: a quien la da de alta. */
  responsableId: string | null;
  revision: RevisionPrecios;
  revisionPorcentaje: string;
  proximaRevision: string;
  lineas: LineaEnAlbaran[];
}

export const formularioPeriodicaVacio = (): FormularioPeriodica => ({
  nombre: "", periodicidad: "Mensual", proxima: hoyIso(), diaDelMes: "", periodo: "Corriente", termina: "nunca", fechaFin: "", veces: "", portes: "", serie: "", actividadId: "", irpf: "0", prontoPago: "",
  observacionesDelCliente: true, emisionAutomatica: true, enviarPorCorreo: false, responsableId: null, revision: "Ninguna", revisionPorcentaje: "", proximaRevision: `${anioActual() + 1}-01-01`, lineas: [],
  almacenId: "", referencia: "", comercialId: "", centroCosteId: "", formaPagoId: "", facturarAId: "", divisa: "EUR", cambio: "", direccionEnvio: "", incoterm: "", transportistaId: "", observaciones: "", notasInternas: "",
});

const ultimoDelMes = (dia: string) => new Date(Date.UTC(Number(dia.slice(0, 4)), Number(dia.slice(5, 7)), 0)).getUTCDate();
/**
 * Qué día del mes puede tocar. Del 1 al 27 no hay duda: el de la fecha. Un 28 o un 30 que es fin de mes puede querer decir ese día o el último de cada mes.
 * @param suyo El que ya tiene, si no es el de la fecha.
 */
export function diasPosibles(proxima: string, periodicidad: Periodicidad, suyo = ""): { valor: string; nombre: string }[] {
  const dia = Number(proxima.slice(8, 10));
  if (periodicidad === "Semanal" || !dia || dia === 31 || dia !== ultimoDelMes(proxima)) return [];
  const otro = Number(suyo) > dia && Number(suyo) < 31 ? [{ valor: suyo, nombre: `El ${suyo}` }] : [];
  return [{ valor: "", nombre: `El ${dia}` }, ...otro, { valor: "31", nombre: "El último del mes" }];
}

const texto = (v: string | null | undefined) => v ?? "";
const claveDePeriodica = (i: number) => `periodica-${i}`;
/** Sus conceptos adicionales, con la clave de la línea de cada uno. Null: los que la empresa aplique siempre. */
export const cargosDePeriodica = (r: Pick<FacturaPeriodica, "cargos">) => r.cargos?.map((c) => ({ ...c, lineaId: c.linea ? claveDePeriodica(c.linea - 1) : null }) as CargoVenta) ?? null;
export const lineaDePeriodica = (l: LineaPeriodica, i: number): LineaEnAlbaran => ({
  clave: claveDePeriodica(i), productoId: texto(l.productoId), descripcion: l.descripcion, cantidad: l.cantidad, precioUnitario: l.precioUnitario, descuento: l.porcentajeDescuento, codigoIva: l.codigoIva, lote: "", esKit: false,
  facturada: 0, servicio: l.servicio, segunTarifa: l.segunTarifa, ...(!l.segunTarifa && { aMano: true, acordado: { precio: l.precioUnitario, descuento: l.porcentajeDescuento } }),
});

export function formularioDePeriodica(r: FacturaPeriodica): FormularioPeriodica {
  const c = r.cabecera ?? {};
  const dia = r.diaDelMes ? String(r.diaDelMes) : "";
  return {
    nombre: r.nombre, periodicidad: r.periodicidad, proxima: r.proximaEmision, diaDelMes: Number(dia) === Number(r.proximaEmision.slice(8, 10)) ? "" : dia, periodo: r.periodo ?? "Ninguno",
    termina: r.maximoFacturas ? "veces" : r.fechaFin ? "fecha" : "nunca", fechaFin: texto(r.fechaFin), veces: r.maximoFacturas ? String(r.maximoFacturas) : "",
    irpf: String(r.porcentajeIrpf ?? 0), emisionAutomatica: r.emisionAutomatica, enviarPorCorreo: r.enviarPorCorreo, responsableId: texto(r.responsableId), revision: r.revision ?? "Ninguna",
    revisionPorcentaje: r.revisionPorcentaje ? String(r.revisionPorcentaje) : "", proximaRevision: r.proximaRevision ?? `${anioActual() + 1}-01-01`, lineas: r.lineas.map(lineaDePeriodica),
    ...monedaEscrita({ divisa: r.divisa, cambio: r.cambioAcordado ?? undefined, cambioPactado: !!r.cambioAcordado }), facturarAId: "",
    serie: texto(c.serie), formaPagoId: texto(c.formaPagoId), comercialId: texto(c.comercialId), actividadId: texto(c.actividadNegocioId), centroCosteId: texto(c.centroCosteId), almacenId: texto(c.almacenId),
    transportistaId: texto(c.transportistaId), portes: c.portes ?? "", incoterm: c.incoterm === "" ? SIN_INCOTERM : texto(c.incoterm), direccionEnvio: texto(c.direccionEnvio),
    prontoPago: c.descuentoProntoPago === null || c.descuentoProntoPago === undefined ? "" : String(c.descuentoProntoPago), referencia: texto(c.referencia),
    observacionesDelCliente: c.observaciones === null || c.observaciones === undefined, observaciones: texto(c.observaciones), notasInternas: texto(c.notasInternas),
  };
}
/** Otra igual: empieza hoy, si la fecha de la otra ya pasó, y de cero. */
export const copiaDePeriodica = (r: FacturaPeriodica): FormularioPeriodica => {
  const suya = formularioDePeriodica(r);
  const hoy = hoyIso();
  return { ...suya, ...(suya.proxima < hoy && { proxima: hoy, diaDelMes: "" }), ...(suya.termina === "fecha" && suya.fechaFin <= hoy && { termina: "nunca", fechaFin: "" }), responsableId: null };
};

// ---------------------------------------------------------------------------- Lo que se manda

function cuerpoLineaPeriodica(l: LineaEnAlbaran) {
  const { productoId, descripcion, cantidad, codigoIva, precioUnitario, porcentajeDescuento } = cuerpoLineaAlbaran(l);
  const segunTarifa = !!l.segunTarifa && !!productoId;
  return { productoId, descripcion, cantidad, codigoIva, segunTarifa, servicio: !!l.servicio, precioUnitario: segunTarifa ? null : precioUnitario, porcentajeDescuento: segunTarifa ? null : porcentajeDescuento };
}
const oNada = (v: string) => v.trim() || null;

/** @param cargos Los suyos. Null: los que la empresa aplique siempre el día de cada factura. */
export const cuerpoPeriodica = (clienteId: string, f: FormularioPeriodica, cargos: DatosCargo[] | null) => ({
  nombre: f.nombre.trim(), clienteId, periodicidad: f.periodicidad, primeraEmision: f.proxima, diaDelMes: f.diaDelMes ? Number(f.diaDelMes) : null, periodo: f.periodo,
  fechaFin: f.termina === "fecha" ? f.fechaFin || null : null, maximoFacturas: f.termina === "veces" ? Number(f.veces) || null : null, porcentajeIrpf: Number(f.irpf) || 0,
  revision: f.revision, revisionPorcentaje: f.revision === "Porcentaje" ? Number(f.revisionPorcentaje) || null : null, proximaRevision: f.revision === "Ninguna" ? null : f.proximaRevision || null,
  emisionAutomatica: f.emisionAutomatica, enviarPorCorreo: f.enviarPorCorreo, responsableId: f.responsableId === "" ? NINGUNO : f.responsableId, ...cuerpoMoneda(f),
  cabecera: {
    serie: oNada(f.serie), formaPagoId: oNada(f.formaPagoId), comercialId: oNada(f.comercialId), actividadNegocioId: oNada(f.actividadId), centroCosteId: oNada(f.centroCosteId), almacenId: oNada(f.almacenId),
    transportistaId: oNada(f.transportistaId), portes: f.portes || null, incoterm: f.incoterm === SIN_INCOTERM ? "" : oNada(f.incoterm), direccionEnvio: oNada(f.direccionEnvio),
    descuentoProntoPago: f.prontoPago.trim() === "" ? null : Number(f.prontoPago) || 0, referencia: oNada(f.referencia), observaciones: f.observacionesDelCliente ? null : f.observaciones.trim(), notasInternas: oNada(f.notasInternas),
  },
  ...(cargos === null ? { cargosDeLaEmpresa: true } : { cargos }), lineas: f.lineas.map(cuerpoLineaPeriodica),
});

const igualQue = (a: DatosCargo[], b: DatosCargo[]) => JSON.stringify(a) === JSON.stringify(b);
/** Si los que se ven son los que la empresa aplica siempre a ese cliente y a esos artículos, sin haber tocado nada. @param deSusArticulos Los de cada línea, como se mandan. */
export function sonLosDeSiempre(escritos: DatosCargo[], deSiempre: DatosCargo[] | null, deSusArticulos: DatosCargo[] = []): boolean {
  if (deSiempre === null) return escritos.every((c) => c.porDefecto);
  const deLineas = escritos.filter((c) => c.linea && !c.delArticulo).sort((a, b) => a.linea! - b.linea!);
  return igualQue(escritos.filter((c) => !c.linea), deSiempre.map((c) => cuerpoCargo(cargoEscrito({ ...c, porDefecto: true })))) && igualQue(deLineas, deSusArticulos);
}

/** Una línea de la que ya se sabe lo que suma. */
export const seCalcula = (l: LineaEnAlbaran) => Number(l.cantidad) > 0 && (!!l.productoId || !!l.descripcion.trim()) && (l.precioUnitario !== null || !!l.segunTarifa);

/** Lo que impide guardarla y en qué pestaña está; null si está bien. */
export function faltaEnPeriodica(f: FormularioPeriodica): { mensaje: string; pestana: string } | null {
  const en = (pestana: string, mensaje: string) => ({ mensaje, pestana });
  if (!f.nombre.trim()) return en("factura", "Indica un nombre.");
  if (!f.proxima) return en("factura", "Indica la fecha.");
  if (f.lineas.length === 0) return en("factura", "Añade al menos una línea.");
  const sinDescribir = f.lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  if (sinDescribir >= 0) return en("factura", `Indica la descripción de la línea ${sinDescribir + 1}.`);
  const sinCantidad = f.lineas.find((l) => !(Number(l.cantidad) > 0));
  if (sinCantidad) return en("factura", `Indica la cantidad de «${sinCantidad.descripcion}».`);
  const sinPrecio = f.lineas.find((l) => l.precioUnitario === null && !l.segunTarifa);
  if (sinPrecio) return en("factura", `Indica el precio de «${sinPrecio.descripcion}».`);
  if (f.termina === "fecha" && !f.fechaFin) return en("calendario", "Indica la fecha de finalización.");
  if (f.termina === "veces" && !(Number(f.veces) > 0)) return en("calendario", "Indica el número de facturas.");
  if (f.revision === "Porcentaje" && !Number(f.revisionPorcentaje)) return en("calendario", "Indica la variación de precios en cada revisión.");
  return f.revision !== "Ninguna" && !f.proximaRevision ? en("calendario", "Indica la fecha de revisión de precios.") : null;
}

// ---------------------------------------------------------------------------- Cómo se dice

/** «01/12/2026 – 31/12/2026», o nada si no factura ningún periodo. */
export const periodoDeCuota = (c: Pick<Cuota, "desde" | "hasta">) => (c.desde && c.hasta ? `${fecha(c.desde)} – ${fecha(c.hasta)}` : "");
/** «La 3, del 01/12/2026» */
export const nombreCuota = (c: Cuota) => `La ${c.numero}, del ${fecha(c.fecha)}`;
/** Cuántas van: «4 de 12», «4». */
export const cuantasVan = (r: { ultimaCuota: number; maximoFacturas: number | null }) => (r.maximoFacturas ? `${r.ultimaCuota} de ${r.maximoFacturas}` : String(r.ultimaCuota));
/** Hay que hacer algo con ella: emitirla, revisar sus precios, ver por qué no sale o decidir sobre las que quedaron sin facturar. */
export const tieneAlgoPorHacer = (r: PeriodicaEnLista) => r.tocaEmitir || r.tocaRevisar || r.sinFacturar > 0 || !!r.ultimoFallo;
