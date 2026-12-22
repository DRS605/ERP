import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import type { PrecioResuelto } from "../lib/tarifas";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { conPrecios } from "../lib/preciosVenta";
import { cuerpoLinea, lineaGuardada, totalesLineas, type LineaVenta } from "../components/EditorLineasVenta";
import { Facturas } from "./Facturas";
import { FacturasRecurrentes } from "./FacturasRecurrentes";
import { PedidosVenta } from "./PedidosVenta";
import { Presupuestos } from "./Presupuestos";

const precio = (c: Partial<PrecioResuelto> = {}): PrecioResuelto => ({
  productoId: "p1", precio: 11.4, precioSinDescuento: 12, descuentoPorcentaje: 5, precioConIva: 13.794, origen: "Tarifa", tarifaId: "t1", tarifaNombre: "Mayorista", ambito: "Articulo",
  cantidadDesde: 0, hasta: null, permiteCambiar: true, faltaCambio: null, sobre: null, ...c,
});
const PRODUCTOS = [{ id: "p1", nombre: "Agua 1L", referencia: "A1", precioUnitario: 20, codigoIva: "IVA21" }];
const linea = (c: Partial<LineaVenta> = {}): LineaVenta => ({ productoId: "p1", descripcion: "Agua 1L", cantidad: 1, precioUnitario: 20, descuento: 0, codigoIva: "IVA21", ...c });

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
  };
  get.mockImplementation((ruta: string) => Promise.resolve(datos[ruta] ?? []));
  post.mockImplementation((ruta: string, cuerpo: Peticion) => Promise.resolve(ruta === "/precios-venta" ? cuerpo.lineas.map((l) => tarifa(cuerpo, l.cantidad)) : { id: "x" }));
  put.mockResolvedValue({ id: "x" });
});

const montar = (C: () => React.JSX.Element) => render(<ProveedorToast><C /></ProveedorToast>);
const valor = (etiqueta: string) => Number((screen.getByLabelText(etiqueta) as HTMLInputElement).value);
const poner = (etiqueta: string, v: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: v } });
const guardado = (metodo: typeof post, ruta: string) => metodo.mock.calls.filter(([r]) => r === ruta).map(([, c]) => c as { lineas: Record<string, unknown>[] }).pop();
async function nuevo(C: () => React.JSX.Element, boton: string, cliente = "c1") {
  montar(C);
  fireEvent.click(await screen.findByRole("button", { name: boton }));
  await screen.findByRole("option", { name: /Agua 1L/ });
  await screen.findByRole("option", { name: "Mayorista SL" });
  poner("Cliente", cliente);
  poner("Artículo de la línea 1", "p1");
}

describe("El precio de una línea", () => {
  it("el que no se ha tocado sigue a su tarifa; el puesto a mano se queda y sabe cuál le toca", () => {
    const [suya, aMano, igual] = conPrecios([linea(), linea({ precioUnitario: 15, aMano: true }), linea({ precioUnitario: 11.4, aMano: true })], [{ productoId: "p1", cantidad: 1 }], [precio()]);
    expect(suya).toMatchObject({ precioUnitario: 12, descuento: 5, aMano: false });
    expect(aMano).toMatchObject({ precioUnitario: 15, descuento: 0, aMano: true, tarifa: { precioSinDescuento: 12 } });
    expect(igual.aMano).toBe(false); // 11,40 es 12 menos el 5 %
  });

  it("donde la tarifa no deja cambiarlo solo se queda el que ya tenía el documento", () => {
    const fija = precio({ permiteCambiar: false });
    const pedir = (l: LineaVenta) => conPrecios([l], [{ productoId: "p1", cantidad: 1 }], [fija])[0];
    expect(pedir(linea({ precioUnitario: 15, aMano: true }))).toMatchObject({ precioUnitario: 12, aMano: false });
    const guardada = lineaGuardada({ productoId: "p1", descripcion: "Agua", cantidad: 1, precioUnitario: 9, porcentajeDescuento: 0, codigoIva: "IVA21" });
    expect(pedir(guardada)).toMatchObject({ precioUnitario: 9, aMano: true });
    expect(pedir({ ...guardada, precioUnitario: 8 })).toMatchObject({ precioUnitario: 12 });
  });

  it("no pone el precio de una cantidad que ya ha cambiado", () => {
    expect(conPrecios([linea({ cantidad: 7 })], [{ productoId: "p1", cantidad: 1 }], [precio()])[0].precioUnitario).toBe(20);
  });

  it("al guardar, el suyo lo pone el servidor y el puesto a mano va tal cual", () => {
    expect(cuerpoLinea(linea())).toMatchObject({ productoId: "p1", precioUnitario: null, porcentajeDescuento: null });
    expect(cuerpoLinea(linea({ aMano: true, precioUnitario: 0 }))).toMatchObject({ precioUnitario: 0, porcentajeDescuento: 0 });
    expect(cuerpoLinea(linea({ productoId: "", precioUnitario: 3 }))).toMatchObject({ productoId: null, precioUnitario: 3 });
  });

  it("el recargo de equivalencia solo grava los bienes con IVA", () => {
    const impuestos = [{ codigo: "IVA21", nombre: "IVA", porcentaje: 21, recargoEquivalencia: 5.2 }];
    const lineas = [linea({ precioUnitario: 100 }), linea({ productoId: "s1", precioUnitario: 100 }), linea({ productoId: "", descripcion: "Libre", precioUnitario: 100 })];
    expect(totalesLineas(lineas, impuestos, null, [...PRODUCTOS, { ...PRODUCTOS[0], id: "s1", tipo: "Servicio" }]).rec).toBe(10.4);
    expect(totalesLineas(lineas, impuestos).rec).toBe(0);
  });
});

describe("Los precios del cliente en los documentos", () => {
  it.each([
    ["presupuesto", Presupuestos, "+ Nuevo presupuesto", "Crear presupuesto", "/presupuestos"],
    ["pedido", PedidosVenta, "+ Nuevo pedido", "Crear pedido", "/pedidos-venta"],
    ["factura", Facturas, "+ Nueva factura", "Emitir factura", "/facturas"],
  ] as const)("%s: cambian con el cliente y la cantidad, y dicen de dónde salen", async (_, Pantalla, boton, crear, ruta) => {
    await nuevo(Pantalla, boton);
    expect(await screen.findByText("Tarifa Mayorista")).toBeInTheDocument();
    expect([valor("Precio de la línea 1"), valor("Descuento de la línea 1")]).toEqual([12, 5]);

    poner("Cantidad de la línea 1", "10");
    expect(await screen.findByText("Tarifa Mayorista, desde 10")).toBeInTheDocument();
    expect(valor("Precio de la línea 1")).toBe(10);

    poner("Precio de la línea 1", "9.75");
    expect(await screen.findByText(/^Tarifa Mayorista, desde 10: 10,00\s€ −5 %$/)).toBeInTheDocument();
    poner("Cliente", "c2");
    expect(await screen.findByText(/^Tarifa Minorista: 18,00\s€$/)).toBeInTheDocument();
    expect(valor("Precio de la línea 1")).toBe(9.75);
    fireEvent.click(screen.getByRole("button", { name: "Poner su precio" }));
    expect([valor("Precio de la línea 1"), valor("Descuento de la línea 1")]).toEqual([18, 0]);

    fireEvent.click(screen.getByRole("button", { name: crear }));
    await waitFor(() => expect(guardado(post, ruta)?.lineas[0]).toMatchObject({ productoId: "p1", cantidad: 10, precioUnitario: null, porcentajeDescuento: null }));
  });

  it("si la tarifa no lo deja cambiar, el precio y el descuento salen bloqueados", async () => {
    tarifa = () => precio({ permiteCambiar: false });
    await nuevo(PedidosVenta, "+ Nuevo pedido");
    await waitFor(() => expect(screen.getByLabelText("Precio de la línea 1")).toBeDisabled());
    expect(screen.getByLabelText("Descuento de la línea 1")).toBeDisabled();
    expect(screen.getByLabelText("Cantidad de la línea 1")).toBeEnabled();
  });

  it("la factura de un cliente en recargo de equivalencia lo suma al total", async () => {
    await nuevo(Facturas, "+ Nueva factura", "c2");
    await screen.findByText("Tarifa Minorista");
    expect(screen.getByText("Recargo de equivalencia").nextSibling).toHaveTextContent("0,94 €");
    expect(screen.getByText("Total", { selector: ".linea-venta ~ div span" }).nextSibling).toHaveTextContent("22,72 €");
  });

  it("un presupuesto se puede cambiar: conserva el precio que se ofreció", async () => {
    const p = {
      id: "q1", numeroCompleto: "PR2026/000001", clienteId: "c1", clienteNombre: "Mayorista SL", fecha: "2026-12-01", validez: "2026-12-16", estado: "Borrador", baseImponible: 9, cuotaIva: 1.89, total: 10.89,
      facturaId: null, lineas: [{ productoId: "p1", descripcion: "Agua 1L", cantidad: 1, precioUnitario: 10, porcentajeDescuento: 10, codigoIva: "IVA21", porcentajeIva: 21, base: 9 }],
    };
    datos["/presupuestos"] = [p];
    datos["/presupuestos/q1"] = p;
    montar(Presupuestos);
    fireEvent.click(await screen.findByText("PR2026/000001"));
    expect(await screen.findByRole("columnheader", { name: "Dto." })).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Cambiar" }));

    const ficha = await screen.findByRole("dialog", { name: "Presupuesto PR2026/000001" });
    expect(await within(ficha).findByText(/^Tarifa Mayorista: 12,00\s€ −5 %$/)).toBeInTheDocument();
    expect([valor("Validez (días)"), valor("Precio de la línea 1")]).toEqual([15, 10]);
    expect(guardado(post, "/precios-venta")).toMatchObject({ clienteId: "c1", fecha: "2026-12-01" });
    fireEvent.click(within(ficha).getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(guardado(put, "/presupuestos/q1")).toMatchObject({ clienteId: "c1", diasValidez: 15, lineas: [{ precioUnitario: 10, porcentajeDescuento: 10 }] }));
  });
});

describe("Facturación periódica", () => {
  it("una línea va a precio fijo o según la tarifa de cada emisión", async () => {
    await nuevo(FacturasRecurrentes, "Nueva factura periódica");
    await screen.findByText("Tarifa Mayorista");
    poner("Precio de la línea 1", "11");
    fireEvent.click(screen.getByLabelText("Según tarifa en cada emisión"));
    expect(valor("Precio de la línea 1")).toBe(12);
    expect(screen.getByLabelText("Precio de la línea 1")).toBeDisabled();
    fireEvent.click(screen.getByRole("button", { name: "Crear" }));
    await waitFor(() => expect(guardado(post, "/facturas-recurrentes")).toMatchObject({ clienteId: "c1", porcentajeIrpf: null, lineas: [{ productoId: "p1", segunTarifa: true, precioUnitario: null }] }));
  });

  it("se abre la que ya existe, se cambia y dice cuáles van según tarifa", async () => {
    datos["/facturas-recurrentes"] = [
      { id: "r1", nombre: "Cuota", clienteNombre: "Mayorista SL", periodicidad: "Mensual", proximaEmision: "2099-01-01", activa: true, total: 10, segunTarifa: true },
      { id: "r2", nombre: "Otra", clienteNombre: "Mayorista SL", periodicidad: "Anual", proximaEmision: "2099-01-01", activa: true, total: 10, segunTarifa: false },
    ];
    datos["/facturas-recurrentes/r1"] = {
      id: "r1", nombre: "Cuota", clienteId: "c1", periodicidad: "Mensual", proximaEmision: "2099-01-01", fechaFin: null, porcentajeIrpf: 15, facturasGeneradas: 3, ultimaEmision: "2026-12-01",
      lineas: [
        { productoId: "p1", descripcion: "Agua 1L", cantidad: 1, precioUnitario: 9, porcentajeDescuento: 0, codigoIva: "IVA21", segunTarifa: true },
        { productoId: "p1", descripcion: "Agua 1L", cantidad: 2, precioUnitario: 9, porcentajeDescuento: 0, codigoIva: "IVA21", segunTarifa: false },
      ],
    };
    montar(FacturasRecurrentes);
    const fila = (await screen.findByText("Cuota")).closest("tr")!;
    expect(within(fila).getByText("Según tarifa")).toBeInTheDocument();
    expect(within(screen.getByText("Otra").closest("tr")!).getByText("Fijos")).toBeInTheDocument();
    fireEvent.click(fila);

    expect(await screen.findByText("3 facturas emitidas; la última, el 01/12/2026.")).toBeInTheDocument();
    expect(screen.getByLabelText("Cliente")).toBeDisabled();
    // La que va según tarifa enseña el precio de la próxima emisión; la fija, el suyo.
    await waitFor(() => expect(valor("Precio de la línea 1")).toBe(12));
    expect(valor("Precio de la línea 2")).toBe(9);
    expect(guardado(post, "/precios-venta")).toMatchObject({ fecha: "2099-01-01" });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(guardado(put, "/facturas-recurrentes/r1")).toMatchObject({
      porcentajeIrpf: 15, primeraEmision: "2099-01-01", lineas: [{ segunTarifa: true, precioUnitario: null }, { segunTarifa: false, precioUnitario: 9, porcentajeDescuento: 0 }],
    }));
  });

  it("si no se puede pausar, lo dice y no lo da por hecho", async () => {
    datos["/facturas-recurrentes"] = [{ id: "r1", nombre: "Cuota", clienteNombre: "Mayorista SL", periodicidad: "Mensual", proximaEmision: "2099-01-01", activa: true, total: 10 }];
    post.mockRejectedValue(new Error("Sin permiso."));
    montar(FacturasRecurrentes);
    fireEvent.click(await screen.findByRole("button", { name: "Pausar" }));
    expect(await screen.findByText("Sin permiso.")).toBeInTheDocument();
    expect(screen.queryByText("Factura periódica pausada.")).toBeNull();
  });
});
