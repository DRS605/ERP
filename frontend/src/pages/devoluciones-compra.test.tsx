import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { albaranCompra, rutasDeAlbaranesCompra } from "../lib/albaranesCompra.fixture";
import { albaranPorDevolver, devolucionCompra, lineaDevolucionCompra, lineaPorDevolver, rutasDeDevolucionesCompra } from "../lib/devolucionesCompra.fixture";
import type { AbonoDeDevolucion, DevolucionCompra } from "../lib/devolucionesCompra";
import { facturaCompra, facturaCompraAbierta, facturaCompraEnLista, lineaFacturaCompra, paraFacturaCompra } from "../lib/facturasCompra.fixture";
import { ProveedorToast } from "../lib/toast";
import { AlbaranesCompra } from "./AlbaranesCompra";
import { DevolucionesCompra } from "./DevolucionesCompra";
import { FacturasCompra } from "./FacturasCompra";

const PROVEEDOR = { id: "pr4", codigo: "4", nombre: "Cartonajes Norte SL", nifFiscal: "B12345674", regimenIva: "General", divisa: "EUR" };
const LOTES = [{ codigo: "L-1", devolvible: 6, existencias: 2, caducidad: "2027-03-01" }, { codigo: "L-2", devolvible: 4, existencias: 4, caducidad: null }];
const RECIBIDO = [
  albaranPorDevolver("ac1", "AC2026/00001", [lineaPorDevolver("l1", "Cajas", { lotes: LOTES, existencias: 6 }), lineaPorDevolver("l2", "Bandejas", { facturada: 0, precioUnitario: 2.5, descuento: 10 })], { referencia: "ALB-77" }),
  albaranPorDevolver("ac2", "AC2026/00002", [lineaPorDevolver("l3", "Film")]),
];
const PREPARADA = devolucionCompra({ id: "dp2", numeroCompleto: "DP2026/00002", estado: "Preparada", fechaSalida: null, porCompensar: 0, lineas: [lineaDevolucionCompra("b", "Cajas", { lineaAlbaranId: "l1", lotes: [{ codigo: "L-2", cantidad: 4 }] })] });
const POR_REPONER = devolucionCompra({ id: "dp3", numeroCompleto: "DP2026/00003", estado: "PorReponer", compensacion: "Reposicion" });
const DOS_ALMACENES = [{ id: "a1", codigo: "1", nombre: "Central", activo: true }, { id: "a2", codigo: "2", nombre: "Muelle", activo: true }];

let rutas: Record<string, unknown>;
function montar(ruta: string) {
  const router = createMemoryRouter([
    { path: "/devoluciones-compra/:id?", element: <DevolucionesCompra /> }, { path: "/facturas-compra/:id?", element: <FacturasCompra /> }, { path: "/albaranes-compra/:id?", element: <AlbaranesCompra /> }, { path: "*", element: <p>Otra pantalla</p> },
  ], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const donde = (router: ReturnType<typeof montar>) => router.state.location.pathname + router.state.location.search;
const boton = (nombre: string | RegExp) => screen.findByRole("button", { name: nombre });

beforeEach(() => {
  permisos.sin = "";
  rutas = {
    ...rutasDeDevolucionesCompra(devolucionCompra(), PREPARADA, POR_REPONER), "/compras/devoluciones/por-devolver": RECIBIDO, "/proveedores/pr4": PROVEEDOR, "/inventario/almacenes": DOS_ALMACENES,
    "/compras/facturas/nueva": paraFacturaCompra(),
  };
  for (const f of [get, post, put, del, archivo]) f.mockReset();
  archivo.mockResolvedValue(new Blob());
  get.mockImplementation((ruta: string) => Promise.resolve(rutas[ruta.split("?")[0]] ?? []));
  post.mockImplementation((ruta: string) => Promise.resolve(ruta === "/compras/devoluciones" ? PREPARADA : devolucionCompra()));
});

describe("Devoluciones a proveedores", () => {
  it("la lista dice qué falta por compensar y une en una rectificativa las del mismo proveedor", async () => {
    const router = montar("/devoluciones-compra?estado=Pendientes");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/devoluciones?pendientes=true"));
    const fila = (await screen.findByText("DP2026/00001")).closest("tr")!;
    expect(within(fila).getByText("Pendiente de abono")).toBeTruthy();
    expect(within(fila).getByText("Mercancía defectuosa")).toBeTruthy();
    expect(within(fila).getByRole("button", { name: "AC2026/00001" })).toBeTruthy();

    fireEvent.click(screen.getByRole("checkbox", { name: "Seleccionar DP2026/00001" }));
    fireEvent.click(screen.getByRole("checkbox", { name: "Seleccionar DP2026/00002" }));
    const barra = screen.getByRole("toolbar", { name: "Con las devoluciones seleccionadas" });
    expect(within(barra).queryByRole("button", { name: /Registrar abono/ })).toBeNull();
    fireEvent.click(screen.getByRole("checkbox", { name: "Seleccionar DP2026/00002" }));
    fireEvent.click(within(barra).getByRole("button", { name: "Registrar abono" }));
    expect(donde(router)).toBe("/facturas-compra/nuevo?devoluciones=dp1");
  });

  it("una nueva reparte entre los lotes, empezando por los que están en el almacén, y sale al registrarla", async () => {
    montar("/devoluciones-compra/nuevo?albaranes=ac1,ac2");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/devoluciones/por-devolver?albaran=ac1&albaran=ac2"));
    fireEvent.change(await screen.findByLabelText("Cantidad a devolver de Cajas"), { target: { value: "7" } });
    expect((screen.getByLabelText("Cantidad del lote L-1") as HTMLInputElement).value).toBe("3");
    expect((screen.getByLabelText("Cantidad del lote L-2") as HTMLInputElement).value).toBe("4");
    fireEvent.change(screen.getByLabelText("Cantidad del lote L-1"), { target: { value: "1" } });
    expect((screen.getByLabelText("Cantidad a devolver de Cajas") as HTMLInputElement).value).toBe("5");
    fireEvent.click(await boton("Devolver todo el albarán AC2026/00002"));
    expect(screen.getByText(/Valor de la mercancía devuelta/).textContent).toContain("75,00");

    fireEvent.click(await boton("Registrar devolución"));
    expect((await screen.findByText("Indica la causa de la devolución.")).closest("[role=alert]")).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Causa"), { target: { value: "Calidad" } });
    fireEvent.change(screen.getAllByLabelText("Causa de la línea")[1], { target: { value: "Exceso" } });
    fireEvent.change(screen.getByLabelText("Almacén de salida"), { target: { value: "a2" } });
    fireEvent.click(screen.getByRole("radio", { name: /Con salida del almacén/ }));
    fireEvent.click(await boton("Registrar con salida"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/devoluciones", expect.objectContaining({ causa: "Calidad", compensacion: "Abono", almacenId: "a2", proveedorId: "pr4", enviar: true })));
    const { lineas } = post.mock.calls[0][1] as { lineas: object[] };
    expect(lineas).toHaveLength(2);
    expect(lineas[0]).toMatchObject({ lineaAlbaranId: "l1", cantidad: 5, lotes: [{ codigo: "L-1", cantidad: 1 }, { codigo: "L-2", cantidad: 4 }] });
    expect(lineas[1]).toMatchObject({ lineaAlbaranId: "l3", cantidad: 10, causa: "Exceso" });
  });

  it("no deja devolver más de lo recibido", async () => {
    montar("/devoluciones-compra/nuevo?factura=f1");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/devoluciones/por-devolver?facturaId=f1"));
    fireEvent.change(screen.getByLabelText("Causa"), { target: { value: "Exceso" } });
    fireEvent.change(await screen.findByLabelText("Cantidad a devolver de Film"), { target: { value: "12" } });
    fireEvent.click(await boton("Registrar devolución"));
    expect(await screen.findByText("De «Film» se pueden devolver 10.")).toBeTruthy();
    expect(post).not.toHaveBeenCalled();
    fireEvent.click(await boton("Ver todos los albaranes del proveedor"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/devoluciones/por-devolver?proveedorId=pr4"));
  });

  it("la que no ha salido se cambia entera y registra su salida", async () => {
    montar("/devoluciones-compra/dp2");
    const cantidad = await screen.findByLabelText("Cantidad a devolver de Cajas");
    await screen.findByText("Bandejas");
    expect((cantidad as HTMLInputElement).value).toBe("4");
    put.mockResolvedValue(PREPARADA);
    fireEvent.change(screen.getByLabelText("Cantidad a devolver de Cajas"), { target: { value: "5" } });
    fireEvent.click(await boton("Registrar salida"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/compras/devoluciones/dp2", expect.objectContaining({ lineas: [expect.objectContaining({ lineaAlbaranId: "l1", cantidad: 5 })] })));
    const dialogo = await screen.findByRole("dialog");
    fireEvent.change(within(dialogo).getByLabelText("Fecha de salida"), { target: { value: "2026-12-13" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar salida" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/devoluciones/dp2/salida", { fecha: "2026-12-13" }));
    expect(await screen.findByRole("heading", { name: "Devolución DP2026/00001" })).toBeTruthy();
  });

  it("la que ha salido se abona, se cierra, cambia a reposición o se vincula a una rectificativa ya registrada", async () => {
    rutas["/compras/facturas"] = { facturas: [facturaCompraEnLista(facturaCompra({ id: "r1", numeroCompleto: "FC2026/00009", numeroFacturaProveedor: "AB-1", total: -24.2 }), { rectificativa: true })], hayMas: false };
    const router = montar("/devoluciones-compra/dp1");
    expect(await screen.findByRole("table", { name: "Mercancía devuelta" })).toBeTruthy();
    expect(screen.queryByLabelText("Cantidad a devolver de Cajas")).toBeNull();

    fireEvent.click(await boton("Cambiar a reposición"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/devoluciones/dp1/compensacion", { compensacion: "Reposicion" }));
    fireEvent.click(await boton("Cerrar sin compensar"));
    const cierre = await screen.findByRole("dialog");
    fireEvent.change(within(cierre).getByLabelText("Motivo"), { target: { value: "Sin valor" } });
    fireEvent.click(within(cierre).getByRole("button", { name: "Cerrar sin compensar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/devoluciones/dp1/cerrar", { motivo: "Sin valor" }));

    fireEvent.click(await boton("Vincular una rectificativa registrada"));
    const vincular = await screen.findByRole("dialog");
    fireEvent.click(await within(vincular).findByRole("radio", { name: "Rectificativa FC2026/00009" }));
    fireEvent.click(within(vincular).getByRole("button", { name: "Vincular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/devoluciones/dp1/abonos", { facturaId: "r1" }));
    expect(get.mock.calls.some(([r]) => /^\/compras\/facturas\?.*rectificativas=true/.test(r as string))).toBe(true);
    fireEvent.click(await boton("Registrar abono"));
    await waitFor(() => expect(donde(router)).toBe("/facturas-compra/nuevo?devoluciones=dp1"));
  });

  it("lo que repone el proveedor entra con su albarán y sus lotes", async () => {
    rutas["/productos/p-a"] = { id: "p-a", referencia: "CAJ", nombre: "Cajas", unidad: "ud", seguimiento: "Lote" };
    montar("/devoluciones-compra/dp3");
    fireEvent.click(await boton("Recibir reposición"));
    const dialogo = await screen.findByRole("dialog");
    fireEvent.change(within(dialogo).getByLabelText("Nº de albarán del proveedor"), { target: { value: "REP-9" } });
    fireEvent.change(within(dialogo).getByLabelText("Recibir Cajas"), { target: { value: "5" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar albarán" }));
    expect(await within(dialogo).findByText("De «Cajas» quedan 4 por reponer.")).toBeTruthy();
    fireEvent.change(within(dialogo).getByLabelText("Recibir Cajas"), { target: { value: "3" } });
    fireEvent.change(await within(dialogo).findByLabelText("Lote de Cajas"), { target: { value: "L-9" } });
    post.mockResolvedValue(albaranCompra({ numeroCompleto: "AC2026/00009" }));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar albarán" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/devoluciones/dp3/reposicion", expect.objectContaining({ referencia: "REP-9", lineas: [expect.objectContaining({ lineaId: "a", cantidad: 3, lotes: [expect.objectContaining({ codigo: "L-9" })] })] })));
    expect(await screen.findByText("Albarán AC2026/00009 registrado.")).toBeTruthy();
  });

  it("una anulada solo se consulta, y sin permiso no se cambia ninguna", async () => {
    rutas["/compras/devoluciones/dp4"] = devolucionCompra({ id: "dp4", numeroCompleto: "DP2026/00004", estado: "Anulada", motivoCierre: "Duplicada", cerradaEn: "2026-12-13T10:00:00Z" } as Partial<DevolucionCompra>);
    montar("/devoluciones-compra/dp4");
    expect((await screen.findByRole("note")).textContent).toMatch(/^Anulada el .*: Duplicada\.$/);
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
  });
});

describe("El abono de una devolución", () => {
  const abono: AbonoDeDevolucion = {
    devolucionId: "dp1", numeroCompleto: "DP2026/00001", proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", divisa: "EUR", causa: "DevolucionMercancia",
    lineas: [{ lineaDevolucionId: "a", facturaId: "f1", lineaFacturaId: "lf1", productoId: null, referenciaProveedor: null, descripcion: "Cajas", cantidad: 4, unidad: null, precioUnitario: 12.1, descuento: 0, descuento2: 0, codigoIva: "IVA21" }],
  };

  it("empieza la rectificativa con lo devuelto en negativo y su factura", async () => {
    Object.assign(rutas, { "/compras/devoluciones/dp1/abono": abono, "/compras/facturas/f1": facturaCompraAbierta(facturaCompra({ lineas: [lineaFacturaCompra("lf1", "Cajas")] })), "/compras/facturas/f9": facturaCompraAbierta(facturaCompra({ id: "f9" })) });
    montar("/facturas-compra/nuevo?devoluciones=dp1");
    expect((await screen.findByLabelText("Cantidad de Cajas") as HTMLInputElement).value).toBe("-4");
    expect(screen.getByRole("button", { name: "DP2026/00001" })).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Nº de factura del proveedor"), { target: { value: "AB-9" } });
    post.mockResolvedValue(facturaCompra({ id: "f9" }));
    fireEvent.click(await boton("Registrar factura"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/facturas", expect.objectContaining({
      proveedorId: "pr4", rectifica: expect.objectContaining({ metodo: "Diferencias", causa: "DevolucionMercancia", facturas: [{ facturaId: "f1" }] }),
      lineas: [expect.objectContaining({ cantidad: -4, precioUnitario: 12.1, rectificaLineaId: "lf1", lineaDevolucionId: "a" })],
    })));
  });

  it("si no se sabe en qué factura se cobró, queda por indicar cuál rectifica", async () => {
    Object.assign(rutas, { "/compras/devoluciones/dp1/abono": { ...abono, lineas: [{ ...abono.lineas[0], facturaId: null, lineaFacturaId: null }] } });
    montar("/facturas-compra/nuevo?devoluciones=dp1");
    expect((await screen.findByLabelText("Cantidad de Cajas") as HTMLInputElement).value).toBe("-4");
    fireEvent.click(await boton("Registrar factura"));
    expect(await screen.findByText("Indica el número y la fecha de la factura rectificada.")).toBeTruthy();
  });
});

describe("Lo devuelto en su albarán", () => {
  it("la ficha dice qué devoluciones tiene y empieza otra", async () => {
    const suyo = albaranCompra({ estado: "FacturadoParcial", devoluciones: [{ id: "dp1", numeroCompleto: "DP2026/00001", estado: "PorAbonar" }] });
    suyo.lineas = [{ ...suyo.lineas[0], productoId: "p1", cantidadDevuelta: 4 }];
    Object.assign(rutas, rutasDeAlbaranesCompra(suyo));
    const router = montar("/albaranes-compra/ac1");
    expect(await screen.findByRole("button", { name: "DP2026/00001" })).toBeTruthy();
    expect(screen.getByText(/^Devuelto: 4/)).toBeTruthy();
    fireEvent.click(await boton("Devolver"));
    await waitFor(() => expect(donde(router)).toBe("/devoluciones-compra/nuevo?albaranes=ac1"));
  });
});
