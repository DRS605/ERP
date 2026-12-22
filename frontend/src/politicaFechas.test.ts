// Política de fechas, en las tres interfaces: el día de hoy y las horas salen de la zona de la empresa, nunca de UTC ni del ordenador.
//   · React: lib/hoy.ts (hoyIso, anioActual, masDias…) y fecha/fechaHora de lib/format.
//   · Clásica: hoyIso, anioActual, masDias, fdate y fHora.
//   · Portal del cliente: el día viene del servidor.
import { describe, expect, it } from "vitest";
import clasica from "../../src/AlxorCore.Api/wwwroot/index.html?raw";
import portal from "../../src/AlxorCore.Api/wwwroot/portal.html?raw";

const fuentes = import.meta.glob(["./**/*.ts", "./**/*.tsx", "!./**/*.test.ts", "!./**/*.test.tsx", "!./**/*.fixture.ts", "!./lib/hoy.ts"], {
  query: "?raw", import: "default", eager: true,
}) as Record<string, string>;

const PROHIBIDO = /new Date\(\)(?!\.toISOString\(\)(?!\.))|\bDate\.now\(\)\s*[-+)]|\.toLocale(Date|Time)String\(|new Date\([^()]*\)\.toLocale|\.get(Hours|Minutes)\(\)|\.toISOString\(\)\.slice\(/;

const malas = (nombre: string, fuente: string) =>
  fuente.split("\n").flatMap((linea, i) => (PROHIBIDO.test(linea) && !linea.includes("fecha-ok:") ? [`${nombre}:${i + 1} ${linea.trim().slice(0, 160)}`] : []));

describe("Política de fechas", () => {
  it("la regla reconoce lo que no vale", () => {
    for (const mala of ["new Date().getFullYear()", "new Date().toISOString().slice(0,10)", 'new Date(x).toLocaleDateString("es-ES")', "Date.now()+30*864e5", 'new Date(x).toLocaleString("es-ES")', "d.getHours()"]) expect(malas("x", mala)).toHaveLength(1);
    for (const buena of ["new Date().toISOString() })", "new Date(iso)", "hoyIso()"]) expect(malas("x", buena)).toEqual([]);
  });

  it("nadie calcula el día por su cuenta en React", () => {
    expect(Object.keys(fuentes).length).toBeGreaterThan(100);
    expect(Object.entries(fuentes).flatMap(([nombre, fuente]) => malas(nombre, fuente))).toEqual([]);
  });

  it("ni en la interfaz clásica ni en el portal", () => {
    expect([...malas("index.html", clasica), ...malas("portal.html", portal)]).toEqual([]);
  });
});
