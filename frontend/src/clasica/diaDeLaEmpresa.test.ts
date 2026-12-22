// Interfaz clásica: el día y la hora son los de la empresa (los de su domicilio), no los de UTC ni los del ordenador.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

let ui: InterfazClasica;
const evaluar = <T,>(codigo: string) => (ui.win as unknown as { eval: (c: string) => T }).eval(codigo);
/** Para el reloj del navegador en un instante. */
const parar = (instante: string) => evaluar(`{ const D=Date; window.Date=class extends D{ constructor(...a){ super(...(a.length?a:["${instante}"])); } }; }`);

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
});
afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});

describe("Interfaz clásica: el día de la empresa", () => {
  it("a las doce y media de la noche de Año Nuevo ya es otro año, y en Canarias todavía no", () => {
    parar("2026-12-31T23:30:00Z");
    expect(evaluar("[hoyIso(), anioActual(), mesActual(), finMesAnterior(), gestAnio()]")).toEqual(["2027-01-01", 2027, 1, "2026-12-31", 2027]);
    evaluar(`recordarZona("Atlantic/Canary")`);
    expect(evaluar("[hoyIso(), anioActual(), mesActual(), finMesAnterior(), gestAnio()]")).toEqual(["2026-12-31", 2026, 12, "2026-11-30", 2026]);
    expect(evaluar("empresa.zona")).toBe("Atlantic/Canary"); // las pantallas nuevas la reciben con la sesión
  });

  it("un día suelto se escribe tal cual y un instante, en el día y la hora de la empresa", () => {
    expect(evaluar(`fdate("2026-07-22")`)).toBe("22/07/2026");
    expect(evaluar(`fdate("2026-07-22T22:30:00Z")`)).toBe("23/07/2026");
    expect(evaluar(`fHora("2026-07-22T22:30:00.1234567+00:00")`)).toBe("23/07/2026 00:30");
    expect(evaluar(`fHora("2026-12-22T10:15:30+01:00")`)).toBe("22/12/2026 10:15");
    expect(evaluar(`[fdate(null), fHora(""), masDias("2026-12-22",30)]`)).toEqual(["", "", "2027-01-21"]);
  });

  it("los avisos de hoy llevan la hora y los de antes, el día", () => {
    parar("2026-07-22T22:30:00Z");
    expect(evaluar(`[_avFecha("2026-07-22T22:05:00Z"), _avFecha("2026-07-22T21:55:00Z")]`)).toEqual(["00:05", "22/07"]);
  });
});
