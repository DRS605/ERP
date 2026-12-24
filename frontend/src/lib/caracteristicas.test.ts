import { describe, expect, it } from "vitest";
import { claveVariante, combinaciones, cuerpoCaracteristica, filaValor, formularioCaracteristicaDe, heredadasDe, planValores, resumen, separarValores } from "./caracteristicas";
import { CALIBRE, COLOR, TALLA } from "./caracteristicas.fixture";

describe("Características", () => {
  it("separa los valores escritos de una vez sin partir los decimales", () => {
    expect(separarValores("S, M,L; XL\nXXL,,")).toEqual(["S", "M", "L", "XL", "XXL"]);
    expect(separarValores("1,5 L, 2 L")).toEqual(["1,5 L", "2 L"]);
  });

  it("resume la lista o los límites de un número", () => {
    expect(resumen(TALLA)).toBe("S · M · L");
    expect(resumen(CALIBRE)).toBe("mm, de 5 a 90");
    expect(resumen({ ...CALIBRE, unidad: null, maximo: null })).toBe("desde 5");
  });

  it("los valores que cambian de nombre se ordenan para no pisarse, y unir dos deja uno", () => {
    const [a, b, c] = [filaValor("Azul", "Verde"), filaValor("Celeste", "Azul"), filaValor("Rojo", "Rojo")];
    expect(planValores([a, b, c])).toEqual({ valores: ["Azul", "Celeste", "Rojo"], cambios: [{ clave: b.clave, de: "Azul", a: "Celeste" }, { clave: a.clave, de: "Verde", a: "Azul" }] });
    expect(planValores([filaValor("Rojo", "Rojo"), filaValor("rojo", "Rjo")]).valores).toEqual(["Rojo"]);
    expect(planValores([filaValor("ROJO", "Rojo"), filaValor("")]).cambios).toHaveLength(1);
    expect(() => planValores([filaValor("Rojo", "Rojo"), filaValor("rojo")])).toThrow("«rojo» está repetido.");
    expect(() => planValores([filaValor("B", "A"), filaValor("A", "B")])).toThrow(/intercambiados/);
    expect(() => planValores([filaValor(" ", "A")])).toThrow(/en blanco/);
  });

  it("cada tipo manda solo lo suyo", () => {
    expect(cuerpoCaracteristica({ ...formularioCaracteristicaDe(CALIBRE), minimo: "7,5" })).toMatchObject({ valores: [], admiteValoresNuevos: false, unidad: "mm", decimales: 1, minimo: 7.5, maximo: 90 });
    expect(cuerpoCaracteristica({ ...formularioCaracteristicaDe(COLOR), unidad: "mm" })).toMatchObject({ valores: ["Rojo", "Azul"], unidad: null, minimo: null });
    expect(() => cuerpoCaracteristica({ ...formularioCaracteristicaDe(CALIBRE), maximo: "x" })).toThrow("El máximo no es un número.");
  });

  it("una familia lleva primero las de más arriba, y puede cambiar si son obligatorias", () => {
    const familias = [
      { id: "1", padreId: null, caracteristicas: [{ caracteristicaId: "a", obligatoria: true }, { caracteristicaId: "b", obligatoria: false }] },
      { id: "2", padreId: "1", caracteristicas: [{ caracteristicaId: "c", obligatoria: false }, { caracteristicaId: "b", obligatoria: true }] },
    ];
    expect(heredadasDe("2", familias).map((c) => [c.caracteristicaId, c.obligatoria, c.familiaId])).toEqual([["a", true, "1"], ["b", true, "1"], ["c", false, "2"]]);
    expect(heredadasDe("", familias)).toEqual([]);
  });

  it("combina los valores de todos los ejes y reconoce la misma variante en otro orden", () => {
    expect(combinaciones([{ id: "t", valores: ["S", "M"] }, { id: "c", valores: ["Rojo", "Azul"] }])).toEqual([["S", "Rojo"], ["S", "Azul"], ["M", "Rojo"], ["M", "Azul"]]);
    expect(combinaciones([{ id: "t", valores: ["S"] }, { id: "c", valores: [] }])).toEqual([]);
    expect(combinaciones([])).toEqual([]);
    expect(claveVariante([{ id: "t", valor: "S" }, { id: "c", valor: "Marrón" }])).toBe(claveVariante([{ id: "c", valor: "marron" }, { id: "t", valor: "s" }]));
  });
});
