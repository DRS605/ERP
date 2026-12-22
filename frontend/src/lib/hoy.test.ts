import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { fecha, fechaHora } from "./format";
import { anioActual, enLaEmpresa, fijarZona, finDeMes, haceUnMes, hoyIso, inicioDeMes, masDias, zonaEmpresa } from "./hoy";
import { sesion } from "./sesion";

const EMPRESA = { id: "e1", nif: "B1", razonSocial: "Uno SL" };
const USUARIO = { id: "u1", nombre: "Ana", email: "ana@uno.es" };

describe("El día de la empresa", () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    vi.useRealTimers();
    sesion.limpiar();
  });

  it("a las doce y media de la noche de Año Nuevo ya es otro día y otro año, y en Canarias todavía no", () => {
    vi.setSystemTime(new Date("2026-12-31T23:30:00Z"));
    expect(hoyIso()).toBe("2027-01-01");
    expect(anioActual()).toBe(2027);
    fijarZona("Atlantic/Canary");
    expect(hoyIso()).toBe("2026-12-31");
    expect(anioActual()).toBe(2026);
  });

  it("con el horario de verano, también desde las doce", () => {
    vi.setSystemTime(new Date("2026-07-22T22:00:00Z"));
    expect(hoyIso()).toBe("2026-07-23");
    vi.setSystemTime(new Date("2026-07-22T21:59:59Z"));
    expect(hoyIso()).toBe("2026-07-22");
  });

  it("las fechas con hora se leen en la hora de la empresa, esté donde esté el ordenador", () => {
    expect(fechaHora("2026-07-22T22:30:00Z")).toBe("23/07/2026 00:30");
    expect(fecha("2026-12-31T22:59:00+00:00")).toBe("31/12/2026");
    expect(enLaEmpresa(new Date("2026-12-31T23:00:00Z"))).toEqual({ dia: "2027-01-01", hora: "00:00" });
    fijarZona("Atlantic/Canary");
    expect(fechaHora("2026-07-22T22:30:00Z")).toBe("22/07/2026 23:30");
  });

  it("la zona es la de la empresa de la sesión, y se recuerda si cambia el domicilio", () => {
    sesion.guardar({ token: "t", usuario: USUARIO, empresa: { ...EMPRESA, zona: "Atlantic/Canary" } });
    expect(zonaEmpresa()).toBe("Atlantic/Canary");
    sesion.ponerZona("Europe/Madrid");
    expect(zonaEmpresa()).toBe("Europe/Madrid");
    expect(sesion.empresa).toEqual({ ...EMPRESA, zona: "Europe/Madrid" });
    expect(JSON.parse(localStorage.getItem("alxor.sesion")!).empresa.zona).toBe("Europe/Madrid");
    sesion.ponerZona(undefined);
    expect(zonaEmpresa()).toBe("Europe/Madrid");
    // Otra empresa sin el dato (sesión guardada antes de haberlo): la península.
    sesion.guardar({ token: "t", usuario: USUARIO, empresa: { ...EMPRESA, zona: "Atlantic/Canary" } });
    sesion.guardar({ token: "t", usuario: USUARIO, empresa: { ...EMPRESA, id: "e2" } });
    expect(zonaEmpresa()).toBe("Europe/Madrid");
  });
});

describe("Cuentas con días", () => {
  it("suma días sin que el cambio de hora ni el fin de mes lo tuerzan", () => {
    expect(["2026-12-22", "2026-01-05", "2026-03-31", "2026-07-31"].map((d) => haceUnMes(d))).toEqual(["2026-11-22", "2025-12-05", "2026-02-28", "2026-06-30"]);
    expect(masDias("2026-03-28", 1)).toBe("2026-03-29");
    expect(masDias("2026-03-29", 1)).toBe("2026-03-30");
    expect(masDias("2026-10-25", 1)).toBe("2026-10-26");
    expect(masDias("2026-03-01", -1)).toBe("2026-02-28");
    expect(masDias("2027-12-31", 60)).toBe("2028-02-29");
  });

  it("primer y último día de un mes, propio o a unos meses", () => {
    expect(inicioDeMes("2026-12-22")).toBe("2026-12-01");
    expect(inicioDeMes("2026-01-31", -1)).toBe("2025-12-01");
    expect(finDeMes("2028-02-10")).toBe("2028-02-29");
    expect(finDeMes("2026-03-31", -1)).toBe("2026-02-28");
    expect(finDeMes("2026-12-22", 1)).toBe("2027-01-31");
  });
});
