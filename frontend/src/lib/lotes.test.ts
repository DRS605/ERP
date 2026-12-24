// A7a: los lotes de una entrada (qué se envía, qué no cuadra y qué se avisa de sus fechas) y las reglas de lote en las fichas.
import { describe, expect, it } from "vitest";
import { avisoCaducidad, caducidadPropuesta, cuerpoLotes, describirLote, loteVacio, reglasDe, seriesDe, SIN_REGLAS, type ReglasLotes } from "./lotes";
import { cuerpoArticulo, formularioDe, formularioVacio, pestanaArticulo } from "./articulos";
import { ARTICULO } from "./articulos.fixture";
import { conFamilia, cuerpoFamilia, diferenciasConFamilia, formularioFamiliaVacio, textoValor } from "./familias";
import { SIN_VALORES } from "./familias.fixture";

const LOTE: ReglasLotes = { trazabilidad: "Lote", vidaUtilDias: 90, diasMinimosVida: 30 };
const SERIE: ReglasLotes = { trazabilidad: "Serie" };

describe("lotes de una entrada", () => {
  it("con un solo lote entra todo en él; con varios tienen que sumar", () => {
    expect(cuerpoLotes([loteVacio({ codigo: " Z-1 ", cantidad: "3", caducidad: "2027-03-05", loteProveedor: "C7" }), loteVacio()], 10, LOTE, "Zumo"))
      .toEqual([{ codigo: "Z-1", cantidad: null, caducidad: "2027-03-05", fechaFabricacion: null, loteProveedor: "C7" }]);
    const dos = (a: string, b: string) => cuerpoLotes([loteVacio({ codigo: "A", cantidad: a }), loteVacio({ codigo: "B", cantidad: b, fabricado: "2026-12-01" })], 10, LOTE, "Zumo");
    expect(dos("6,5", "3,5").map((l) => [l.codigo, l.cantidad, l.fechaFabricacion])).toEqual([["A", 6.5, null], ["B", 3.5, "2026-12-01"]]);
    expect(() => dos("6", "3,5")).toThrow("Los lotes de «Zumo» suman 9,5 y entran 10.");
    expect(() => dos("6", "")).toThrow("Indica la cantidad del lote «B» de «Zumo».");
    expect(() => cuerpoLotes([loteVacio()], 10, LOTE, "Zumo")).toThrow("«Zumo» se gestiona por lotes");
    expect(cuerpoLotes([loteVacio()], 10, SIN_REGLAS, "Guantes")).toEqual([]);
  });

  it("los números de serie se pegan en lista y tiene que haber uno por unidad", () => {
    expect(seriesDe("S1\nS2, S3;\tS4\n\n")).toEqual(["S1", "S2", "S3", "S4"]);
    expect(cuerpoLotes([loteVacio({ codigo: "S1\nS2" })], 2, SERIE, "Báscula").map((l) => l.codigo)).toEqual(["S1", "S2"]);
    expect(() => cuerpoLotes([loteVacio({ codigo: "S1" })], 2, SERIE, "Báscula")).toThrow("Entran 2 de «Báscula» y hay 1 número de serie: se requiere uno por unidad.");
  });

  it("avisa de lo caducado y de lo que no se podrá servir", () => {
    expect(caducidadPropuesta(LOTE, "2026-12-10")).toBe("2027-03-10");
    expect(caducidadPropuesta(SERIE, "2026-12-10")).toBeNull();
    expect(avisoCaducidad("2026-12-09", LOTE, "2026-12-10")).toBe("Está caducado.");
    expect(avisoCaducidad("2026-12-11", LOTE, "2026-12-10")).toBe("Le queda 1 día y para servirlo se necesitan 30.");
    expect(avisoCaducidad("2027-01-09", LOTE, "2026-12-10")).toBeNull();
    expect(avisoCaducidad("2026-12-10", SERIE, "2026-12-10")).toBeNull();
    expect(describirLote({ codigo: "L-22", cantidad: 6, caducidad: "2027-03-05" })).toBe("L-22: 6 · cad. 05/03/2027");
    expect(reglasDe({ seguimiento: "Ninguno", vidaUtilDias: 9 })).toBe(SIN_REGLAS);
  });
});

describe("reglas de lote en las fichas", () => {
  it("el artículo las guarda solo si va por lote o por serie", () => {
    const conLote = { ...formularioDe({ ...ARTICULO, seguimiento: "Lote", vidaUtilDias: 90, diasMinimosVida: 30, salidaLotes: "Antiguedad" }), loteInicial: "L1", caducidadInicial: "2027-01-01" };
    expect(cuerpoArticulo(conLote)).toMatchObject({ vidaUtilDias: 90, diasMinimosVida: 30, salidaLotes: "Antiguedad", loteInicial: "L1", caducidadInicial: "2027-01-01" });
    expect(cuerpoArticulo({ ...conLote, seguimiento: "Ninguno" })).toMatchObject({ vidaUtilDias: null, diasMinimosVida: null, salidaLotes: "Caducidad", loteInicial: null, caducidadInicial: null });
    expect(() => cuerpoArticulo({ ...conLote, vidaUtilDias: "9,5" })).toThrow("Vida útil: indica un número entero válido.");
    expect(pestanaArticulo("Indica el lote del stock inicial: el artículo va por lotes.")).toBe("almacen");
    expect(pestanaArticulo("Con 90 días de vida útil no se puede exigir que queden 90 al servir: no saldría nunca.")).toBe("almacen");
  });

  it("la familia las da a sus artículos nuevos y dice en qué se apartan los que ya tiene", () => {
    const valores = { ...SIN_VALORES, controlarStock: true, seguimiento: "Lote" as const, vidaUtilDias: 90, diasMinimosVida: 30, salidaLotes: "Antiguedad" as const };
    const nuevo = conFamilia(formularioVacio(), "f1", undefined, valores, "ud");
    expect(nuevo).toMatchObject({ seguimiento: "Lote", vidaUtilDias: "90", diasMinimosVida: "30", salidaLotes: "Antiguedad" });
    expect(diferenciasConFamilia(nuevo, valores, [])).toEqual([]);
    expect(diferenciasConFamilia({ ...nuevo, vidaUtilDias: "60", salidaLotes: "Caducidad" }, valores, []).map((d) => [d.nombre, d.texto])).toEqual([
      ["Vida útil", "90 días"], ["Criterio de salida de lotes", "FIFO: primero en entrar"],
    ]);
    expect(textoValor("DiasMinimosVida", 30, [])).toBe("30 días");
  });

  it("una familia sin lotes no las envía", () => {
    const f = { ...formularioFamiliaVacio(), nombre: "Zumos", seguimiento: "Lote" as const, vidaUtilDias: "90", diasMinimosVida: "30", salidaLotes: "Caducidad" as const };
    expect(cuerpoFamilia(f)).toMatchObject({ vidaUtilDias: 90, diasMinimosVida: 30, salidaLotes: "Caducidad" });
    expect(cuerpoFamilia({ ...f, seguimiento: "Ninguno" })).toMatchObject({ vidaUtilDias: null, diasMinimosVida: null, salidaLotes: null });
    expect(() => cuerpoFamilia({ ...f, vidaUtilDias: "x" })).toThrow("Vida útil: indica un número entero de días.");
  });
});
