import { describe, expect, it } from "vitest";
import {
  cantidadQueSirve, comoSirve, conArticulo, conLeido, conPropuesta, conUnidad, cuerpoLinea, eurLinea, importeLinea, leerDescuento, lineaVacia, textoDescuento, type LineaForm, type ProductoCompra,
  type PropuestaCompra,
} from "./pedidosCompra";
import { numeroDeTexto } from "./tabla";
import type { ArticuloLeido } from "./codigosBarras";

const PAPEL: ProductoCompra = { id: "p1", referencia: "PAP", nombre: "Papel A4", precioCompra: 4, unidad: "paquete", unidadCompra: "caja", factorCompra: 5, unidades: [{ unidad: "caja", factor: 5 }] };
const TARIFA: PropuestaCompra = {
  referencia: "PA-80", unidad: "caja", factor: 5, precio: 18, descuento: 10, descuento2: 5, precioNeto: 15.39, origen: "Proveedor", divisa: null, faltaCambio: false, precioDesde: "2026-01-01", tramoDesde: 0,
  unidadPedido: "caja", cantidadMinima: 0, multiplo: 0, plazoEntregaDias: 4,
};
const linea = (campos: Partial<LineaForm>): LineaForm => ({ ...lineaVacia(), ...campos });

describe("líneas de un pedido de compra", () => {
  it("lee uno o dos descuentos y los vuelve a escribir igual", () => {
    expect(leerDescuento("")).toEqual([0, 0]);
    expect(leerDescuento("7,5 %")).toEqual([7.5, 0]);
    expect(leerDescuento("40 + 5")).toEqual([40, 5]);
    for (const mal of ["40+", "a", "101", "-1", "1+2+3"]) expect(leerDescuento(mal)).toBeNull();
    expect(textoDescuento(40, 5)).toBe("40+5");
    expect(textoDescuento(7.5, 0)).toBe("7,5");
    expect(textoDescuento(0, 5)).toBe("0+5");
    expect(textoDescuento(0, 0)).toBe("");
  });

  it("encadena los descuentos en el importe y guarda los decimales de un precio por miles", () => {
    expect(importeLinea(linea({ cantidad: "10", precioUnitario: "20", descuento: "40+5" }))).toBe(114);
    expect(importeLinea(linea({ cantidad: "5000", precioUnitario: "0.01235" }))).toBe(61.75);
    expect(eurLinea(0.01235)).toBe("0,01235\u00a0€");
    expect(eurLinea(18)).toBe("18,00\u00a0€");
  });

  it("un cero con decimales no son miles", () => {
    expect(numeroDeTexto("0.125")).toBe(0.125);
    expect(numeroDeTexto("1.250")).toBe(1250);
  });

  it("al elegir el artículo entra lo de su ficha y después lo del proveedor", () => {
    const l = conArticulo(linea({ cantidad: "4" }), PAPEL);
    expect([l.unidad, l.precioUnitario, l.descripcion]).toEqual(["caja", "20", "Papel A4"]);
    const p = conPropuesta(l, TARIFA);
    expect([p.unidad, p.precioUnitario, p.descuento, p.referencia]).toEqual(["caja", "18", "10+5", "PA-80"]);
    expect(conArticulo(p, undefined)).toMatchObject({ productoId: "", unidad: "", referencia: "", descuento: "", propuesta: null });
  });

  it("lo escrito a mano no lo cambia la propuesta", () => {
    const l = linea({ productoId: "p1", unidad: "paquete", precioUnitario: "3", descuento: "", referencia: "MIA", aMano: { precio: true, unidad: true, referencia: true } });
    expect(conPropuesta(l, TARIFA)).toMatchObject({ unidad: "paquete", precioUnitario: "3", descuento: "", referencia: "MIA" });
  });

  it("al cambiar de unidad el precio pasa a la nueva", () => {
    expect(conUnidad(linea({ productoId: "p1", unidad: "caja", precioUnitario: "20" }), "paquete", PAPEL)).toMatchObject({ unidad: "paquete", precioUnitario: "4", aMano: { unidad: true } });
  });

  it("dice lo que sirve el proveedor cuando se pide menos o fuera de sus múltiplos", () => {
    const pide = (cantidad: string, unidad: string, mas: Partial<PropuestaCompra>) => cantidadQueSirve(linea({ cantidad, unidad, propuesta: { ...TARIFA, ...mas } }), PAPEL);
    expect(pide("3", "caja", {})).toBeNull();
    expect(pide("3", "caja", { cantidadMinima: 10 })).toEqual({ cantidad: 10, unidad: "caja" });
    expect(pide("12", "paquete", { multiplo: 1 })).toEqual({ cantidad: 3, unidad: "caja" });
    expect(pide("15", "paquete", { multiplo: 1 })).toBeNull();
    expect(pide("7", "caja", { cantidadMinima: 3, multiplo: 5 })).toEqual({ cantidad: 10, unidad: "caja" });
    expect(comoSirve({ ...TARIFA, cantidadMinima: 10, multiplo: 5 })).toBe("Sirve un mínimo de 10 cajas, de 5 en 5");
    expect(comoSirve({ ...TARIFA, multiplo: 5 })).toBe("Sirve cajas de 5 en 5");
    expect(comoSirve({ ...TARIFA, multiplo: 1 })).toBe("Sirve cajas sin partir");
  });

  it("lo que aún se pregunta lo pone el servidor; lo demás viaja como se ve", () => {
    const l = conPropuesta(conArticulo(linea({ cantidad: "4" }), PAPEL), TARIFA);
    expect(cuerpoLinea(l, 1)).toEqual({ productoId: "p1", descripcion: "Papel A4", cantidad: 4, unidad: "caja", precioUnitario: 18, descuento: 10, descuento2: 5, referenciaProveedor: "PA-80" });
    expect(cuerpoLinea({ ...l, leyendo: true }, 1)).toMatchObject({ unidad: null, precioUnitario: null, descuento: null, descuento2: null, referenciaProveedor: null });
    expect(cuerpoLinea({ ...l, leyendo: true, aMano: { precio: true } }, 1)).toMatchObject({ precioUnitario: 18, descuento: 10 });
    expect(cuerpoLinea(linea({ descripcion: "Portes" }), 1)).toMatchObject({ productoId: null, precioUnitario: 0, unidad: null });
    expect(() => cuerpoLinea({ ...l, descuento: "x" }, 2)).toThrow("Línea 2: «x» no es un descuento");
  });

  it("el lector suma a la línea del artículo en esa unidad o llena la primera vacía", () => {
    const leido = { producto: { ...PAPEL, precioCompra: 4 }, unidad: "caja", factor: 5, cantidad: 5 } as unknown as ArticuloLeido;
    const una = conLeido([lineaVacia()], leido);
    expect(una).toHaveLength(1);
    expect(una[0]).toMatchObject({ productoId: "p1", cantidad: "1", unidad: "caja", precioUnitario: "20" });
    expect(conLeido(una, leido)[0].cantidad).toBe("2");
  });
});
