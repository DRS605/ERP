import { describe, it, expect } from "vitest";
import { elegiblesPara, heredadasDe, usoContable, variacionDe, type CuentaElegible } from "./cuentasContables";

const cuenta = (codigo: string): CuentaElegible => ({ codigo, nombre: codigo, enPlan: true });

describe("cuentas de existencias", () => {
  it("propone las de su grupo: 3 sin deterioro, y 61 y 71 para la variación", () => {
    const plan = ["300", "350", "390", "600", "610", "700", "712", "213"].map(cuenta);
    expect(elegiblesPara(usoContable("Existencias"), plan).map((c) => c.codigo)).toEqual(["300", "350"]);
    expect(elegiblesPara(usoContable("VariacionExistencias"), plan).map((c) => c.codigo)).toEqual(["610", "712"]);
    expect(elegiblesPara(usoContable("Compras"), plan).map((c) => c.codigo)).toEqual(["600", "610", "300", "350", "213"]);
  });

  it("empareja cada cuenta con su variación como el PGC", () => {
    expect(["300", "31000001", "327", "330", "340", "350", "360"].map(variacionDe)).toEqual(["610", "611", "612", "710", "711", "712", "713"]);
  });

  it("la variación de una familia de más arriba no vale para otra cuenta de existencias", () => {
    const heredadas = [
      { uso: "Existencias" as const, tipoTercero: null, cuenta: "300", origen: "Alimentación" },
      { uso: "VariacionExistencias" as const, tipoTercero: null, cuenta: "61000001", origen: "Alimentación" },
    ];
    expect(heredadasDe("Vinos", { cuentas: [], heredadas }).map((h) => h.cuenta)).toEqual(["300", "61000001"]);
    expect(heredadasDe("Vinos", { cuentas: [{ uso: "Existencias", tipoTercero: null, cuenta: "350" }], heredadas }).map((h) => h.cuenta)).toEqual(["350"]);
  });
});
