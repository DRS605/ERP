import { describe, expect, it } from "vitest";
import { codigoConEspacios, cuerpoMercancia, formularioMercancia, partesMercancia } from "./mercancias";

describe("Códigos de mercancía", () => {
  it("se escriben como en la nomenclatura", () => {
    expect(codigoConEspacios("22042138")).toBe("2204 21 38");
    expect(codigoConEspacios("2204.21.38.90")).toBe("2204 21 38 90");
    expect(codigoConEspacios("2204")).toBe("2204");
    expect(codigoConEspacios(null)).toBe("");
  });

  it("se describen por lo que los distingue y por su rama", () => {
    expect(partesMercancia(null)).toEqual({ suyo: "", rama: "" });
    expect(partesMercancia("Libros")).toEqual({ suyo: "Libros", rama: "" });
    expect(partesMercancia("Vino › Tinto › De Rioja")).toEqual({ suyo: "De Rioja", rama: "Vino › Tinto" });
    expect(partesMercancia("Vino › En botella › Los demás")).toEqual({ suyo: "En botella › Los demás", rama: "Vino" });
    expect(partesMercancia("Vino › Los demás › Las demás")).toEqual({ suyo: "Vino › Los demás › Las demás", rama: "" });
  });

  it("no guarda uno que no lo es", () => {
    const vacio = formularioMercancia(null);
    expect(() => cuerpoMercancia({ ...vacio, codigo: "2204 21" })).toThrow(/8 cifras/);
    expect(cuerpoMercancia({ ...vacio, codigo: "2204 21 38", descripcion: " Vino " })).toMatchObject({ codigo: "22042138", descripcion: "Vino", unidadSuplementaria: null });
  });
});
