import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { consultaPrecios, filtrosPreciosIniciales, porcentaje, porUnidad, vigencia, type LineaTarifa, type PrecioCompra, type PreciosCompra as Datos } from "../lib/preciosCompra";

const { get, post, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true } }));

import { PreciosCompra } from "./PreciosCompra";

// A5c: precios de compra de todos los artículos, cambio en bloque y tarifa del proveedor.

const precio = (p: Partial<PrecioCompra> & Pick<PrecioCompra, "productoId" | "articulo">): PrecioCompra => ({
  referencia: null, unidadBase: "ud", proveedorId: "p1", proveedor: "Ferretería SL", habitual: false, vigente: true, referenciaProveedor: null, unidadPedido: "ud", unidadPrecio: "ud", precioPor: 1,
  divisa: "EUR", tramos: [], desde: null, hasta: null, origen: null, documento: null, precioBase: null, anteriorBase: null, variacion: null, faltaCambio: false, mejor: false, masBarato: null, diferencia: null,
  proximoDesde: null, proximoNeto: null, ultimaCompra: null, ...p,
});
const TORNILLO = precio({
  productoId: "a1", articulo: "Tornillo", referencia: "TOR", referenciaProveedor: "F-100", precioPor: 1000, unidadPedido: "caja", desde: "2026-03-01", origen: "Importacion", documento: "Tarifa.xlsx",
  tramos: [{ cantidadDesde: 0, precio: 22, descuento: 40, descuento2: 5, neto: 12.54 }, { cantidadDesde: 5, precio: 20, descuento: 0, descuento2: 0, neto: 20 }],
  precioBase: 0.0125, anteriorBase: 0.012, variacion: 4.5, masBarato: "Almacenes SA", diferencia: 12, proximoDesde: "2027-01-01", proximoNeto: 13,
  ultimaCompra: { fecha: "2026-10-02", cantidad: 100, precio: 0.012, documento: "ALB-1" },
});
const TUERCA = precio({ productoId: "a2", articulo: "Tuerca" });
const DATOS: Datos = {
  dia: "2026-12-22", agrupacion: "Proveedor", filtros: [], grupos: [{ clave: "p1", nombre: "Ferretería SL", precios: [TORNILLO, TUERCA] }],
  resumen: { precios: 2, articulos: 2, proveedores: 1, suben: 1, bajan: 0, hayMasBarato: 1, terminan: 0, antiguos: 0, sinPrecio: 1, conPrecioFuturo: 1 },
};

const fila = (l: Partial<LineaTarifa> & Pick<LineaTarifa, "fila" | "estado">): LineaTarifa => ({
  codigo: null, descripcion: null, productoId: null, referencia: null, articulo: null, unidad: null, precioPor: 1, divisa: null, cantidadDesde: 0, anterior: null, nuevo: null, variacion: null, desde: null, avisos: [], ...l,
});

function Donde() {
  const l = useLocation();
  return <span data-testid="ruta">{l.pathname + l.search}</span>;
}
const abrir = async (ruta = "/precios-compra") => {
  render(<MemoryRouter initialEntries={[ruta]}><Donde /><Routes><Route path="/precios-compra" element={<PreciosCompra />} /><Route path="*" element={null} /></Routes></MemoryRouter>);
  await screen.findByRole("table", { name: "Precios de compra" });
};
const texto = (e: HTMLElement) => (e.textContent ?? "").replace(/\s/g, " ");

beforeEach(() => {
  vi.clearAllMocks();
  get.mockImplementation((ruta: string) => Promise.resolve(
    ruta.startsWith("/informes/precios-compra") ? DATOS : ruta === "/proveedores" ? [{ id: "p1", nombre: "Ferretería SL", activo: true }, { id: "p2", nombre: "Antiguo SL", activo: false }] : []));
});

describe("utilidades", () => {
  it("la consulta lleva solo los filtros puestos", () => {
    const f = { ...filtrosPreciosIniciales("p1"), dia: "2026-01-31", texto: " tor ", situacion: "Suben" as const };
    expect(consultaPrecios(f)).toBe("?dia=2026-01-31&proveedor=p1&texto=tor&situacion=Suben&agrupar=Proveedor&orden=Articulo");
  });

  it("escribe porcentajes, unidades y vigencias", () => {
    expect([porcentaje(4.46), porcentaje(-3), porcentaje(0)]).toEqual(["+4,5 %", "−3 %", "0 %"]);
    expect([porUnidad(1, "kg"), porUnidad(1000, "caja")]).toEqual(["kg", "1.000 cajas"]);
    expect([vigencia("2026-03-01", null), vigencia("2026-03-01", "2026-03-31"), vigencia(null, null)]).toEqual(["Desde el 01/03/2026", "Desde el 01/03/2026 hasta el 31/03/2026", ""]);
  });
});

describe("lista", () => {
  it("enseña tramos, descuentos, lo que ha cambiado y quién lo da más barato", async () => {
    await abrir();
    const t = texto(screen.getByText("Tornillo").closest("tr")!);
    ["Menos de 5 cajas", "5 cajas o más", "22,00 €", "−40+5 %", "12,54 €", "por 1.000 ud", "+4,5 %", "+12 % que Almacenes SA", "Tarifa del proveedor", "13,00 € el 01/01/2027", "02/10/2026"].forEach((x) => expect(t).toContain(x));
    expect(texto(screen.getByText("Tuerca").closest("tr")!)).toContain("Sin precio");
    fireEvent.click(screen.getByRole("button", { name: "Abrir los proveedores de Tornillo" }));
    expect(screen.getByTestId("ruta").textContent).toBe("/productos/a1?pestana=proveedores");
  });

  it("filtra por el proveedor de la dirección y por situación", async () => {
    await abrir("/precios-compra?proveedor=p1");
    expect(get.mock.calls.some(([r]) => String(r).includes("proveedor=p1"))).toBe(true);
    fireEvent.click(screen.getByRole("button", { name: /Subidas 1/ }));
    await waitFor(() => expect(get.mock.calls.some(([r]) => String(r).includes("situacion=Suben"))).toBe(true));
  });
});

describe("cambio en bloque", () => {
  it("enseña cómo quedan los elegidos y los cambia", async () => {
    const resultado = {
      lineas: [{ productoId: "a1", proveedorId: "p1", referencia: "TOR", articulo: "Tornillo", unidad: "ud", precioPor: 1000, divisa: "EUR", desde: "2027-01-10", avisos: ["Está de oferta hasta el 09/01/2027."], error: null,
        tramos: [{ cantidadDesde: 0, antes: { precio: 22, descuento: 0, descuento2: 0, neto: 22 }, despues: { precio: 23.1, descuento: 0, descuento2: 0, neto: 23.1 } }] }],
      cambian: 1, conError: 0, costesFicha: 1, aplicado: false,
    };
    post.mockResolvedValue(resultado);
    await abrir();
    expect(screen.getByRole("button", { name: /Modificar precios/ })).toHaveProperty("disabled", true);
    fireEvent.click(screen.getByRole("checkbox", { name: "Seleccionar Tornillo de Ferretería SL" }));
    fireEvent.click(screen.getByRole("button", { name: /Modificar precios/ }));
    const d = screen.getByRole("dialog", { name: "Modificar 1 precio" });
    fireEvent.change(within(d).getByLabelText("Subida (%)"), { target: { value: "5" } });
    fireEvent.change(within(d).getByLabelText("Redondear a"), { target: { value: "0.05" } });
    expect(texto(await within(d).findByRole("table", { name: "Precios resultantes" }))).toContain("23,10 €");
    expect(within(d).getByText("Está de oferta hasta el 09/01/2027.")).toBeTruthy();
    const [, cuerpo] = post.mock.calls.slice(-1)[0];
    expect(cuerpo).toMatchObject({ condiciones: [{ productoId: "a1", proveedorId: "p1" }], modo: "Porcentaje", valor: 5, redondeo: 0.05, hasta: null, costeFicha: true, previsualizar: true });
    fireEvent.click(within(d).getByRole("button", { name: "Cambiar 1 precio" }));
    expect((await screen.findByRole("status")).textContent).toBe("Cambiado 1 precio. Coste de la ficha cambiado en 1 artículo.");
    expect(post.mock.calls.slice(-1)[0][1]).toMatchObject({ previsualizar: false });
  });
});

describe("tarifa del proveedor", () => {
  it("lee el fichero, deja cambiar las columnas y aplica los precios", async () => {
    const columnas = [{ indice: 0, nombre: "Clave", ejemplo: "F-100" }, { indice: 1, nombre: "Base", ejemplo: "22" }];
    const tarifa = {
      lineas: [
        fila({ fila: 2, codigo: "F-100", estado: "Sube", productoId: "a1", referencia: "TOR", articulo: "Tornillo", unidad: "ud", precioPor: 1000, anterior: 20, nuevo: 22, variacion: 10, desde: "2026-12-22" }),
        fila({ fila: 3, codigo: "F-999", estado: "SinArticulo", nuevo: 3 }),
      ],
      noVienen: [{ productoId: "a2", referencia: "TUE", articulo: "Tuerca", referenciaProveedor: null }], costesFicha: 0, aplicada: false,
    };
    post.mockImplementation((_: string, c: { mapa: Record<string, number> | null }) => Promise.resolve(
      c.mapa?.Precio === undefined ? { columnas, mapa: { Referencia: 0 }, falta: "Indica en qué columna está el precio.", tarifa: null } : { columnas, mapa: c.mapa, falta: null, tarifa }));
    await abrir("/precios-compra?proveedor=p1");
    fireEvent.click(screen.getByRole("button", { name: "Importar tarifa" }));
    const d = screen.getByRole("dialog", { name: "Importar tarifa de proveedor" });
    expect(within(d).queryByRole("option", { name: "Antiguo SL" })).toBeNull();
    fireEvent.change(within(d).getByLabelText("Fichero de Excel o CSV"), { target: { files: [new File(["Clave;Base\nF-100;22\n"], "Tarifa.csv", { type: "text/csv" })] } });
    expect((await within(d).findByRole("alert")).textContent).toBe("Indica en qué columna está el precio.");
    fireEvent.change(within(d).getByLabelText("Precio"), { target: { value: "1" } });
    const tabla = await within(d).findByRole("table", { name: "Filas de la tarifa" });
    expect(texto(tabla)).toContain("+10 %");
    fireEvent.click(within(d).getByRole("button", { name: /Sin artículo 1/ }));
    expect(within(tabla).queryByText("Tornillo")).toBeNull();
    fireEvent.click(within(d).getByRole("button", { name: /No incluidos 1/ }));
    expect(within(d).getByText("Tuerca")).toBeTruthy();
    fireEvent.click(within(d).getByRole("button", { name: "Aplicar a 1 artículo" }));
    expect((await screen.findByRole("status")).textContent).toBe("Tarifa aplicada a 1 artículo.");
    expect(post.mock.calls.slice(-1)[0][1]).toMatchObject({ proveedorId: "p1", nombre: "Tarifa.csv", mapa: { Referencia: 0, Precio: 1 }, previsualizar: false, contenidoBase64: btoa("Clave;Base\nF-100;22\n") });
  });
});
