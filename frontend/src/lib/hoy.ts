/**
 * El día y la hora de la empresa. «Hoy» no es el día de UTC (de madrugada aún es ayer) ni el del ordenador, que puede estar en otra
 * zona: es el del domicilio de la empresa, el mismo que usa el servidor.
 */
const PENINSULA = "Europe/Madrid";

let zona = PENINSULA;
let reloj: Intl.DateTimeFormat | null = null;

/** Pone la zona horaria de la empresa activa (nombre IANA). Sin ella, la península. */
export function fijarZona(nombre: string | null | undefined): void {
  if ((nombre || PENINSULA) === zona) return;
  zona = nombre || PENINSULA;
  reloj = null;
}

export const zonaEmpresa = (): string => zona;

/** Lo que marca el reloj de la empresa en un instante: «2026-12-22» y «16:05». */
export function enLaEmpresa(instante: Date): { dia: string; hora: string } {
  reloj ??= new Intl.DateTimeFormat("en-GB", {
    timeZone: zona, year: "numeric", month: "2-digit", day: "2-digit", hour: "2-digit", minute: "2-digit", hourCycle: "h23",
  });
  const p: Record<string, string> = {};
  for (const parte of reloj.formatToParts(instante)) p[parte.type] = parte.value;
  return { dia: `${p.year.padStart(4, "0")}-${p.month}-${p.day}`, hora: `${p.hour}:${p.minute}` };
}

/** Hoy, como AAAA-MM-DD. */
export const hoyIso = (): string => enLaEmpresa(new Date()).dia;

/** El año de hoy: el ejercicio en curso. */
export const anioActual = (): number => Number(hoyIso().slice(0, 4));

/** Un día, sumándole días (o restándoselos, si son negativos). */
export function masDias(iso: string, dias: number): string {
  const d = new Date(`${iso}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + dias);
  return d.toISOString().slice(0, 10);
}

/** El primer día del mes que está a tantos meses del de una fecha: 0 = el suyo, −1 = el anterior. */
export function inicioDeMes(iso: string, meses = 0): string {
  const [anio, mes] = iso.split("-").map(Number);
  return new Date(Date.UTC(anio, mes - 1 + meses, 1)).toISOString().slice(0, 10);
}

/** El mismo día del mes anterior o, si no lo tiene, su último día. */
export function haceUnMes(iso = hoyIso()): string {
  const [antes, ultimo] = [inicioDeMes(iso, -1), finDeMes(iso, -1)];
  return `${antes.slice(0, 8)}${iso.slice(8) < ultimo.slice(8) ? iso.slice(8) : ultimo.slice(8)}`;
}

/** El último día del mes que está a tantos meses del de una fecha. */
export const finDeMes = (iso: string, meses = 0): string => masDias(inicioDeMes(iso, meses + 1), -1);
