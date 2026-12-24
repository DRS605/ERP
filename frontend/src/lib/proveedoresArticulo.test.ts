import { describe, it, expect } from "vitest";
import { formularioVacio } from "./articulos";
import { conListaNueva, cuerpoProveedor, enDivisa, filaNueva, minimoPedido, netoPorBase, precioPara, precioVacio, unidadPedidoDe, unidadPrecioDe, type FilaPrecio, type FilaProveedor } from "./proveedoresArticulo";

const FORM = {
  ...formularioVacio(), unidad: "ud", unidadCompra: "caja", precioCompra: "1,2",
  unidades: [{ clave: "u1", unidad: "caja", cantidad: "12", en: "", tara: "", volumen: "" }, { clave: "u2", unidad: "palé", cantidad: "40", en: "caja", tara: "", volumen: "" }],
};
const precio = (desde: string, importe: string, mas: Partial<FilaPrecio> = {}): FilaPrecio => ({ ...precioVacio(desde), precio: importe, ...mas });
const fila = (mas: Partial<FilaProveedor> = {}): FilaProveedor => ({ ...filaNueva(FORM), proveedorId: "v1", ...mas });

describe("lib/proveedoresArticulo", () => {
  it("un proveedor nuevo sigue las unidades del artículo y empieza con el precio de su ficha", () => {
    const f = filaNueva(FORM);
    expect([unidadPedidoDe(FORM, f), unidadPrecioDe(FORM, f), f.precios[0].precio]).toEqual(["caja", "ud", "1,2"]);
    expect(unidadPedidoDe({ ...FORM, unidadCompra: "", unidad: "kg" }, f)).toBe("kg");
    expect(cuerpoProveedor(FORM, f)).toMatchObject({ unidadPedido: null, unidadPrecio: null, precioPor: 1, divisa: "EUR", precios: [{ precio: 1.2, hasta: null }] });
  });

  it("vale la lista que ha empezado más tarde y, en ella, el mayor tramo que se alcanza", () => {
    const l = [precio("2026-06-01", "11"), precio("2026-03-01", "8", { hasta: "2026-03-31" }), precio("2026-01-01", "10"), precio("2026-01-01", "9", { cantidadDesde: "20" })];
    expect(precioPara(l, "2025-12-31", 1)).toBeUndefined();
    expect(precioPara(l, "2026-02-01", 19)?.precio).toBe("10");
    expect(precioPara(l, "2026-02-01", 20)?.precio).toBe("9");
    expect(precioPara(l, "2026-03-31", 20)?.precio).toBe("8");
    expect(precioPara(l, "2026-04-01", 1)?.precio).toBe("10");
    expect(precioPara([precio("2026-01-01", "9", { cantidadDesde: "20" })], "2026-02-01", 1)?.precio).toBe("9");
  });

  it("calcula lo que cuesta la unidad base con descuentos, unidad y cantidad del precio", () => {
    const f = fila({ unidadPrecio: "caja", precioPor: "100" });
    expect(netoPorBase(FORM, f, precio("2026-01-01", "120", { descuento: "10", descuento2: "5" }))).toBe(0.0855);
    expect(netoPorBase(FORM, fila({ unidadPrecio: "palé" }), precio("2026-01-01", "480"))).toBe(1);
    expect(netoPorBase(FORM, f, precio("2026-01-01", ""))).toBeNull();
    expect(netoPorBase(FORM, fila({ unidadPrecio: "saco" }), precio("2026-01-01", "5"))).toBeNull();
  });

  it("una lista nueva parte de los precios de hoy y conserva los anteriores", () => {
    const l = [precio("2026-01-01", "10", { origen: "Albaran", documento: "AC-1" }), precio("2026-01-01", "9", { cantidadDesde: "20" })];
    const nueva = conListaNueva(l, "2026-05-01");
    expect(nueva.map((p) => [p.desde, p.precio, p.origen, p.documento])).toEqual([
      ["2026-05-01", "10", "Manual", null], ["2026-05-01", "9", "Manual", null], ["2026-01-01", "10", "Albaran", "AC-1"], ["2026-01-01", "9", "Manual", null],
    ]);
    expect(conListaNueva(nueva, "2026-05-01")).toBe(nueva);
  });

  it("el mínimo se redondea al múltiplo que sirve", () => {
    expect(minimoPedido(fila({ cantidadMinima: "10", multiplo: "4" }))).toBe(12);
    expect(minimoPedido(fila({ cantidadMinima: "10" }))).toBe(10);
  });

  it("dice qué impide guardar", () => {
    expect(() => cuerpoProveedor(FORM, fila({ unidadPedido: "saco" }))).toThrow("no tiene la unidad «saco»");
    expect(() => cuerpoProveedor(FORM, fila({ plazoEntregaDias: "2,5" }))).toThrow("número entero");
    expect(() => cuerpoProveedor(FORM, fila({ cantidadMinima: "tres" }))).toThrow("no es un número");
    expect(() => cuerpoProveedor(FORM, fila({ precios: [precio("", "5")] }))).toThrow("la fecha de inicio");
    expect(() => cuerpoProveedor(FORM, fila({ precios: [precio("2026-02-01", "5", { hasta: "2026-01-01" })] }))).toThrow("terminar antes");
    expect(cuerpoProveedor(FORM, fila({ precios: [precio("2026-02-01", "")] })).precios).toEqual([]);
  });

  it("escribe los importes en su divisa", () => {
    expect([enDivisa(1234.5, "EUR"), enDivisa(0.0855, "USD"), enDivisa(-2, "")]).toEqual(["1.234,50\u00a0€", "0,0855\u00a0USD", "−2,00\u00a0€"]);
  });
});
