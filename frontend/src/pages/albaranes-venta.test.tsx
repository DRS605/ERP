// V1a1 en React: los albaranes de venta con sus precios, y la factura de uno, de varios o de una parte.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { ApiError } from "../lib/api";
import { filtrosApi, filtrosDeConsulta, impedimentoFacturar, numeroDe, type AlbaranVenta, type LineaAlbaran, type ResumenAlbaran } from "../lib/albaranesVenta";
import { AlbaranesVenta } from "./AlbaranesVenta";

const linea = (id: string, descripcion: string, mas: Partial<LineaAlbaran> = {}): LineaAlbaran => ({
  id, lineaPedidoId: null, pedidoId: "p1", productoId: null, descripcion, cantidad: 10, precioUnitario: 5, porcentajeDescuento: 0, codigoIva: "IVA21", base: 50, cantidadFacturada: 0, pendienteFacturar: 10, lotes: [], ...mas,
});
const ALBARAN: AlbaranVenta = {
  id: "v1", numeroCompleto: "ALB2026/000001", estado: "PendienteFacturar", clienteId: "c1", clienteNombre: "Frutas Pérez", fecha: "2026-12-04", referencia: "PC-9", comercialId: "co1", comercialNombre: "Lucía",
  almacenId: "a1", almacenNombre: "Central", direccionEnvio: "Muelle 3", incoterm: null, transportistaId: "tr1", transportistaNombre: "Fríos del Sur", portes: "Pagados", matricula: "1234BBB", conductor: null,
  fechaSalida: null, fechaLlegada: null, centroCosteId: null, observaciones: "Llamar antes", notasInternas: null, bultos: 2, pesoKg: null, motivoCierre: null, cerradoEn: null, creadoEn: "2026-12-04T08:00:00Z",
  base: 70, basePendiente: 70, pedidos: [{ id: "p1", numero: "PV2026/000007", estado: "Servido" }], facturas: [], cartas: [], mencionPlastico: null,
  totales: { base: 70, iva: 12.5, recargo: 0, total: 82.5, desglose: [{ codigoIva: "IVA21", porcentaje: 21, base: 50, cuota: 10.5, porcentajeRecargo: 0, recargo: 0 }, { codigoIva: "IVA10", porcentaje: 10, base: 20, cuota: 2, porcentajeRecargo: 0, recargo: 0 }] },
  lineas: [linea("l1", "Zumo", { productoId: "zumo", lotes: [{ productoId: "zumo", lote: "Z-1", cantidad: 10 }] }), linea("l2", "Agua", { cantidad: 4, codigoIva: "IVA10", base: 20, pendienteFacturar: 4 })],
};
const resumen = (id: string, mas: Partial<ResumenAlbaran>): ResumenAlbaran => ({
  id, numeroCompleto: `ALB2026/00000${id.slice(1)}`, fecha: "2026-12-04", clienteId: "c1", clienteNombre: "Frutas Pérez", referencia: null, estado: "PendienteFacturar", comercialNombre: null, almacenNombre: "Central",
  transportistaNombre: null, direccionEnvio: null, lineas: 2, sinPrecio: 0, base: 70, basePendiente: 70, pedidos: [], facturas: [], ...mas,
});
const LISTA = [
  resumen("v1", { referencia: "PC-9", pedidos: ALBARAN.pedidos }), resumen("v2", { fecha: "2026-12-10", base: 30, basePendiente: 30 }), resumen("v3", { clienteId: "c2", clienteNombre: "Bar Sol" }),
  resumen("v4", { estado: "PendienteValorar", sinPrecio: 1, base: 0, basePendiente: 0 }), resumen("v5", { estado: "Facturado", basePendiente: 0, facturas: [{ id: "f1", numero: "FA2026/000001", estado: "Emitida" }] }),
  resumen("v6", { estado: "Anulado", base: 999, basePendiente: 0 }), resumen("v7", { fecha: "2026-11-28", base: 10, basePendiente: 10 }),
];
const BASE: Record<string, unknown> = {
  "/albaranes-venta": { albaranes: LISTA, hayMas: false }, "/albaranes-venta/v1": ALBARAN, "/albaranes-venta/v2": { ...ALBARAN, id: "v2", numeroCompleto: "ALB2026/000002", fecha: "2026-12-10", lineas: [linea("l3", "Papel", { cantidad: 6, base: 30, pendienteFacturar: 6 })] },
  "/albaranes-venta/v1/destinatarios": [{ email: "pedidos@perez.example", nombre: null, origen: "Ficha del cliente", recomendado: true }, { email: "ana@perez.example", nombre: "Ana", origen: "Persona de contacto", recomendado: false }],
  "/clientes/c1": { id: "c1", nombre: "Frutas Pérez", albaranValorado: true },
  "/inventario/almacenes": [{ id: "a1", codigo: "C", nombre: "Central", activo: true, esPrincipal: true }, { id: "a2", codigo: "T", nombre: "Tienda", activo: true }],
  "/comerciales": [{ id: "co1", codigo: "1", nombre: "Lucía" }], "/formas-pago": [{ id: "fp1", nombre: "Transferencia 30 días", activo: true }],
  "/series/elegibles": { porDefecto: "FA", series: [{ prefijo: "FA", nombre: "Facturas" }, { prefijo: "EX", nombre: "Exportación" }] },
  "/transportistas": [{ id: "tr1", codigo: "FRI", nombre: "Fríos del Sur", activo: true, vehiculos: [{ matricula: "1234BBB", activo: true }, { matricula: "9999ZZZ", activo: false }], conductores: [{ nombre: "Pepe", activo: true }] }],
  "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA 21%", porcentaje: 21, activo: true }, { codigo: "IVA10", nombre: "IVA 10%", porcentaje: 10, activo: true }],
};
const responder = (mas: Record<string, unknown> = {}) => get.mockImplementation((r: string) => Promise.resolve({ ...BASE, ...mas }[r.split("?")[0]] ?? []));
function montar(ruta: string) {
  const router = createMemoryRouter([{ path: "/albaranes/:id?", element: <AlbaranesVenta /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const boton = (nombre: string | RegExp) => screen.getByRole("button", { name: nombre });
const ruta = (r: string) => get.mock.calls.map((c) => String(c[0])).filter((x) => x.split("?")[0] === r).pop();

describe("Albaranes de venta", () => {
  beforeEach(() => {
    [get, post, put, del, archivo].forEach((f) => f.mockReset());
    permisos.sin = "";
    responder();
  });

  it("la lista dice de qué pedido sale cada uno, qué factura lo cobra y lo que falta; lo anulado no suma", async () => {
    const router = montar("/albaranes");
    const fila = (await screen.findByText("ALB2026/000001")).closest("tr")!;
    expect(within(fila).getByText("PC-9")).toBeInTheDocument();
    expect(within(fila).getByText("Sin facturar")).toBeInTheDocument();
    expect(within(screen.getByText("ALB2026/000004").closest("tr")!).getByText("1 línea sin precio")).toBeInTheDocument();
    const total = screen.getByText("Totales").closest("tr")!;
    expect(total).toHaveTextContent("250,00");
    expect(total).toHaveTextContent("180,00");
    // Lo facturado y lo anulado se elige para imprimirlo o enviarlo, no para facturarlo.
    fireEvent.click(screen.getByLabelText("Seleccionar ALB2026/000005"));
    fireEvent.click(screen.getByLabelText("Seleccionar ALB2026/000006"));
    const barra = screen.getByRole("toolbar");
    expect(within(barra).queryByRole("button", { name: /Facturar/ })).toBeNull();
    fireEvent.click(screen.getByLabelText("Seleccionar ALB2026/000001"));
    expect(within(barra).getByRole("button", { name: "Facturar 1 de los 3" })).toBeEnabled();
    archivo.mockResolvedValue(new Blob());
    fireEvent.click(within(barra).getByRole("button", { name: "Imprimir en un PDF" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/albaranes-venta/impresion", { ids: expect.arrayContaining([expect.any(String)]) }));
    fireEvent.click(within(fila).getByText("PV2026/000007"));
    await waitFor(() => expect(router.state.location.pathname).toBe("/pedidos-venta/p1"));
  });

  it("los filtros van a la API y a los listados, y se puede entrar con ellos puestos", async () => {
    archivo.mockResolvedValue(new Blob());
    globalThis.URL.createObjectURL = vi.fn(() => "blob:x");
    globalThis.URL.revokeObjectURL = vi.fn();
    montar("/albaranes?estado=pendientes&desde=2026-12-01");
    await screen.findByText("ALB2026/000001");
    expect(ruta("/albaranes-venta")).toBe("/albaranes-venta?desde=2026-12-01&pendientes=true");
    fireEvent.change(screen.getByRole("combobox", { name: "Almacén" }), { target: { value: "a2" } });
    fireEvent.change(screen.getByRole("combobox", { name: "Estado" }), { target: { value: "Anulado" } });
    await waitFor(() => expect(ruta("/albaranes-venta")).toContain("estado=Anulado"));
    expect(ruta("/albaranes-venta")).toContain("almacenId=a2");
    expect(ruta("/albaranes-venta")).not.toContain("pendientes");
    fireEvent.click(boton("Hoja de cálculo"));
    await waitFor(() => expect(archivo).toHaveBeenCalled());
    expect(String(archivo.mock.calls[0][0])).toMatch(/^\/albaranes-venta\/lista\.csv\?.*estado=Anulado/);
    expect(filtrosDeConsulta(new URLSearchParams("estado=loquesea")).estado).toBe("");
    expect(filtrosApi({ texto: "", estado: "Facturado", almacenId: "", desde: "", hasta: "" })).toMatchObject({ estado: "Facturado" });
  });

  it("varios albaranes del mismo cliente van en una factura, con sus fechas en orden", async () => {
    post.mockResolvedValue({ id: "f9", numeroCompleto: "FA2026/000009", total: 121 });
    montar("/albaranes");
    await screen.findByText("ALB2026/000001");
    fireEvent.click(screen.getByLabelText("Seleccionar ALB2026/000002"));
    fireEvent.click(screen.getByLabelText("Seleccionar ALB2026/000001"));
    expect(screen.getByRole("toolbar")).toHaveTextContent("2 seleccionados · 100,00");
    fireEvent.click(within(screen.getByRole("toolbar")).getByText("Facturar"));
    const tabla = await screen.findByRole("table", { name: "Albaranes incluidos" });
    expect(within(tabla).getAllByRole("row")[1]).toHaveTextContent("ALB2026/000001");
    expect(screen.queryByText(/meses distintos/)).toBeNull();
    escribir(/Fecha de la factura/, `${new Date().getFullYear()}-12-31`);
    await waitFor(() => expect(within(screen.getByLabelText("Serie")).getByText("EX · Exportación")).toBeInTheDocument());
    fireEvent.change(screen.getByLabelText("Serie"), { target: { value: "EX" } });
    fireEvent.change(screen.getByLabelText("Forma de pago"), { target: { value: "fp1" } });
    fireEvent.click(boton("Emitir factura"));
    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(post.mock.calls[0][0]).toBe("/albaranes-venta/facturar");
    expect(post.mock.calls[0][1]).toEqual({ albaranIds: ["v1", "v2"], fechaEmision: `${new Date().getFullYear()}-12-31`, formaPagoId: "fp1", serie: "EX", referencia: null, observaciones: null, lineas: null });
    expect(await screen.findByText(/Factura FA2026\/000009 emitida/)).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("toolbar")).toBeNull());
  });

  it("lo que ha vuelto sale en su línea, con su devolución, y lo demás se puede devolver", async () => {
    responder({ "/albaranes-venta/v1": { ...ALBARAN, estado: "FacturadoParcial", devoluciones: [{ id: "d1", numero: "DV2026/00001", estado: "PorAbonar" }], lineas: [{ ...ALBARAN.lineas[0], cantidadDevuelta: 3 }, ALBARAN.lineas[1]] } });
    const router = montar("/albaranes/v1");
    expect(await screen.findByRole("button", { name: "DV2026/00001" })).toBeInTheDocument();
    expect(screen.getByText(/Devuelto 3 de «Zumo»/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    fireEvent.click(boton("Devolver"));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/devoluciones/nuevo?albaran=v1"));
  });

  it("el que ha vuelto entero lo dice, y ya no hay nada que devolver", async () => {
    responder({ "/albaranes-venta/v1": { ...ALBARAN, estado: "Devuelto", lineas: ALBARAN.lineas.map((l) => ({ ...l, productoId: "x", cantidadDevuelta: l.cantidad })) } });
    montar("/albaranes/v1");
    expect(await screen.findByText(/Devuelto por completo/)).toBeInTheDocument();
    expect(screen.getByRole("columnheader", { name: "Devuelto" })).toBeInTheDocument();
    for (const n of ["Devolver", "Facturar", "Anular"]) expect(screen.queryByRole("button", { name: n })).toBeNull();
  });

  it("los elegidos van en una misma carta de porte, cada uno en su envío", async () => {
    const router = montar("/albaranes");
    await screen.findByText("ALB2026/000001");
    fireEvent.click(screen.getByLabelText("Seleccionar ALB2026/000002"));
    fireEvent.click(screen.getByLabelText("Seleccionar ALB2026/000001"));
    fireEvent.click(within(screen.getByRole("toolbar")).getByRole("button", { name: "Carta de porte" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/cartas-porte/nuevo"));
    expect(new URLSearchParams(router.state.location.search).getAll("albaran").sort()).toEqual(["v1", "v2"]);
  });

  it("al que quiere una factura por pedido se le enseñan las que saldrían y se emiten cada una por su cuenta", async () => {
    const saldria = (n: number, mas = {}) => ({ clave: `k${n}`, clienteId: "c1", clienteNombre: "Frutas Pérez", detalle: `Pedido PV/${n}`, periodoDesde: "2026-12-01", periodoHasta: "2026-12-31", periodoTerminado: true,
      albaranes: [{ id: `v${n}`, numeroCompleto: `ALB2026/00000${n}`, fecha: "2026-12-04", referencia: null, base: 50, parte: false }], factura: { total: 60.5 }, impedimento: null, codigoImpedimento: null, avisos: [], peticion: { n }, ...mas });
    let facturas = [saldria(1), saldria(2)];
    let resultado = [{ facturaId: "f1", numeroCompleto: "FA/1", total: 60.5, error: null }, { facturaId: null, numeroCompleto: null, total: null, error: "Ha cambiado un precio." }];
    responder({ "/clientes/c1": { id: "c1", nombre: "Frutas Pérez", agrupacionFactura: "PorPedido" } });
    post.mockImplementation((r: string) => Promise.resolve(r.endsWith("/propuesta") ? { fechaEmision: "2026-12-31", facturas, fuera: [], sinPreparar: 0, avisos: [] } : resultado));
    montar("/albaranes");
    await screen.findByText("ALB2026/000001");
    [1, 2].forEach((n) => fireEvent.click(screen.getByLabelText(`Seleccionar ALB2026/00000${n}`)));
    fireEvent.click(within(screen.getByRole("toolbar")).getByText("Facturar"));
    const tabla = await screen.findByRole("table", { name: "Facturas a emitir" });
    expect(screen.getByLabelText("Facturas")).toHaveValue("PorPedido");
    expect(post.mock.calls[0].slice(0, 2)).toMatchObject(["/albaranes-venta/facturacion/propuesta", { clienteId: "c1", albaranIds: ["v1", "v2"], agrupacion: "PorPedido" }]);
    expect(tabla).toHaveTextContent("Pedido PV/1");
    expect(tabla.textContent).toMatch(/2 facturas121,00/);

    // Una sale y la otra no: se dice cuál, y se vuelve a preparar solo lo que falta.
    facturas = [saldria(2)];
    fireEvent.click(boton("Emitir 2 facturas"));
    expect(await screen.findByText(/Factura FA\/1 emitida.*Pedido PV\/2: Ha cambiado un precio\./)).toBeInTheDocument();
    expect(post.mock.calls.find((c) => c[0] === "/albaranes-venta/facturacion")![1]).toEqual([{ n: 1, observaciones: null }, { n: 2, observaciones: null }]);
    await waitFor(() => expect(screen.getByRole("table", { name: "Facturas a emitir" })).not.toHaveTextContent("PV/1"));
    resultado = [{ facturaId: "f2", numeroCompleto: "FA/2", total: 60.5, error: null }];
    fireEvent.click(boton("Emitir factura"));
    expect(await screen.findByText(/2 facturas emitidas, de la FA\/1 a la FA\/2/)).toBeInTheDocument();
  });

  it("no junta clientes distintos ni líneas sin precio, y avisa si las entregas son de varios meses", async () => {
    montar("/albaranes");
    await screen.findByText("ALB2026/000001");
    const elegir = (n: number) => fireEvent.click(screen.getByLabelText(`Seleccionar ALB2026/00000${n}`));
    elegir(1);
    elegir(3);
    expect(screen.getByText("Los albaranes se facturan a clientes distintos: se necesita una factura por cliente.")).toBeInTheDocument();
    expect(within(screen.getByRole("toolbar")).getByText("Facturar")).toBeDisabled();
    elegir(3);
    elegir(4);
    expect(screen.getByText("ALB2026/000004 tiene líneas sin precio.")).toBeInTheDocument();
    elegir(4);
    elegir(7);
    fireEvent.click(within(screen.getByRole("toolbar")).getByText("Facturar"));
    expect(await screen.findByText(/Entregas de 2 meses distintos/)).toBeInTheDocument();
    expect(impedimentoFacturar([])).toBe("Selecciona los albaranes a facturar.");
  });

  it("se factura una parte de las líneas y nunca más de lo que queda", async () => {
    post.mockResolvedValue({ id: "f9", numeroCompleto: "FA2026/000009", total: 10 });
    montar("/albaranes/v1");
    fireEvent.click(await screen.findByRole("button", { name: "Facturar" }));
    fireEvent.click(await screen.findByLabelText("Facturación parcial"));
    const zumo = await screen.findByLabelText("Cantidad a facturar de Zumo del ALB2026/000001");
    fireEvent.change(zumo, { target: { value: "11" } });
    fireEvent.click(boton("Emitir factura"));
    expect(await screen.findByText("«Zumo»: 10 pendientes de facturar en ALB2026/000001.")).toBeInTheDocument();
    fireEvent.change(zumo, { target: { value: "3" } });
    fireEvent.change(screen.getByLabelText("Cantidad a facturar de Agua del ALB2026/000001"), { target: { value: "0" } });
    expect(screen.getByRole("table", { name: "Líneas a facturar" })).toHaveTextContent("15,00");
    fireEvent.click(boton("Emitir factura"));
    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(post.mock.calls[0][1]).toMatchObject({ albaranIds: ["v1"], lineas: [{ lineaAlbaranId: "l1", cantidad: 3 }] });
  });

  it("si la factura supera el riesgo del cliente, se explica y quien puede la emite igualmente", async () => {
    post.mockRejectedValueOnce(new ApiError("Supera el límite en 40,00 €.", 409, "riesgo.superado")).mockResolvedValueOnce({ id: "f9", numeroCompleto: "FA2026/000009", total: 82.5 });
    montar("/albaranes/v1");
    fireEvent.click(await screen.findByRole("button", { name: "Facturar" }));
    fireEvent.click(await screen.findByRole("button", { name: "Emitir factura" }));
    expect(await screen.findByText(/Supera el límite en 40,00 €/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /continuar/i }));
    await waitFor(() => expect(post).toHaveBeenCalledTimes(2));
    expect(post.mock.calls[1][2]).toBeTruthy();
  });

  it("la ficha enseña lotes, precios y totales; al cambiar un precio se guarda entero y factura con lo escrito", async () => {
    put.mockImplementation((_r: string, c: { lineas: { id: string; precioUnitario: number }[] }) => Promise.resolve({ ...ALBARAN, lineas: ALBARAN.lineas.map((l) => ({ ...l, precioUnitario: c.lineas.find((p) => p.id === l.id)!.precioUnitario })) }));
    montar("/albaranes/v1");
    const tabla = await screen.findByRole("table", { name: "Líneas" });
    expect(tabla).toHaveTextContent("Origen Z-1");
    await waitFor(() => expect(document.querySelector(".totales-documento")).toHaveTextContent("82,50"));
    escribir("Precio de Zumo", "4.5");
    escribir("Descuento de Zumo", "10");
    expect(tabla).toHaveTextContent("40,50");
    // 60,50 de base, 8,51 al 21 % y 2,00 al 10 %.
    expect(document.querySelector(".totales-documento")).toHaveTextContent("71,01");
    escribir("Referencia", "");
    fireEvent.click(boton("Facturar"));
    await waitFor(() => expect(put).toHaveBeenCalled());
    expect(put.mock.calls[0][0]).toBe("/albaranes-venta/v1");
    expect(put.mock.calls[0][1]).toMatchObject({
      referencia: null, comercialId: "co1", direccionEnvio: "Muelle 3", transportistaId: "tr1", portes: "Pagados", matricula: "1234BBB", observaciones: "Llamar antes", bultos: 2, pesoKg: null,
      fecha: "2026-12-04", almacenId: "a1",
      lineas: [{ id: "l1", cantidad: 10, precioUnitario: 4.5, porcentajeDescuento: 10, codigoIva: "IVA21", lote: null }, { id: "l2", cantidad: 4, precioUnitario: 5, porcentajeDescuento: 0, codigoIva: "IVA10" }],
    });
    expect(await screen.findByRole("button", { name: "Emitir factura" })).toBeInTheDocument();
  });

  it("lo ya facturado no se cambia, y sin precio no se factura", async () => {
    responder({ "/albaranes-venta/v1": { ...ALBARAN, estado: "PendienteValorar", facturas: [{ id: "f1", numero: "FA2026/000001", estado: "Emitida" }],
      lineas: [{ ...ALBARAN.lineas[0], cantidadFacturada: 4, pendienteFacturar: 6 }, { ...ALBARAN.lineas[1], precioUnitario: null, base: 0 }] } });
    montar("/albaranes/v1");
    expect(await screen.findByText(/1 línea sin precio: el albarán no se puede facturar/)).toBeInTheDocument();
    expect(screen.queryByLabelText("Precio de Zumo")).toBeNull();
    expect(screen.getByLabelText("Precio de Agua")).toHaveValue(null);
    // Con algo facturado no se anula: se rectifica antes.
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    fireEvent.click(boton("Facturar"));
    expect(await screen.findByText("Indica el precio de todas las líneas antes de facturar.")).toBeInTheDocument();
  });

  it("anular y cerrar sin factura piden el motivo; lo cerrado se vuelve a abrir", async () => {
    post.mockImplementation((r: string, c?: { motivo: string }) => Promise.resolve({ ...ALBARAN, estado: r.endsWith("cerrar") ? "SinFactura" : "PendienteFacturar", motivoCierre: c?.motivo ?? null, cerradoEn: r.endsWith("cerrar") ? "2026-12-23T10:00:00Z" : null }));
    montar("/albaranes/v1");
    fireEvent.click(await screen.findByRole("button", { name: "Cerrar sin factura" }));
    const dialogo = await screen.findByRole("dialog");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Cerrar sin factura" }));
    expect(await screen.findByText("Indica el motivo.")).toBeInTheDocument();
    escribir("Motivo", "Es una muestra");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Cerrar sin factura" }));
    expect(await screen.findByText(/Cerrado sin factura el .*: Es una muestra\./)).toBeInTheDocument();
    expect(post).toHaveBeenLastCalledWith("/albaranes-venta/v1/cerrar", { motivo: "Es una muestra" });
    expect(screen.queryByRole("button", { name: "Facturar" })).toBeNull();
    fireEvent.click(boton("Volver a abrir"));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/albaranes-venta/v1/reabrir", undefined));
    fireEvent.click(await screen.findByRole("button", { name: "Anular" }));
    expect(await screen.findByText(/el pedido vuelve a tenerla por servir/)).toBeInTheDocument();
  });

  it("se imprime como lo quiere el cliente y también al contrario, y se envía a los emails que se elijan", async () => {
    archivo.mockResolvedValue(new Blob());
    globalThis.URL.createObjectURL = vi.fn(() => "blob:x");
    globalThis.URL.revokeObjectURL = vi.fn();
    post.mockResolvedValue({});
    montar("/albaranes/v1");
    fireEvent.click(await screen.findByRole("button", { name: "Imprimir sin precios" }));
    await waitFor(() => expect(archivo).toHaveBeenCalled());
    expect(archivo.mock.calls[0][0]).toBe("/albaranes-venta/v1/pdf?valorado=false");
    fireEvent.click(boton("Imprimir"));
    await waitFor(() => expect(archivo).toHaveBeenCalledTimes(2));
    expect(archivo.mock.calls[1][0]).toBe("/albaranes-venta/v1/pdf?valorado=true");

    fireEvent.click(boton("Enviar"));
    const dialogo = await screen.findByRole("dialog");
    fireEvent.click(await within(dialogo).findByText("ana@perez.example"));
    fireEvent.change(within(dialogo).getByLabelText("Otros destinatarios"), { target: { value: "sinarroba" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Enviar" }));
    expect(await screen.findByText("«sinarroba» no es un email.")).toBeInTheDocument();
    fireEvent.change(within(dialogo).getByLabelText("Otros destinatarios"), { target: { value: "muelle@otro.example; pedidos@perez.example" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Enviar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/albaranes-venta/v1/enviar", { email: "pedidos@perez.example,ana@perez.example,muelle@otro.example" }));
  });

  it("en Envío se ofrece hacer su carta de porte, o se enlaza la que ya tiene", async () => {
    const router = montar("/albaranes/v1?pestana=envio");
    fireEvent.click(await screen.findByRole("tab", { name: "Envío" }));
    // Solo los vehículos en uso del transportista.
    await waitFor(() => expect(document.querySelectorAll("#av_matriculas option")).toHaveLength(1));
    fireEvent.click(boton("Crear carta de porte"));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/cartas-porte/nuevo?albaran=v1"));
  });

  it("con su carta hecha, la enlaza", async () => {
    responder({ "/albaranes-venta/v1": { ...ALBARAN, cartas: [{ id: "cp1", numeroCompleto: "2026/00005", fechaExpedicion: "2026-12-04" }] } });
    const router = montar("/albaranes/v1");
    fireEvent.click(await screen.findByRole("tab", { name: "Envío" }));
    expect(screen.queryByText("Crear carta de porte")).toBeNull();
    fireEvent.click(screen.getByText("2026/00005"));
    await waitFor(() => expect(router.state.location.pathname).toBe("/cartas-porte/cp1"));
  });

  it("quien no factura lo ve, lo imprime y lo envía, pero no lo cambia", async () => {
    permisos.sin = "factura.emitir";
    montar("/albaranes");
    await screen.findByText("ALB2026/000001");
    fireEvent.click(screen.getByLabelText("Seleccionar ALB2026/000001"));
    expect(within(screen.getByRole("toolbar")).getAllByRole("button").map((b) => b.textContent)).toEqual(["Imprimir", "Enviar por correo", "Quitar la selección"]);
    fireEvent.click(screen.getByText("ALB2026/000001"));
    expect(await screen.findByText("PV2026/000007")).toBeInTheDocument();
    for (const nombre of ["Facturar", "Anular", "Cerrar sin factura", "Guardar"]) expect(screen.queryByRole("button", { name: nombre })).toBeNull();
    expect(screen.queryByLabelText("Precio de Zumo")).toBeNull();
    // El impuesto, por su porcentaje.
    expect(screen.getByRole("table", { name: "Líneas" })).toHaveTextContent("21%");
    expect(boton("Imprimir")).toBeInTheDocument();
  });

  it("lo escrito se entiende como número o nada", () => {
    expect([numeroDe("4.5"), numeroDe(" "), numeroDe(undefined), numeroDe("0")]).toEqual([4.5, null, null, 0]);
  });
});
