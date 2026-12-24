import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";
import type { PrecioResuelto } from "../lib/tarifas";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { conPrecios } from "../lib/preciosVenta";
import { cuerpoLineaAlbaran, lineaLibre, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import { totalesLineas, type LineaConIva } from "../lib/totalesVenta";
import { facturaDePrueba } from "../lib/facturas.fixture";
import { Facturas } from "./Facturas";

const precio = (c: Partial<PrecioResuelto> = {}): PrecioResuelto => ({
  productoId: "p1", precio: 11.4, precioSinDescuento: 12, descuentoPorcentaje: 5, precioConIva: 13.794, origen: "Tarifa", tarifaId: "t1", tarifaNombre: "Mayorista", ambito: "Articulo",
  cantidadDesde: 0, hasta: null, permiteCambiar: true, faltaCambio: null, sobre: null, ...c,
});
const PRODUCTOS = [{ id: "p1", nombre: "Agua 1L", referencia: "A1", precioUnitario: 20, codigoIva: "IVA21" }];
const linea = (c: Partial<LineaEnAlbaran> = {}): LineaEnAlbaran => ({ ...lineaLibre("IVA21"), aMano: false, productoId: "p1", descripcion: "Agua 1L", cantidad: 1, precioUnitario: 20, descuento: 0, codigoIva: "IVA21", ...c });

interface Peticion { clienteId: string | null; fecha: string | null; lineas: { productoId: string; cantidad: number }[] }
/** Mayorista (c1): 12 € −5 %, y 10 € desde 10 unidades. Minorista (c2): 18 €. Sin cliente, el de la ficha. */
let tarifa = (p: Peticion, cantidad: number): PrecioResuelto =>
  p.clienteId === "c1" ? (cantidad >= 10 ? precio({ precioSinDescuento: 10, precio: 9.5, cantidadDesde: 10 }) : precio())
    : p.clienteId === "c2" ? precio({ precioSinDescuento: 18, precio: 18, descuentoPorcentaje: 0, tarifaNombre: "Minorista" })
      : precio({ precioSinDescuento: 20, precio: 20, descuentoPorcentaje: 0, origen: "Catalogo", ambito: null });
const conTarifa = tarifa;
let datos: Record<string, unknown>;

beforeEach(() => {
  tarifa = conTarifa;
  for (const f of [get, post, put, del]) f.mockReset();
  datos = {
    "/clientes": [{ id: "c1", nombre: "Mayorista SL", recargoEquivalencia: false }, { id: "c2", nombre: "Minorista SL", recargoEquivalencia: true }],
    "/productos": PRODUCTOS,
    "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }],
    "/facturas/x": facturaDePrueba({ id: "x" }), "/clientes/c1": { id: "c1", codigo: "1", nombre: "Mayorista SL" }, "/productos/p1": PRODUCTOS[0],
    "/clientes/buscar": { elementos: [{ id: "c1", codigo: "1", nombre: "Mayorista SL" }, { id: "c2", codigo: "2", nombre: "Minorista SL" }] }, "/productos/buscar": { elementos: PRODUCTOS },
    "/facturas/nueva": { propuesta: { comercialId: null, transportistaId: null, incoterm: null, portes: "NoAplica", observaciones: null }, documentos: [], facturas: "TodoJunto", porcentajeIrpf: 0, descuentoProntoPago: 0, recargoEquivalencia: false },
  };
  get.mockImplementation((ruta: string) => Promise.resolve(datos[ruta] ?? datos[ruta.split("?")[0]] ?? []));
  post.mockImplementation((ruta: string, cuerpo: Peticion) => Promise.resolve(ruta === "/precios-venta" ? cuerpo.lineas.map((l) => tarifa(cuerpo, l.cantidad)) : { id: "x" }));
  put.mockResolvedValue({ id: "x" });
});

const valor = (etiqueta: string) => Number((screen.getByLabelText(etiqueta) as HTMLInputElement).value);
const poner = (etiqueta: string, v: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: v } });
const guardado = (metodo: typeof post, ruta: string) => metodo.mock.calls.filter(([r]) => r === ruta).map(([, c]) => c as { lineas: Record<string, unknown>[] }).pop();

const suelta = (c: Partial<LineaConIva> = {}): LineaConIva => ({ productoId: "p1", descripcion: "Agua 1L", cantidad: 1, precioUnitario: 100, descuento: 0, codigoIva: "IVA21", ...c });

describe("El precio de una línea", () => {
  it("el que no se ha tocado sigue a su tarifa; el puesto a mano se queda y sabe cuál le toca", () => {
    const [suya, aMano, igual] = conPrecios([linea(), linea({ precioUnitario: 15, aMano: true }), linea({ precioUnitario: 11.4, aMano: true })], [{ productoId: "p1", cantidad: 1 }], [precio()]);
    expect(suya).toMatchObject({ precioUnitario: 12, descuento: 5, aMano: false });
    expect(aMano).toMatchObject({ precioUnitario: 15, descuento: 0, aMano: true, tarifa: { precioSinDescuento: 12 } });
    expect(igual.aMano).toBe(false); // 11,40 es 12 menos el 5 %
  });

  it("donde la tarifa no deja cambiarlo solo se queda el que ya tenía el documento", () => {
    const fija = precio({ permiteCambiar: false });
    const pedir = (l: LineaEnAlbaran) => conPrecios([l], [{ productoId: "p1", cantidad: 1 }], [fija])[0];
    expect(pedir(linea({ precioUnitario: 15, aMano: true }))).toMatchObject({ precioUnitario: 12, aMano: false });
    const guardada = linea({ precioUnitario: 9, aMano: true, acordado: { precio: 9, descuento: 0 } });
    expect(pedir(guardada)).toMatchObject({ precioUnitario: 9, aMano: true });
    expect(pedir({ ...guardada, precioUnitario: 8 })).toMatchObject({ precioUnitario: 12 });
  });

  it("no pone el precio de una cantidad que ya ha cambiado", () => {
    expect(conPrecios([linea({ cantidad: 7 })], [{ productoId: "p1", cantidad: 1 }], [precio()])[0].precioUnitario).toBe(20);
  });

  it("al guardar, el suyo lo pone el servidor y el puesto a mano va tal cual", () => {
    expect(cuerpoLineaAlbaran(linea())).toMatchObject({ productoId: "p1", precioUnitario: null, porcentajeDescuento: null });
    expect(cuerpoLineaAlbaran(linea({ aMano: true, precioUnitario: 0 }))).toMatchObject({ precioUnitario: 0, porcentajeDescuento: 0 });
    expect(cuerpoLineaAlbaran(linea({ productoId: "", precioUnitario: 3 }))).toMatchObject({ productoId: null, precioUnitario: 3 });
  });

  it("el recargo de equivalencia solo grava los bienes con IVA", () => {
    const impuestos = [{ codigo: "IVA21", nombre: "IVA", porcentaje: 21, recargoEquivalencia: 5.2 }];
    const lineas = [suelta(), suelta({ productoId: "s1" }), suelta({ productoId: "", descripcion: "Libre" })];
    expect(totalesLineas(lineas, impuestos, null, [...PRODUCTOS, { ...PRODUCTOS[0], id: "s1", tipo: "Servicio" }]).rec).toBe(10.4);
    expect(totalesLineas(lineas, impuestos).rec).toBe(0);
    // Ni los que su ficha dice que no lo llevan.
    expect(totalesLineas([suelta()], impuestos, null, [{ ...PRODUCTOS[0], sinRecargo: true }]).rec).toBe(0);
  });
});

describe("Los precios del cliente en los documentos", () => {
  const elegir = async (campo: string, nombre: RegExp) => {
    fireEvent.change(await screen.findByLabelText(campo), { target: { value: "a" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: nombre }));
  };
  async function nuevaFactura() {
    render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: "/facturas/:id?", element: <Facturas /> }], { initialEntries: ["/facturas/nuevo?cliente=c1"] })} /></ProveedorToast>);
    await elegir("Añadir un artículo", /Agua 1L/);
    await screen.findByLabelText("Precio de Agua 1L");
  }

  it("cambian con el cliente y la cantidad, y dicen de dónde salen", async () => {
    await nuevaFactura();
    expect(await screen.findByText("Tarifa Mayorista")).toBeInTheDocument();
    expect([valor("Precio de Agua 1L"), valor("Descuento de Agua 1L")]).toEqual([12, 5]);

    poner("Cantidad de Agua 1L", "10");
    expect(await screen.findByText("Tarifa Mayorista, desde 10")).toBeInTheDocument();
    expect(valor("Precio de Agua 1L")).toBe(10);

    poner("Precio de Agua 1L", "9.75");
    expect(await screen.findByText(/^Tarifa Mayorista, desde 10: 10,00\s€ −5 %$/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Cambiar" }));
    await elegir("Cliente", /Minorista SL/);
    expect(await screen.findByText(/^Tarifa Minorista: 18,00\s€$/)).toBeInTheDocument();
    expect(valor("Precio de Agua 1L")).toBe(9.75);
    fireEvent.click(screen.getByRole("button", { name: "Poner su precio" }));
    expect([valor("Precio de Agua 1L"), valor("Descuento de Agua 1L")]).toEqual([18, 0]);

    fireEvent.click(screen.getByRole("button", { name: "Emitir factura" }));
    await waitFor(() => expect(guardado(post, "/facturas")?.lineas[0]).toMatchObject({ productoId: "p1", cantidad: 10, precioUnitario: null, porcentajeDescuento: null }));
  });

  it("si la tarifa no lo deja cambiar, el precio y el descuento salen bloqueados", async () => {
    tarifa = () => precio({ permiteCambiar: false });
    await nuevaFactura();
    await waitFor(() => expect(screen.getByLabelText("Precio de Agua 1L")).toBeDisabled());
    expect(screen.getByLabelText("Descuento de Agua 1L")).toBeDisabled();
    expect(screen.getByLabelText("Cantidad de Agua 1L")).toBeEnabled();
  });
});
