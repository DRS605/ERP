import { describe, it, expect } from "vitest";
import {
  cambianNiveles, conIva, cuerpoArticulo, cuerpoNiveles, formularioCopia, formularioDe, formularioVacio, margen, pestanaArticulo, sinIva,
} from "./articulos";
import { ARTICULO } from "./articulos.fixture";

describe("lib/articulos", () => {
  it("guardar una ficha sin tocarla devuelve los mismos datos y no pide reposición", () => {
    const f = formularioDe(ARTICULO);
    const cuerpo = cuerpoArticulo(f) as Record<string, unknown>;
    // Las unidades y los códigos van sin lo que calcula la API (factor, peso bruto, tipo).
    const sinCalculados = (campo: string, valor: unknown) => (campo === "unidades"
      ? (valor as { unidad: string }[]).map((u) => ({ ...u, factor: undefined, pesoBruto: undefined, volumenTotal: undefined }))
      : campo === "codigosBarras" ? (valor as { codigo: string }[]).map((c) => ({ ...c, factor: undefined, tipo: undefined })) : valor);
    for (const [campo, valor] of Object.entries(ARTICULO)) {
      if (campo in cuerpo) expect([campo, sinCalculados(campo, cuerpo[campo])]).toEqual([campo, sinCalculados(campo, valor)]);
    }
    expect(cuerpo).toMatchObject({ actividadNegocioId: "act1", clase: "Mercaderia", tipo: "Bien" });
    const transporte = { volumen: 1.25, unidadBulto: "caja", mercanciaPeligrosaId: "m1", adrNombreTecnico: "cobre", adrRegimen: "CantidadLimitada" as const, adrCantidad: 0.75, adrContaminante: true };
    expect(cuerpoArticulo(formularioDe({ ...ARTICULO, ...transporte }))).toMatchObject(transporte);
    expect(cambianNiveles(ARTICULO, f)).toBe(false);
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
  });

  it("rechaza números mal escritos y máximos menores que el mínimo", () => {
    expect(() => cuerpoArticulo({ ...formularioVacio(), nombre: "X", precioUnitario: "doce" })).toThrow("Precio de venta");
    expect(() => cuerpoNiveles({ ...formularioVacio(), stockMinimo: "10", stockMaximo: "5" })).toThrow("no puede ser menor");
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
