import { describe, expect, it } from "vitest";
import { cuerpoCalculo, modosDe, type FormularioCalculo } from "./calculoPrecios";

const base: FormularioCalculo = { alcance: "conPrecio", familiaId: "", marcaId: "", partida: "Suyo", tarifaBaseId: "", modo: "Porcentaje", valor: "", redondeo: 0, haciaArriba: false, desde: "2026-12-22", hasta: "" };
const cuerpo = (c: Partial<FormularioCalculo>) => cuerpoCalculo({ ...base, ...c }, ["l1", "l2"]);

describe("cálculo de precios en bloque", () => {
  it("cada partida ofrece lo que tiene sentido con ella", () => {
    expect(modosDe("Suyo").map((m) => m.valor)).toEqual(["Porcentaje", "Importe", "Descuento"]);
    expect(modosDe("Ficha").map((m) => m.valor)).toEqual(["Porcentaje", "Importe"]);
    expect(modosDe("CosteMedio").map((m) => m.valor)).toEqual(["MargenFamilia", "Margen", "Porcentaje", "Importe"]);
  });

  it("espera a que haya algo que calcular, y dice qué está mal", () => {
    expect(cuerpo({})).toEqual({ motivo: "" });
    expect(cuerpo({ valor: "0" })).toEqual({ motivo: "" });
    expect(cuerpo({ valor: "a" })).toEqual({ motivo: "Escribe un número." });
    expect(cuerpo({ partida: "OtraTarifa", valor: "5" })).toEqual({ motivo: "Elige la tarifa de la que se parte." });
    expect(cuerpo({ partida: "Coste", modo: "Margen" })).toEqual({ motivo: "" });
    expect(cuerpo({ desde: "", valor: "5" })).toEqual({ motivo: "" });
  });

  it("sin sumar nada se puede redondear lo que hay o copiar el precio de otra tarifa", () => {
    expect(cuerpo({ redondeo: 7, haciaArriba: true })).toMatchObject({ cuerpo: { valor: 0, multiplo: 1, menos: 0.05, haciaArriba: true } });
    expect(cuerpo({ partida: "OtraTarifa", tarifaBaseId: "t2", alcance: "todos" })).toMatchObject({ cuerpo: { valor: 0, tarifaBaseId: "t2", anadirNuevos: true } });
  });

  it("los que se ven van uno a uno y la familia no cuenta; un descuento no se redondea", () => {
    expect(cuerpo({ alcance: "visibles", familiaId: "f1", valor: "3,5" })).toMatchObject({ cuerpo: { lineaIds: ["l1", "l2"], familiaId: null, valor: 3.5, anadirNuevos: false } });
    expect(cuerpo({ familiaId: "f1", modo: "Descuento", valor: "0", redondeo: 8, haciaArriba: true, hasta: "2026-12-31" }))
      .toMatchObject({ cuerpo: { lineaIds: null, familiaId: "f1", valor: 0, multiplo: 0, menos: 0, haciaArriba: false, hasta: "2026-12-31" } });
  });
});
