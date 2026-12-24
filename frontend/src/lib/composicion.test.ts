import { describe, expect, it } from "vitest";
import { cuerpoArticulo, formularioVacio } from "./articulos";
import {
  cambiaComposicion, cifrasComposicion, costeCalculado, cuerpoComposicion, esKit, formularioComposicion, moverFila, precioCalculado, type Composicion, type FilaComponente, type ReglasComposicion,
} from "./composicion";

const COMPOSICION: Composicion = {
  productoId: "p9", esCompuesto: true, costeTotal: 33, tipo: "Fabricacion", costeSegunComponentes: true,
  componentes: [{ componenteId: "p1", nombre: "Libro técnico", cantidad: 2.5, unidad: "ud", costeUnitario: 13.2, costeLinea: 33, merma: 4 }],
};
const DATOS = { naranja: { precioUnitario: 1.2, precioCompra: 0.6, pesoNeto: 1 }, caja: { precioUnitario: 0.5, precioCompra: 0.3, pesoNeto: 0.2, pesoBruto: 0.25 }, montaje: { precioUnitario: 3, precioCompra: 2, esServicio: true } };

function con(filas: Partial<FilaComponente>[], reglas: Partial<ReglasComposicion> = {}) {
  const f = formularioVacio();
  return { ...f, nombre: "Lote", componentes: filas.map((x, i) => ({ clave: `c${i}`, componenteId: "", cantidad: "1", merma: "", ajuste: "", ...x })), reglas: { ...f.reglas, ...reglas } };
}

describe("lib/composicion", () => {
  it("la que se lee y no se toca no se vuelve a guardar", () => {
    const f = { ...formularioVacio(), ...formularioComposicion(COMPOSICION) };
    expect(cambiaComposicion(COMPOSICION, f)).toBe(false);
    expect(cambiaComposicion(COMPOSICION, { ...f, reglas: { ...f.reglas, tipo: "Kit" } })).toBe(true);
    expect(cambiaComposicion(COMPOSICION, con([]))).toBe(true);
    expect(cambiaComposicion(null, con([]))).toBe(false);
  });

  it("cambiar el orden es un cambio", () => {
    const leida = { ...COMPOSICION, componentes: [...COMPOSICION.componentes, { ...COMPOSICION.componentes[0], componenteId: "p2" }] };
    const f = { ...formularioVacio(), ...formularioComposicion(leida) };
    expect(cambiaComposicion(leida, { ...f, componentes: moverFila(f.componentes, 1, 0) })).toBe(true);
  });

  it("exige cantidades positivas y componentes sin repetir, y descarta las filas vacías", () => {
    expect(cuerpoComposicion(con([{ componenteId: "p1", cantidad: "2,5" }, {}])).componentes).toEqual([{ componenteId: "p1", cantidad: 2.5, merma: 0, ajustePrecio: 0 }]);
    expect(() => cuerpoComposicion(con([{ componenteId: "p1", cantidad: "0" }]))).toThrow("mayor que cero");
    expect(() => cuerpoComposicion(con([{ componenteId: "p1" }, { componenteId: "p1" }]))).toThrow("Componente repetido");
    expect(() => cuerpoComposicion(con([{ componenteId: "p1", merma: "-3" }]))).toThrow("Merma");
    expect(cuerpoComposicion(con([{}]))).toEqual({ componentes: [] });
  });

  it("un kit no lleva merma y cuesta siempre lo que sus componentes; el ajuste cuenta solo si el precio sale de ellos", () => {
    const filas = [{ componenteId: "p1", merma: "5", ajuste: "-10" }];
    expect(cuerpoComposicion(con(filas, { tipo: "Kit", precioSegun: true, ajuste: "-2,5", desglosar: true }))).toEqual({
      componentes: [{ componenteId: "p1", cantidad: 1, merma: 0, ajustePrecio: -10 }], tipo: "Kit", precioSegunComponentes: true, ajustePrecio: -2.5, costeSegunComponentes: true, desglosarEnDocumentos: true,
    });
    expect(cuerpoComposicion(con(filas, { ajuste: "7", desglosar: true }))).toEqual({
      componentes: [{ componenteId: "p1", cantidad: 1, merma: 5, ajustePrecio: 0 }], tipo: "Fabricacion", precioSegunComponentes: false, ajustePrecio: 0, costeSegunComponentes: false, desglosarEnDocumentos: false,
    });
  });

  it("sin componentes no es un compuesto, digan lo que digan sus reglas", () => {
    const vacio = con([{}], { tipo: "Kit", precioSegun: true });
    expect([esKit(vacio), precioCalculado(vacio), costeCalculado(vacio)]).toEqual([false, false, false]);
    const kit = con([{ componenteId: "p1" }], { tipo: "Kit" });
    expect([esKit(kit), precioCalculado(kit), costeCalculado(kit)]).toEqual([true, false, true]);
  });

  it("un kit se guarda sin existencias propias", () => {
    const f = { ...con([{ componenteId: "p1" }], { tipo: "Kit" }), controlarStock: true, seguimiento: "Lote" as const, stockInicial: "5" };
    expect(cuerpoArticulo(f)).toMatchObject({ controlarStock: false, seguimiento: "Ninguno", stockInicial: 0 });
    expect(cuerpoArticulo({ ...f, reglas: { ...f.reglas, tipo: "Fabricacion" } })).toMatchObject({ controlarStock: true, seguimiento: "Lote", stockInicial: 5 });
  });

  it("suma coste con merma, precio con ajustes y peso como la API", () => {
    const datosDe = (id: string) => DATOS[id as keyof typeof DATOS];
    const fabrica = cifrasComposicion(con([{ componenteId: "naranja", cantidad: "10", merma: "5" }, { componenteId: "caja" }, { componenteId: "montaje" }]), datosDe);
    expect(fabrica).toMatchObject({ coste: 8.6, venta: 15.5, precio: 15.5, peso: { neto: 10.2, bruto: 10.25 } });
    const kit = cifrasComposicion(con([{ componenteId: "naranja", cantidad: "10", ajuste: "10" }, { componenteId: "caja", ajuste: "-100" }], { tipo: "Kit", precioSegun: true, ajuste: "-10" }), datosDe);
    expect(kit).toMatchObject({ coste: 6.3, venta: 13.2, precio: 11.88 });
    expect(cifrasComposicion(con([{ componenteId: "naranja" }, { componenteId: "x" }]), (id) => (id === "x" ? { precioUnitario: 1, precioCompra: 1 } : datosDe(id)))).toMatchObject({ peso: null, faltaPeso: true });
  });
});
