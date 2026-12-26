// Las cajas del mostrador: su ficha, lo que tienen abierto y en cuál está este puesto.
import { useCallback, useEffect, useState } from "react";
import { api } from "./cliente";
import { redondear } from "./redondeo";
import { sesion } from "./sesion";

export interface TurnoAbierto { id: string; numero: number; abiertoEn: string; abiertoPor: string; fondo: number; convieneRetirar: boolean }

/** Respuesta de GET /cajas y /cajas/{id}. */
export interface Caja {
  id: string; codigo: string; nombre: string; almacenId: string | null; almacen: string | null; centroCosteId: string | null; serieTickets: string | null; serieFacturas: string | null;
  fondoHabitual: number; efectivoMaximo: number | null; metodos: string[]; arqueoCiego: boolean; observaciones: string | null; activa: boolean;
  /** Su cuenta en el plan contable. */
  subcuenta?: string | null;
  /** Null si está cerrada. */
  turno: TurnoAbierto | null;
  /** Con lo que se propone abrirla. */
  fondoPropuesto: number; cierres: number; ultimoCierre: string | null;
}

export type TipoApunte = "Entrada" | "Salida";
export type MotivoApunte = "Cambio" | "Banco" | "CajaFuerte" | "Compra" | "Anticipo" | "OtraCaja" | "Otro";
export interface ApunteCaja { id: string; tipo: TipoApunte; motivo: MotivoApunte; importe: number; concepto: string | null; quien: string; en: string }
/** Los importes van en null para quien cierra a ciegas y aún no ha contado. */
export interface FormaDeCaja { metodo: string; operaciones: number; cobrado: number | null; esperado: number | null; contado: number | null; diferencia: number | null }
export interface CobroDeCaja { id: string; en: string; metodo: string; importe: number; documentoId: string; documento: string; tercero: string | null; esGasto: boolean }
export interface GrupoDeVentas { cuantas: number; total: number; primera: string | null; ultima: string | null }
export interface VentasDeTurno {
  tickets: GrupoDeVentas; facturas: GrupoDeVentas; anuladas: string[]; pendiente: number;
  impuestos: { porcentajeIva: number; porcentajeRecargo: number; base: number; cuotaIva: number; cuotaRecargo: number; esIgic?: boolean }[]; personas: { nombre: string | null; cuantas: number; total: number }[];
}

/** Desde que se abre una caja hasta que se cierra: GET /cajas/{id}/turno y /cajas/cierres/{id}. */
export interface TurnoCaja {
  id: string; cajaId: string; caja: string; numero: number; abiertoEn: string; abiertoPor: string; fondo: number; fondoAnterior: number | null; diferenciaAlAbrir: number; cerradoEn: string | null; cerradoPor: string | null;
  apuntes: ApunteCaja[]; formas: FormaDeCaja[]; desglose: { valor: number; cuantas: number }[]; cobrado: number | null; diferencia: number | null; fondoFinal: number; retirado: number; nota: string | null;
  anotaciones: { en: string; quien: string; texto: string }[]; aCiegas: boolean; sePuedeReabrir: boolean; ventas: VentasDeTurno | null; cobros: CobroDeCaja[]; metodos: string[]; fondoHabitual: number;
}

/** Una fila de GET /cajas/cierres. */
export interface ResumenTurno {
  id: string; cajaId: string; caja: string; numero: number; abiertoEn: string; abiertoPor: string; cerradoEn: string | null; cerradoPor: string | null; fondo: number; cobrado: number | null; efectivo: number | null;
  retirado: number | null; fondoFinal: number | null; diferencia: number | null; diferenciaAlAbrir: number; nota: string | null;
}

const MOTIVOS: Record<TipoApunte, [MotivoApunte, string][]> = {
  Entrada: [["Cambio", "Cambio"], ["Banco", "Sacado del banco"], ["CajaFuerte", "Desde la caja fuerte"], ["Otro", "Otro"]],
  Salida: [["Banco", "Ingreso en el banco"], ["CajaFuerte", "A la caja fuerte"], ["Compra", "Compra"], ["Anticipo", "Anticipo"], ["Cambio", "Cambio"], ["Otro", "Otro"]],
};
export const motivosDe = (tipo: TipoApunte) => MOTIVOS[tipo].map(([valor, nombre]) => ({ valor, nombre }));
export const nombreMotivo = (tipo: TipoApunte, motivo: MotivoApunte) => [...MOTIVOS[tipo], ...MOTIVOS.Entrada, ...MOTIVOS.Salida].find(([valor]) => valor === motivo)?.[1] ?? (motivo === "OtraCaja" ? "Traspaso con otra caja" : "Otro");
/** De estos hay que decir algo más: qué se ha comprado, para quién es… */
export const pideConcepto = (motivo: MotivoApunte) => motivo === "Compra" || motivo === "Anticipo" || motivo === "Otro";

/** Los billetes y las monedas de euro, de más a menos. */
export const PIEZAS = [500, 200, 100, 50, 20, 10, 5, 2, 1, 0.5, 0.2, 0.1, 0.05, 0.02, 0.01];
export const nombrePieza = (valor: number) => (valor >= 1 ? `${valor} €` : `${Math.round(valor * 100)} cts`);
export type Contadas = Record<string, string>;
export const sumaPiezas = (contadas: Contadas) => redondear(PIEZAS.reduce((s, p) => s + p * (Number(contadas[p]) || 0), 0));
export const desgloseDe = (contadas: Contadas) => PIEZAS.map((valor) => ({ valor, cuantas: Number(contadas[valor]) || 0 })).filter((p) => p.cuantas > 0);

/** Lo que sobra o falta, dicho: «Faltan 2,00 €». */
export const textoDiferencia = (diferencia: number, eur: (n: number) => string) => (diferencia === 0 ? "Cuadra" : diferencia < 0 ? `Faltan ${eur(-diferencia)}` : `Sobran ${eur(diferencia)}`);

export const cajasEnUso = (lista: Caja[]) => lista.filter((c) => c.activa);
export const cajasAbiertas = (lista: Caja[]) => lista.filter((c) => c.activa && c.turno);

/** Las cajas de la empresa. Null mientras se leen; ninguna si no se pueden leer. */
export function useCajas(cargar = true) {
  const [cajas, setCajas] = useState<Caja[] | null>(null);
  const leer = useCallback(() => {
    if (!sesion.tienePermiso("factura.leer")) { setCajas([]); return Promise.resolve(); }
    return api.get<Caja[]>("/cajas").then((l) => setCajas(Array.isArray(l) ? l : [])).catch(() => setCajas((antes) => antes ?? []));
  }, []);
  useEffect(() => { if (cargar) void leer(); }, [cargar, leer]);
  return { cajas, leer };
}

// ------------------------------------------------------------------ La de este puesto, que se recuerda en el navegador
const clave = (empresaId: string) => `coreevo.caja.${empresaId}`;
export function leerCajaDelPuesto(empresaId: string): string | null {
  try { return localStorage.getItem(clave(empresaId)); } catch { return null; }
}
export function guardarCajaDelPuesto(empresaId: string, id: string) {
  try { localStorage.setItem(clave(empresaId), id); } catch { /* sin almacenamiento, se pregunta otra vez */ }
}
/** En cuál está este puesto: la que se eligió, o la única que hay. */
export function cajaDelPuesto(cajas: Caja[], elegida: string | null): Caja | null {
  const enUso = cajasEnUso(cajas);
  return enUso.find((c) => c.id === elegida) ?? (enUso.length === 1 ? enUso[0] : null);
}
