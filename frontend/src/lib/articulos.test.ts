import { describe, it, expect } from "vitest";
import {
  cambiaComposicion, cambianNiveles, cambianProveedores, conIva, cuerpoArticulo, cuerpoComposicion, cuerpoNiveles, cuerpoProveedores,
  filasComposicion, formularioCopia, formularioDe, formularioVacio, margen, pestanaArticulo, sinIva, type Composicion,
} from "./articulos";
import { ARTICULO } from "./articulos.fixture";

const COMPOSICION: Composicion = {
  productoId: "p9", esCompuesto: true, costeTotal: 26.4,
  componentes: [{ componenteId: "p1", nombre: "Libro técnico", cantidad: 2.5, unidad: "ud", costeUnitario: 13.2, costeLinea: 33 }],
};

describe("lib/articulos", () => {
  it("guardar una ficha sin tocarla devuelve los mismos datos y no pide reposición, proveedores ni composición", () => {
    const f = formularioDe(ARTICULO);
    const cuerpo = cuerpoArticulo(f) as Record<string, unknown>;
    // Las unidades y los códigos van sin lo que calcula la API (factor, peso bruto, tipo).
    const sinCalculados = (campo: string, valor: unknown) => (campo === "unidades"
      ? (valor as { unidad: string }[]).map((u) => ({ ...u, factor: undefined, pesoBruto: undefined }))
      : campo === "codigosBarras" ? (valor as { codigo: string }[]).map((c) => ({ ...c, factor: undefined, tipo: undefined })) : valor);
    for (const [campo, valor] of Object.entries(ARTICULO)) {
      if (campo in cuerpo) expect([campo, sinCalculados(campo, cuerpo[campo])]).toEqual([campo, sinCalculados(campo, valor)]);
    }
    expect(cuerpo).toMatchObject({ actividadNegocioId: "act1", clase: "Mercaderia", tipo: "Bien" });
    expect(cambianNiveles(ARTICULO, f)).toBe(false);
    expect(cambianProveedores(ARTICULO, f)).toBe(false);
    expect(cambiaComposicion(COMPOSICION, { ...f, componentes: filasComposicion(COMPOSICION) })).toBe(false);
  });

  it("un servicio no lleva stock ni trazabilidad y su naturaleza fiscal es la de servicio", () => {
    expect(cuerpoArticulo({ ...formularioVacio(), nombre: "Hora", clase: "Servicio", controlarStock: true, seguimiento: "Lote" }))
      .toMatchObject({ tipo: "Servicio", controlarStock: false, seguimiento: "Ninguno" });
  });

  // El tipo decide el recargo de equivalencia: antes, la ficha clásica guardaba siempre «Servicio» sin preguntar.
  it("un artículo nuevo es un bien, y editar un servicio conserva que lo es", () => {
    expect(cuerpoArticulo({ ...formularioVacio(), nombre: "Caja de naranjas" })).toMatchObject({ clase: "Mercaderia", tipo: "Bien" });
    expect(cuerpoArticulo(formularioDe({ ...ARTICULO, clase: "Servicio", tipo: "Servicio", controlarStock: false }))).toMatchObject({ clase: "Servicio", tipo: "Servicio" });
  });

  it("la copia lleva todo menos lo que identifica al original", () => {
    const c = formularioCopia(ARTICULO);
    expect(c).toMatchObject({ nombre: "Libro técnico (copia)", referencia: "", codigosBarras: [], precioUnitario: "24,5", stockMinimo: "20" });
    expect(c.unidades).toHaveLength(1);
    expect(c.proveedores).toHaveLength(1);
  });

  it("la composición exige cantidades positivas y componentes sin repetir, y descarta las filas vacías", () => {
    const con = (...l: [string, string][]) => ({ ...formularioVacio(), componentes: l.map(([componenteId, cantidad], i) => ({ clave: `c${i}`, componenteId, cantidad })) });
    expect(cuerpoComposicion(con(["p1", "2,5"], ["", "1"]))).toEqual({ componentes: [{ componenteId: "p1", cantidad: 2.5 }] });
    expect(() => cuerpoComposicion(con(["p1", "0"]))).toThrow("mayor que cero");
    expect(() => cuerpoComposicion(con(["p1", "1"], ["p1", "2"]))).toThrow("dos veces");
    expect(cambiaComposicion(COMPOSICION, con())).toBe(true);
    expect(cambiaComposicion(null, con())).toBe(false);
  });

  it("rechaza números mal escritos, máximos menores que el mínimo y proveedores repetidos", () => {
    expect(() => cuerpoArticulo({ ...formularioVacio(), nombre: "X", precioUnitario: "doce" })).toThrow("Precio de venta");
    expect(() => cuerpoNiveles({ ...formularioVacio(), stockMinimo: "10", stockMaximo: "5" })).toThrow("no puede ser menor");
    const p = formularioDe(ARTICULO).proveedores[0];
    expect(() => cuerpoProveedores({ ...formularioVacio(), proveedores: [p, { ...p, clave: "otra" }] })).toThrow("dos veces");
  });

  it("calcula margen y PVP, y sabe en qué pestaña está cada error", () => {
    expect(margen(24, 13.2)).toBe(45);
    expect(margen(0, 5)).toBeNull();
    expect(conIva(10, 21)).toBe(12.1);
    expect(sinIva(12.1, 21)).toBe(10);
    expect(pestanaArticulo("Un componente no puede repetirse; suma la cantidad.")).toBe("composicion");
    expect(pestanaArticulo("Ya hay un artículo con el código LIBRO.")).toBe("datos");
  });
});
