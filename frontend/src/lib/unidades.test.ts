import { describe, it, expect } from "vitest";
import { cambiarUnidad, cuerpoArticulo, factorDe, factoresUnidades, formularioDe, formularioVacio, pesosUnidades, pestanaArticulo, quitarUnidad, volumenDeMedidas, volumenesUnidades, type FormularioArticulo } from "./articulos";
import { ARTICULO } from "./articulos.fixture";
import { digitoControl, dun14, limpiarCodigo, revisarCodigo } from "./codigosBarras";
import { cantidadCon, cuerpoUnidad, formularioUnidadVacio, usoEnArticulo } from "./unidades";

/** Agua: botella (EAN), caja de 6 (DUN-14) y palé de 80 cajas; se compra por cajas. */
const AGUA: FormularioArticulo = {
  ...formularioVacio(), nombre: "Agua", unidad: "botella", unidadCompra: "caja", pesoBruto: "1,55",
  unidades: [
    { clave: "c", unidad: "caja", cantidad: "6", en: "", tara: "0,3", volumen: "" },
    { clave: "p", unidad: "palé", cantidad: "80", en: "caja", tara: "25", volumen: "" },
  ],
  codigosBarras: [
    { clave: "e", codigo: "8412345678905", unidad: "", principal: true, interno: false },
    { clave: "d", codigo: "18412345678902", unidad: "caja", principal: false, interno: false },
  ],
};

describe("códigos de barras", () => {
  it("calcula y comprueba el dígito de control como la API", () => {
    expect(digitoControl("841234567890")).toBe("5");
    expect(revisarCodigo("8412345678905")).toEqual({ tipo: "Ean13" });
    expect(revisarCodigo("8412345678901")).toEqual({ tipo: "Ean13", correcto: "8412345678905" });
    expect(revisarCodigo("18412345678902")).toEqual({ tipo: "Dun14" });
    expect(revisarCodigo("ESTANTE-12")).toEqual({ tipo: "Interno" });
    expect(limpiarCodigo(" 8 412345-678905 ")).toBe("8412345678905");
    expect(limpiarCodigo("AB 12-3")).toBe("AB 12-3");
  });

  it("propone el DUN-14 de una agrupación a partir del EAN de la unidad", () => {
    expect(dun14("8412345678905", 1)).toBe("18412345678902");
    expect(revisarCodigo(dun14("8412345678905", 2)!)).toEqual({ tipo: "Dun14" });
    expect(dun14("8412345678901", 1)).toBeNull();
    expect(dun14("ESTANTE-12", 1)).toBeNull();
  });
});

describe("unidades del artículo", () => {
  it("calcula lo que contiene cada unidad siguiendo la cadena y su peso con la tara", () => {
    expect([...factoresUnidades(AGUA).values()]).toEqual([6, 480]);
    expect([...pesosUnidades(AGUA).values()]).toEqual([9.6, 793]);
    expect(factorDe(AGUA, "Palé")).toBe(480);
    expect(factorDe(AGUA, "")).toBe(1);
  });

  it("el volumen es el escrito o el de lo que contiene, y el de la base sale de sus medidas", () => {
    expect([...volumenesUnidades(AGUA).values()]).toEqual([null, null]);
    const conMedidas = { ...AGUA, alto: "30", ancho: "8", fondo: "8,5" };
    expect(volumenDeMedidas(conMedidas)).toBe(2.04);
    expect([...volumenesUnidades(conMedidas).values()]).toEqual([12.24, 979.2]);
    expect([...volumenesUnidades({ ...conMedidas, volumen: "2" }).values()]).toEqual([12, 960]);
    const caja = { ...AGUA, unidades: [{ ...AGUA.unidades[0], volumen: "13,5" }, AGUA.unidades[1]] };
    expect([...volumenesUnidades(caja).values()]).toEqual([13.5, 1080]);
    expect(cuerpoArticulo(caja)).toMatchObject({ volumen: null, unidades: [{ volumen: 13.5 }, { volumen: null }] });
    expect(volumenDeMedidas({ alto: "30", ancho: "", fondo: "8" })).toBeNull();
  });

  it("el bulto es una de sus unidades, y va con ella si se cambia o se quita", () => {
    expect(cuerpoArticulo(AGUA).unidadBulto).toBeNull();
    const f = { ...AGUA, unidadBulto: "caja" };
    expect(cuerpoArticulo(f).unidadBulto).toBe("caja");
    expect(cuerpoArticulo({ ...AGUA, unidadBulto: "Botella" }).unidadBulto).toBe("botella");
    expect(cambiarUnidad(f, "c", "bandeja").unidadBulto).toBe("bandeja");
    expect(quitarUnidad(f, "c").unidadBulto).toBe("");
  });

  it("solo manda lo de mercancía peligrosa si lo es y no es un servicio", () => {
    const suyo = { ...AGUA, mercanciaPeligrosaId: "m1", adrNombreTecnico: " cobre ", adrRegimen: "Exento" as const, adrCantidad: "0,75", adrContaminante: true };
    expect(cuerpoArticulo(suyo)).toMatchObject({ mercanciaPeligrosaId: "m1", adrNombreTecnico: "cobre", adrRegimen: "Exento", adrCantidad: 0.75, adrContaminante: true });
    const nada = { mercanciaPeligrosaId: null, adrNombreTecnico: null, adrRegimen: null, adrCantidad: null, adrContaminante: false };
    expect(cuerpoArticulo({ ...suyo, mercanciaPeligrosaId: "" })).toMatchObject(nada);
    expect(cuerpoArticulo({ ...suyo, clase: "Servicio" })).toMatchObject(nada);
  });

  it("una cuenta circular o sin cantidad no tiene equivalencia y no se guarda", () => {
    const circular = { ...AGUA, unidades: [{ ...AGUA.unidades[0], en: "palé" }, AGUA.unidades[1]] };
    expect([...factoresUnidades(circular).values()]).toEqual([null, null]);
    expect(() => cuerpoArticulo(circular)).toThrow("Revisa en qué se cuenta");
    expect(() => cuerpoArticulo({ ...AGUA, unidades: [{ ...AGUA.unidades[0], cantidad: "" }] })).toThrow("tiene que ser mayor que cero");
    expect(() => cuerpoArticulo({ ...AGUA, unidades: [{ ...AGUA.unidades[0], unidad: "Botella" }] })).toThrow("es la unidad base");
    expect(() => cuerpoArticulo({ ...AGUA, codigosBarras: [AGUA.codigosBarras[0], { ...AGUA.codigosBarras[0], clave: "x", codigo: "8412345 678905" }] })).toThrow("repetido");
  });

  it("manda las unidades y los códigos sin los factores, que los calcula la API", () => {
    const c = cuerpoArticulo(AGUA);
    expect(c).toMatchObject({
      unidad: "botella", unidadCompra: "caja", unidadVenta: null,
      unidades: [{ unidad: "caja", cantidad: 6, enUnidad: null, tara: 0.3 }, { unidad: "palé", cantidad: 80, enUnidad: "caja", tara: 25 }],
      codigosBarras: [{ codigo: "8412345678905", unidad: null, principal: true, tipo: null }, { codigo: "18412345678902", unidad: "caja", principal: false, tipo: null }],
    });
    expect(c).not.toHaveProperty("factorCompra");
    expect(c).not.toHaveProperty("codigoBarras");
    expect(cuerpoArticulo(formularioDe(ARTICULO))).toMatchObject({ unidadCompra: "caja", unidades: [{ unidad: "caja", cantidad: 12, enUnidad: null, tara: 0.4 }] });
  });

  it("cambiar el nombre de una unidad lo cambia en todo lo que la nombra", () => {
    const f = cambiarUnidad(AGUA, "c", "bandeja");
    expect(f.unidades[1].en).toBe("bandeja");
    expect(f.unidadCompra).toBe("bandeja");
    expect(f.codigosBarras[1].unidad).toBe("bandeja");
    expect(f.codigosBarras[0].unidad).toBe("");
  });

  it("quitar la caja conserva lo que contiene el palé, se lleva su código y la compra vuelve a la base", () => {
    const f = quitarUnidad(AGUA, "c");
    expect(f.unidades).toEqual([{ clave: "p", unidad: "palé", cantidad: "480", en: "", tara: "25", volumen: "" }]);
    expect(f.unidadCompra).toBe("");
    expect(f.codigosBarras.map((c) => c.codigo)).toEqual(["8412345678905"]);
  });

  it("los errores de unidades y códigos llevan a su pestaña", () => {
    expect(pestanaArticulo("El dígito de control de 8412345678901 no es correcto.")).toBe("unidades");
    expect(pestanaArticulo("El código de barras 123 ya lo tiene el artículo LIBRO.")).toBe("unidades");
    expect(pestanaArticulo("La unidad «saco» está de baja.")).toBe("unidades");
    expect(pestanaArticulo("El nombre técnico de la mercancía peligrosa tiene como mucho 200 caracteres.")).toBe("unidades");
    expect(pestanaArticulo("UN 1263 · II no se puede transportar como cantidad limitada.")).toBe("unidades");
  });
});

describe("ficha de la unidad", () => {
  it("valida lo escrito y solo manda la equivalencia si tiene sentido", () => {
    const f = { ...formularioUnidadVacio(), codigo: "big", nombre: "Big bag", codigoEdi: "x43", equivalencia: "1000" };
    expect(cuerpoUnidad(f)).toEqual({ codigo: "big", nombre: "Big bag", plural: null, sinonimos: null, codigoEdi: "X43", magnitud: "Envase", equivalencia: null, decimales: 0 });
    expect(cuerpoUnidad({ ...f, magnitud: "Peso", equivalencia: "0,5" }).equivalencia).toBe(0.5);
    expect(() => cuerpoUnidad({ ...f, magnitud: "Peso", equivalencia: "0" })).toThrow("mayor que cero");
    expect(() => cuerpoUnidad({ ...f, codigo: " " })).toThrow("código");
    expect(() => cuerpoUnidad({ ...f, codigoEdi: "LARGO" })).toThrow("EDI");
  });

  it("dice para qué usa un artículo la unidad", () => {
    const a = { id: "1", codigo: "A", nombre: "A", esBase: false, esCompra: true, esVenta: true, factor: 6, unidadBase: "ud" };
    expect(usoEnArticulo(a)).toBe("Compra y venta");
    expect(usoEnArticulo({ ...a, esBase: true })).toBe("Base");
    expect(usoEnArticulo({ ...a, esCompra: false, esVenta: false })).toBe("Envase");
  });
});

describe("Cantidad con su unidad", () => {
  it.each([
    [1, "caja", "1 caja"], [5, "caja", "5 cajas"], [3, "palé", "3 palés"], [6, "bidón", "6 bidones"], [2, "millar", "2 millares"], [2, "par", "2 pares"],
    [0, "paquete", "0 paquetes"], [12.5, "kg", "12,5 kg"], [4, "doc", "4 doc"], [3, "kWh", "3 kWh"], [2, "pack", "2 packs"], [7, null, "7"],
  ] as [number, string | null, string][])("%s %s → %s", (n, unidad, texto) => expect(cantidadCon(n, unidad)).toBe(texto));
});
