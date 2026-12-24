import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { conElDeLaFicha, consultaMargenes, cuerpoPreciosFicha, filtrosMargenesIniciales, modosFicha, type CosteArticulo, type FormularioPreciosFicha, type MargenArticulo, type PrecioCambiado } from "../lib/margenes";

const { get, post, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), archivo: vi.fn(), permisos: { faltan: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.faltan.includes(p) } }));

import { Margenes } from "./Margenes";

// A8a: lo que deja cada artículo y el cambio de los precios de las fichas en bloque.

const articulo = (a: Partial<MargenArticulo> & { productoId: string; articulo: string }): MargenArticulo => ({
  referencia: a.productoId.toUpperCase(), unidad: "ud", familiaId: "f1", familia: "Papelería", marcaId: null, marca: null, precio: 10, precioConIva: 12.1, coste: 7, costeDeFicha: false, margen: 3,
  margenPorcentaje: 30, objetivo: 30, precioObjetivo: 10, situacion: "EnObjetivo", segunComponentes: false, ...a,
});
const DATOS = {
  dia: "2026-12-23", coste: "Ficha", tarifa: null as string | null, agrupacion: "Familia", filtros: [],
  grupos: [
    { clave: "f1", nombre: "Papelería", articulos: [articulo({ productoId: "a1", articulo: "Folios" }), articulo({ productoId: "a2", articulo: "Sobres", precio: 6, precioConIva: 7.26, margen: -1, margenPorcentaje: -16.67, situacion: "BajoCoste" })] },
    { clave: "", nombre: "Sin familia", articulos: [articulo({ productoId: "a3", articulo: "Bolsa", precio: 0, precioConIva: 0, coste: null, margen: null, margenPorcentaje: null, objetivo: null, precioObjetivo: null, situacion: "SinPrecio" })] },
  ],
  resumen: { articulos: 3, sinPrecio: 1, sinCoste: 0, bajoCoste: 1, bajoObjetivo: 0, enObjetivo: 1, sinObjetivo: 0 },
};
const cambiado = (c: Partial<PrecioCambiado> & { productoId: string; nombre: string }): PrecioCambiado => ({
  codigo: null, unidad: "ud", partida: 7, antes: 6, antesConIva: 7.26, despues: 10, despuesConIva: 12.1, margen: 30, cambia: true, avisos: [], error: null, ...c,
});

function Donde() {
  const l = useLocation();
  return <span data-testid="ruta">{l.pathname + l.search}</span>;
}
const abrir = (ruta = "/margenes") => render(<MemoryRouter initialEntries={[ruta]}><Donde /><Routes><Route path="/margenes" element={<Margenes />} /><Route path="*" element={null} /></Routes></MemoryRouter>);
const texto = (e: HTMLElement) => (e.textContent ?? "").replace(/\s/g, " ");
const pedidas = () => get.mock.calls.map((c) => c[0] as string).filter((r) => r.startsWith("/informes/margenes"));
const ultima = () => new URLSearchParams(pedidas().pop()!.split("?")[1]);

beforeEach(() => {
  vi.clearAllMocks();
  permisos.faltan = [];
  get.mockImplementation((ruta: string) => Promise.resolve(
    ruta.startsWith("/informes/margenes") ? DATOS
      : ruta.startsWith("/tarifas") ? [{ id: "t1", nombre: "Mayorista", activa: true }]
        : ruta.startsWith("/familias") ? [{ id: "f1", nombre: "Papelería", rutaCompleta: "Papelería", activo: true }]
          : ruta === "/marcas" ? [{ id: "m1", nombre: "Acme", articulos: 2 }] : []));
  post.mockImplementation((_: string, cuerpo: { previsualizar: boolean }) => Promise.resolve({
    precio: "Venta", cambian: 1, conError: 1, aplicado: !cuerpo.previsualizar,
    articulos: [cambiado({ productoId: "a2", nombre: "Sobres", avisos: ["Cambia mucho: compruébalo."] }), cambiado({ productoId: "a3", nombre: "Bolsa", partida: null, cambia: false, margen: null, error: "No tiene coste." })],
  }));
});

describe("utilidades", () => {
  it("la consulta lleva solo lo elegido", () => {
    expect(consultaMargenes(filtrosMargenesIniciales())).toBe("?coste=Ficha&agrupar=Familia&orden=Articulo");
    expect(consultaMargenes(filtrosMargenesIniciales({ tarifa: "t1", texto: " fol ", situacion: "BajoCoste", coste: "Medio" }))).toBe("?coste=Medio&agrupar=Familia&orden=Articulo&tarifa=t1&texto=fol&situacion=BajoCoste");
  });

  it("el coste de la ficha es el que hay escrito, aunque no esté guardado", () => {
    const uno = (clase: CosteArticulo["clase"], importe: number): CosteArticulo => ({ clase, importe, fecha: null, detalle: null, proveedorId: null, habitual: false, deValoracion: clase === "Ficha" });
    expect(conElDeLaFicha([uno("Ficha", 5), uno("Medio", 6)], 7, false).map((c) => [c.clase, c.importe, c.deValoracion])).toEqual([["Ficha", 7, true], ["Medio", 6, false]]);
    expect(conElDeLaFicha([uno("Medio", 6)], 3, true).map((c) => c.clase)).toEqual(["Componentes", "Medio"]);
    expect(conElDeLaFicha([uno("Ficha", 5)], 0, false)).toEqual([]);
  });

  it("solo se calcula cuando está todo, y el de compra no lleva margen ni IVA", () => {
    const f: FormularioPreciosFicha = { alcance: "todos", familiaId: "f1", marcaId: "", precio: "Venta", partida: "Suyo", modo: "Porcentaje", valor: "", redondeo: 0, haciaArriba: true, conIva: true, soloSubir: false };
    expect(cuerpoPreciosFicha(f, [], [])).toEqual({ motivo: "" });
    expect(cuerpoPreciosFicha({ ...f, valor: "x" }, [], [])).toEqual({ motivo: "Indica un número." });
    expect(cuerpoPreciosFicha({ ...f, partida: "Coste", modo: "Margen", valor: "100" }, [], [])).toEqual({ motivo: "El margen sobre la venta tiene que ser menor que el 100 %." });
    expect(cuerpoPreciosFicha({ ...f, valor: "5" }, [], [])).toEqual({
      cuerpo: { precio: "Venta", partida: "Suyo", modo: "Porcentaje", valor: 5, productoIds: null, familiaId: "f1", marcaId: null, multiplo: 0, menos: 0, haciaArriba: false, conIva: false, soloSubir: false },
    });
    // Solo redondear también es cambiar.
    expect(cuerpoPreciosFicha({ ...f, alcance: "elegidos", redondeo: 8 }, ["a1"], ["a1", "a2"])).toEqual({
      cuerpo: { precio: "Venta", partida: "Suyo", modo: "Porcentaje", valor: 0, productoIds: ["a1"], familiaId: null, marcaId: null, multiplo: 1, menos: 0.01, haciaArriba: true, conIva: true, soloSubir: false },
    });
    expect(modosFicha("Compra", "UltimaCompra").map((m) => m.valor)).toEqual(["Porcentaje", "Importe"]);
    expect(modosFicha("Venta", "Suyo").map((m) => m.valor)).toEqual(["Porcentaje", "Importe"]);
  });
});

describe("pantalla", () => {
  it("enseña lo que deja cada artículo por familias, y abre su ficha", async () => {
    abrir("/margenes?familia=f1");
    const tabla = await screen.findByRole("table", { name: "Márgenes" });
    expect(ultima().get("familia")).toBe("f1");
    const filas = within(tabla).getAllByRole("row").slice(1).map(texto);
    expect(filas[0]).toBe("Papelería 2 artículos");
    expect(filas[1]).toBe("FoliosA110,00 €12,10 € con IVA7,00 €3,00 €por ud30 %30 %—");
    expect(filas[2]).toBe("SobresA26,00 €7,26 € con IVA7,00 €−1,00 €por ud−16,67 %30 %10,00 €");
    expect(filas[4]).toBe("BolsaA3Sin precioSin coste————");
    // Solo salen las situaciones que hay.
    expect(within(screen.getByRole("group", { name: "Situación" })).getAllByRole("button").map(texto)).toEqual(["Todos 3", "Bajo coste 1", "En su objetivo 1", "Sin precio 1"]);
    fireEvent.click(screen.getByRole("button", { name: /Bajo coste/ }));
    await waitFor(() => expect(ultima().get("situacion")).toBe("BajoCoste"));
    fireEvent.click(screen.getByRole("button", { name: "Quitar filtros" }));
    await waitFor(() => expect(ultima().get("familia")).toBeNull());
    fireEvent.click(screen.getByRole("button", { name: "Folios" }));
    expect(screen.getByTestId("ruta")).toHaveTextContent("/productos/a1?pestana=precios");
  });

  it("cambia los precios de los elegidos viendo antes cómo quedan", async () => {
    abrir();
    fireEvent.click(await screen.findByLabelText("Seleccionar Sobres"));
    fireEvent.click(screen.getByLabelText("Seleccionar los de Sin familia"));
    fireEvent.click(screen.getByRole("button", { name: /^Cambiar precios/ }));
    const dialogo = within(screen.getByRole("dialog"));
    // De entrada, el margen de la familia de cada uno sobre su coste.
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/productos/precios", expect.objectContaining({ precio: "Venta", partida: "Coste", modo: "MargenFamilia", productoIds: ["a2", "a3"], previsualizar: true })));
    const tabla = await dialogo.findByRole("table", { name: "Precios resultantes" });
    expect(within(tabla).getAllByRole("row").slice(1).map(texto)).toEqual([
      "SobresCambia mucho: compruébalo.7,00 €6,00 €7,26 € con IVA10,00 €12,10 € con IVA30 %", "BolsaNo tiene coste.—6,00 €7,26 € con IVA——",
    ]);
    fireEvent.change(dialogo.getByLabelText("Redondeo"), { target: { value: "8" } });
    fireEvent.click(dialogo.getByLabelText("Redondear siempre hacia arriba"));
    fireEvent.click(dialogo.getByLabelText("No reducir ningún precio"));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/productos/precios", expect.objectContaining({ multiplo: 1, menos: 0.01, haciaArriba: true, conIva: true, soloSubir: true })));
    fireEvent.click(await dialogo.findByRole("button", { name: "Cambiar 1 precio" }));
    expect(await screen.findByRole("status")).toHaveTextContent("Cambiado 1 precio. 1 no se ha podido calcular y no cambia.");
    expect(post).toHaveBeenLastCalledWith("/productos/precios", expect.objectContaining({ previsualizar: false }));
    expect(screen.queryByRole("dialog")).toBeNull();
    await waitFor(() => expect(pedidas().length).toBe(2));
    expect(screen.getByLabelText("Seleccionar Sobres")).not.toBeChecked();
  });

  it("el precio de compra se pone desde el que tiene o lo que ha costado, sin margen", async () => {
    abrir();
    await screen.findByRole("table", { name: "Márgenes" });
    fireEvent.click(screen.getByRole("button", { name: "Cambiar precios" }));
    const dialogo = within(screen.getByRole("dialog"));
    fireEvent.click(dialogo.getByRole("button", { name: "Precio de compra" }));
    expect(within(dialogo.getByLabelText("Partir de")).getAllByRole("option").map(texto)).toEqual(["Precio actual", "El coste medio del almacén", "El coste de la última entrada"]);
    fireEvent.change(dialogo.getByLabelText("Artículos"), { target: { value: "todos" } });
    fireEvent.change(await dialogo.findByLabelText("Marca"), { target: { value: "m1" } });
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/productos/precios", expect.objectContaining({ precio: "Compra", partida: "UltimaCompra", modo: "Porcentaje", valor: 0, productoIds: null, marcaId: "m1", conIva: false })));
  });

  it("los de una tarifa se cambian en ella, y sin permiso no se cambia ninguno", async () => {
    const { unmount } = abrir("/margenes?tarifa=t1");
    await screen.findByRole("table", { name: "Márgenes" });
    expect(ultima().get("tarifa")).toBe("t1");
    expect(screen.queryByRole("button", { name: /Cambiar precios/ })).toBeNull();
    expect(screen.queryByLabelText("Seleccionar todos")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Abrir la tarifa" }));
    expect(screen.getByTestId("ruta")).toHaveTextContent("/tarifas/t1?pestana=precios");
    unmount();
    permisos.faltan = ["producto.gestionar", "datos.exportar"];
    abrir();
    await screen.findByRole("table", { name: "Márgenes" });
    expect(screen.queryByRole("button", { name: /Cambiar precios/ })).toBeNull();
    expect(screen.queryByRole("button", { name: "Exportar CSV" })).toBeNull();
  });
});
