import { describe, expect, it } from "vitest";
import {
  comoQueda, conListaDesde, explicaPrecio, cuerpoPrecios, cuerpoTarifa, formularioPreciosDe, formularioTarifaVacio, porUnidad, precioNuevo, preciosDelDia, sinAplicar, textoPrecio, vigencia,
  type FilaPrecioVenta, type PrecioVenta,
} from "./tarifas";

const guardado = (p: Partial<PrecioVenta>): PrecioVenta => ({ desde: null, hasta: null, cantidadDesde: 0, precio: null, descuento: 0, variacion: 0, vigente: true, proceso: "Manual", actualizadoEn: "2026-01-01T00:00:00Z", ...p });
const fila = (p: Partial<FilaPrecioVenta>): FilaPrecioVenta => ({ ...precioNuevo("Precio"), ...p });
const form = (precios: FilaPrecioVenta[], por = "1", unidad = "") => ({ unidad, precioPor: por, precios });
const espacio = (t: string) => t.replace(/\u00a0/g, " ");

describe("vigencia y estado de una tarifa", () => {
  it("dice cuándo vale con las fechas que tenga", () => {
    expect(vigencia({ fechaInicio: null, fechaFin: null })).toBe("");
    expect(vigencia({ fechaInicio: "2026-01-01", fechaFin: null })).toBe("Desde 01/01/2026");
    expect(vigencia({ fechaInicio: null, fechaFin: "2026-03-31" })).toBe("Hasta 31/03/2026");
    expect(vigencia({ fechaInicio: "2026-01-01", fechaFin: "2026-03-31" })).toBe("01/01/2026 – 31/03/2026");
  });

  it("el primer día y el último se aplica; antes y después, no", () => {
    const t = { activa: true, fechaInicio: "2026-01-01", fechaFin: "2026-03-31" };
    expect(sinAplicar(t, "2025-12-31")).toBe("Aún no vigente");
    expect(sinAplicar(t, "2026-01-01")).toBe("");
    expect(sinAplicar(t, "2026-03-31")).toBe("");
    expect(sinAplicar(t, "2026-04-01")).toBe("Terminada");
    expect(sinAplicar({ ...t, activa: false }, "2026-02-01")).toBe("De baja");
  });
});

describe("datos de la tarifa", () => {
  it("exige el nombre y que no termine antes de empezar", () => {
    expect(() => cuerpoTarifa(formularioTarifaVacio(), true, "e1")).toThrow("Indica el nombre");
    expect(() => cuerpoTarifa({ ...formularioTarifaVacio(), nombre: "Verano", fechaInicio: "2026-08-01", fechaFin: "2026-07-01" }, true, "e1")).toThrow("antes de empezar");
  });

  it("solo lleva la empresa si es para una", () => {
    const f = { ...formularioTarifaVacio(), nombre: " Verano ", codigo: " VER " };
    expect(cuerpoTarifa(f, true, "e1")).toMatchObject({ nombre: "Verano", codigo: "VER", empresaId: null, divisa: "EUR", descripcion: null, fechaInicio: null });
    expect(cuerpoTarifa({ ...f, soloEstaEmpresa: true }, true, "e1").empresaId).toBe("e1");
  });
});

describe("cómo se pone un precio", () => {
  it("cada precio guardado se reconoce por su clase y se envía igual", () => {
    const precios = [
      guardado({ precio: 1.2345, descuento: 5 }),
      guardado({ cantidadDesde: 10, descuento: 12.5 }),
      guardado({ cantidadDesde: 20, descuento: -8 }),
      guardado({ cantidadDesde: 30, variacion: -0.1, descuento: 2 }),
    ];
    const f = formularioPreciosDe({ unidad: "caja", precioPor: 1, precios });
    expect(f.precios.map((p) => [p.clase, p.valor, p.descuento])).toEqual([["Precio", "1,2345", "5"], ["Descuento", "12,5", ""], ["Recargo", "8", ""], ["Importe", "-0,1", "2"]]);
    expect(cuerpoPrecios(f)).toEqual({ unidad: "caja", precioPor: 1, precios: precios.map(({ desde, hasta, cantidadDesde, precio, descuento, variacion }) => ({ desde, hasta, cantidadDesde, precio, descuento, variacion })) });
  });

  it("un precio de 0 es un precio, no uno sin escribir", () => {
    expect(cuerpoPrecios(form([fila({ valor: "0" })])).precios).toEqual([{ desde: null, hasta: null, cantidadDesde: 0, precio: 0, descuento: 0, variacion: 0 }]);
  });

  it("descarta los que no tienen valor y no deja guardar sin ninguno, repetidos, negativos o ilegibles", () => {
    expect(cuerpoPrecios(form([fila({ valor: "3" }), fila({ cantidadDesde: "10" })])).precios).toHaveLength(1);
    expect(() => cuerpoPrecios(form([fila({})]))).toThrow("al menos un precio");
    expect(() => cuerpoPrecios(form([fila({ valor: "1" }), fila({ valor: "2" })]))).toThrow("Dos precios empiezan el mismo día");
    expect(() => cuerpoPrecios(form([fila({ valor: "-1" })]))).toThrow("no puede ser negativo");
    expect(() => cuerpoPrecios(form([fila({ valor: "uno" })]))).toThrow("no es un número");
    expect(() => cuerpoPrecios(form([fila({ valor: "1", desde: "2026-02-01", hasta: "2026-01-01" })]))).toThrow("antes de empezar");
  });

  it("de las listas que valen un día gana la que ha empezado más tarde, y al terminar vuelve la anterior", () => {
    const precios = [fila({ clave: "a", valor: "2" }), fila({ clave: "a10", valor: "1,8", cantidadDesde: "10" }), fila({ clave: "o", valor: "1,5", desde: "2026-06-01", hasta: "2026-06-30" })];
    expect(preciosDelDia(precios, "2026-05-31").map((p) => p.clave)).toEqual(["a", "a10"]);
    expect(preciosDelDia(precios, "2026-06-30").map((p) => p.clave)).toEqual(["o"]);
    expect(preciosDelDia(precios, "2026-07-01").map((p) => p.clave)).toEqual(["a", "a10"]);
  });

  it("cambiar desde un día copia los que valen y deja los de antes; el mismo día no los repite", () => {
    const precios = [fila({ clave: "a", valor: "2" }), fila({ clave: "a10", valor: "1,8", cantidadDesde: "10" })];
    const con = conListaDesde(precios, "2026-06-01");
    expect(con.map((p) => [p.desde, p.cantidadDesde, p.valor])).toEqual([["2026-06-01", "", "2"], ["2026-06-01", "10", "1,8"], ["", "", "2"], ["", "10", "1,8"]]);
    expect(conListaDesde(con, "2026-06-01")).toBe(con);
  });
});

describe("cómo queda", () => {
  const articulo = { unidad: "ud", unidades: [{ unidad: "caja", factor: 12, tara: null, pesoBruto: null }], precioUnitario: 2, precioCompra: 1.5, porcentajeIva: 10 } as unknown as Parameters<typeof comoQueda>[0];
  const eur = { divisa: "EUR", preciosConIva: false };

  it("un precio con su descuento y su margen", () => {
    expect(comoQueda(articulo, form([]), fila({ valor: "2,5", descuento: "20" }), eur)).toEqual({ neto: 2, margen: 25 });
  });

  it("a partir de la ficha: menos un %, más un % o un importe, por la unidad del precio", () => {
    expect(comoQueda(articulo, form([], "1", "caja"), fila({ clase: "Descuento", valor: "10" }), eur)).toEqual({ neto: 21.6, margen: 16.67 });
    expect(comoQueda(articulo, form([]), fila({ clase: "Recargo", valor: "50" }), eur)).toEqual({ neto: 3, margen: 50 });
    expect(comoQueda(articulo, form([]), fila({ clase: "Importe", valor: "-0,5" }), eur)).toEqual({ neto: 1.5, margen: 0 });
  });

  it("con IVA incluido el margen es el del precio sin IVA", () => {
    expect(comoQueda(articulo, form([]), fila({ valor: "2,2" }), { divisa: "EUR", preciosConIva: true })).toEqual({ neto: 2.2, margen: 25 });
    expect(comoQueda(articulo, form([]), fila({ clase: "Descuento", valor: "0" }), { divisa: "EUR", preciosConIva: true })?.neto).toBe(2.2);
  });

  it("en otra divisa no se sabe el margen, ni lo que parte de la ficha", () => {
    expect(comoQueda(articulo, form([]), fila({ valor: "3" }), { divisa: "USD", preciosConIva: false })).toEqual({ neto: 3, margen: null });
    expect(comoQueda(articulo, form([]), fila({ clase: "Descuento", valor: "5" }), { divisa: "USD", preciosConIva: false })).toBeNull();
  });
});

describe("cómo queda un precio especial", () => {
  const articulo = { unidad: "ud", unidades: [], precioUnitario: 12, precioCompra: 4, porcentajeIva: 10 } as unknown as Parameters<typeof comoQueda>[0];
  const eur = { divisa: "EUR", preciosConIva: false };
  const tarifa = { precio: 10, descuento: 10, suma: true };

  it("el descuento se suma al de la tarifa o lo sustituye", () => {
    expect(comoQueda(articulo, form([]), fila({ clase: "Descuento", valor: "5" }), eur, tarifa)?.neto).toBe(8.55);
    expect(comoQueda(articulo, form([]), fila({ clase: "Descuento", valor: "5" }), eur, { ...tarifa, suma: false })?.neto).toBe(9.5);
  });

  it("un recargo o un importe cambian el precio y dejan el descuento de la tarifa", () => {
    expect(comoQueda(articulo, form([]), fila({ clase: "Recargo", valor: "20" }), eur, tarifa)?.neto).toBe(10.8);
    expect(comoQueda(articulo, form([]), fila({ clase: "Importe", valor: "-1" }), eur, tarifa)?.neto).toBe(8.1);
  });

  it("un precio fijo no depende de la tarifa", () => {
    expect(comoQueda(articulo, form([]), fila({ valor: "8", descuento: "50" }), eur, tarifa)).toEqual({ neto: 4, margen: 0 });
  });
});

it("de dónde sale un precio", () => {
  const p = { tarifaNombre: "Mayorista", ambito: "Articulo", sobre: null } as const;
  expect(explicaPrecio({ ...p, origen: "Cliente" })).toBe("Precio especial del cliente");
  expect(explicaPrecio({ ...p, origen: "TipoCliente", ambito: "Familia", sobre: "PVP" })).toBe("Precio especial de su tipo de cliente, por su familia, sobre la tarifa PVP");
  expect(explicaPrecio({ ...p, origen: "Tarifa", ambito: "Todos" })).toBe("Tarifa Mayorista, para todos los artículos");
  expect(explicaPrecio({ ...p, origen: "TarifaDefecto" })).toBe("Tarifa por defecto, Mayorista");
  expect(explicaPrecio({ ...p, origen: "Catalogo", ambito: null })).toBe("Precio de la ficha del artículo");
});

it("un precio con palabras", () => {
  expect(espacio(textoPrecio({ precio: 10.5, descuento: 5, variacion: 0 }, "EUR"))).toBe("10,50 € −5 %");
  expect(espacio(textoPrecio({ precio: null, descuento: 10, variacion: 0 }, "EUR"))).toBe("Ficha −10 %");
  expect(espacio(textoPrecio({ precio: null, descuento: -4, variacion: 0 }, "EUR"))).toBe("Ficha +4 %");
  expect(espacio(textoPrecio({ precio: null, descuento: 0, variacion: 0.2 }, "EUR"))).toBe("Ficha +0,20 €");
  expect(espacio(textoPrecio({ precio: null, descuento: 10, variacion: 0 }, "EUR", "Tarifa"))).toBe("Tarifa −10 %");
  expect(porUnidad("ud", 1)).toBe("ud");
  expect(porUnidad("ud", 1000)).toMatch(/^1\.?000 ud$/);
});
