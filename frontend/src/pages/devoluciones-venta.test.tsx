import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import type { DevolucionVenta, LineaDevolucion, LineaDevolvible, MotivoIncidencia, ResumenDevolucion } from "../lib/devolucionesVenta";
import { ProveedorToast } from "../lib/toast";
import { DevolucionesVenta } from "./DevolucionesVenta";
import { MotivosIncidencia } from "./MotivosIncidencia";

const motivo = (id: string, nombre: string, mas: Partial<MotivoIncidencia> = {}): MotivoIncidencia => ({
  id, codigo: id.toUpperCase(), nombre, paraDevoluciones: true, paraReclamaciones: false, destino: "Almacen", esDeEnvases: false, pideExplicacion: false, activo: true, ...mas,
});
const MOTIVOS = [
  motivo("defecto", "Defectuoso", { destino: "Revision", paraReclamaciones: true }), motivo("otro", "Otro motivo", { pideExplicacion: true }), motivo("sobra", "Se le mandó de más"),
  motivo("retraso", "Llegó tarde", { paraDevoluciones: false, paraReclamaciones: true }), motivo("viejo", "Ya no se usa", { activo: false }),
];
const devolvible = (id: string, descripcion: string, mas: Partial<LineaDevolvible> = {}): LineaDevolvible => ({
  albaranId: "al1", lineaAlbaranId: id, facturaId: null, lineaFacturaId: null, numero: "ALB-7", esTicket: false, fecha: "2026-12-04", productoId: `p-${id}`, descripcion, referenciaCliente: null, entregada: 10, devuelta: 0,
  devolvible: 10, porFacturar: 0, precioUnitario: 5, porcentajeDescuento: 0, divisa: "EUR", facturas: ["FA-3"], facturarANombre: null, ...mas,
});
const DE_FACTURA: Partial<LineaDevolvible> = { albaranId: null, lineaAlbaranId: null, facturaId: "f9", lineaFacturaId: "lf9", numero: "T-9", esTicket: true, facturas: [] };
const DEVOLVIBLE = {
  clienteId: "c1", clienteNombre: "Frutas Pérez", hayMas: false,
  lineas: [devolvible("l1", "Zumo", { porcentajeDescuento: 10, devuelta: 2, devolvible: 8 }), devolvible("l2", "Agua", { porFacturar: 10, facturas: [] }), devolvible("lf9", "Vaso", { ...DE_FACTURA, entregada: 3, devolvible: 3 })],
};
const linea = (id: string, descripcion: string, mas: Partial<LineaDevolucion> = {}): LineaDevolucion => ({
  id, albaranId: "al1", lineaAlbaranId: `l-${id}`, albaranNumero: "ALB-7", albaranFecha: "2026-12-04", facturaId: null, lineaFacturaId: null, facturaNumero: null, facturaFecha: null, productoId: `p-${id}`, descripcion,
  cantidad: 4, destino: "Revision", lote: "Z-1", precioUnitario: 5, porcentajeDescuento: 0, codigoIva: "IVA10", base: 20, cantidadDescontada: 1, cantidadAbonada: 0, porAbonar: 3, ...mas,
});
const DEVOLUCION: DevolucionVenta = {
  id: "d1", numeroCompleto: "DV2026/00001", fecha: "2026-12-10", estado: "PorAbonar", clienteId: "c1", clienteNombre: "Frutas Pérez", facturarAId: null, facturarANombre: null, fechaRecepcion: "2026-12-11", motivoId: "defecto",
  motivoNombre: "Defectuoso", esDeEnvases: false, explicacion: "Hinchado", referencia: "RMA-1", almacenId: null, almacenNombre: null, transportistaId: null, transportistaNombre: null, matricula: null, bultos: null, observaciones: null,
  notasInternas: null, motivoCierre: null, cerradaEn: null, creadaEn: "2026-12-10T09:00:00Z", divisa: "EUR", cambio: 1, base: 20, basePorAbonar: 15, lineas: [linea("a", "Zumo")],
  albaranes: [{ id: "al1", numero: "ALB-7", estado: "Facturado" }], facturas: [], abonos: [],
};
const POR_RECIBIR: DevolucionVenta = { ...DEVOLUCION, id: "d2", numeroCompleto: "DV2026/00002", estado: "PorRecibir", fechaRecepcion: null, basePorAbonar: 0, lineas: [linea("l1", "Zumo", { lineaAlbaranId: "l1", porAbonar: 0, cantidadDescontada: 0 })] };
const resumen = (id: string, mas: Partial<ResumenDevolucion>): ResumenDevolucion => ({
  id, numeroCompleto: `DV2026/0000${id.slice(1)}`, fecha: "2026-12-10", fechaRecepcion: null, clienteId: "c1", clienteNombre: "Frutas Pérez", facturarANombre: null, estado: "PorAbonar", motivoNombre: "Defectuoso", esDeEnvases: false,
  referencia: null, almacenNombre: null, transportistaNombre: null, lineas: 1, articulos: "Zumo", base: 20, basePorAbonar: 15, albaranes: DEVOLUCION.albaranes, facturas: [], abonos: [], divisa: "EUR", ...mas,
});
const LISTA = [
  resumen("d1", {}), resumen("d2", { estado: "PorRecibir", basePorAbonar: 0 }), resumen("d3", { estado: "Anulada", base: 100, basePorAbonar: 0 }),
  resumen("d4", { estado: "Abonada", basePorAbonar: 0, clienteNombre: "Bar Sol", abonos: [{ id: "r1", numero: "R2026/1", estado: "Emitida" }] }),
];
const PREVISTO = {
  sinFacturar: [],
  rectificativas: [{ facturas: ["FA-3"], prevista: { serie: "R", importes: { base: -15, iva: -1.5, recargo: 0, retencion: 0, total: -16.5 }, impuestos: [], lineas: [{ descripcion: "Zumo", cantidad: -3, base: -15 }], avisos: [] } }],
};

let devoluciones: Record<string, DevolucionVenta>;
function montar(ruta: string) {
  const router = createMemoryRouter([{ path: "/devoluciones/:id?", element: <DevolucionesVenta /> }, { path: "/motivos-incidencia", element: <MotivosIncidencia /> }, { path: "*", element: <p>Otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
beforeEach(() => {
  permisos.sin = "";
  devoluciones = { d1: DEVOLUCION, d2: POR_RECIBIR };
  for (const f of [get, post, put, del, archivo]) f.mockReset();
  archivo.mockResolvedValue(new Blob());
  del.mockResolvedValue(undefined);
  get.mockImplementation((ruta: string) => {
    if (ruta === "/motivos-incidencia") return Promise.resolve(MOTIVOS);
    if (ruta.startsWith("/devoluciones-venta/devolvible")) return Promise.resolve(DEVOLVIBLE);
    if (ruta.startsWith("/devoluciones-venta/lotes")) return Promise.resolve([{ lineaId: "l1", lotes: [{ lote: "Z-1", cantidad: 6 }, { lote: "Z-2", cantidad: 4 }] }]);
    const suya = /^\/devoluciones-venta\/(d\d)$/.exec(ruta)?.[1];
    if (suya) return Promise.resolve(devoluciones[suya]);
    if (ruta.startsWith("/devoluciones-venta")) return Promise.resolve({ devoluciones: LISTA, hayMas: false });
    if (ruta.startsWith("/clientes/buscar")) return Promise.resolve({ elementos: [{ id: "c1", codigo: "7", nombre: "Frutas Pérez" }] });
    if (ruta.startsWith("/albaranes-venta")) return Promise.resolve({ albaranes: [{ id: "al1", numeroCompleto: "ALB-7", clienteNombre: "Frutas Pérez", fecha: "2026-12-04", estado: "Facturado" }, { id: "al2", numeroCompleto: "ALB-8", clienteNombre: "Frutas Pérez", fecha: "2026-12-04", estado: "Anulado" }] });
    if (ruta.startsWith("/facturas/lista")) {
      const f = (id: string, tipo: string, situacion: string) => ({ id, numeroCompleto: id.toUpperCase(), tipo, situacion, clienteNombre: "Frutas Pérez", fechaEmision: "2026-12-05" });
      return Promise.resolve({ facturas: [f("fa3", "Ordinaria", "Pendiente"), f("t9", "Simplificada", "Cobrada"), f("fa4", "Ordinaria", "Anulada"), f("r1", "Rectificativa", "AFavor")], hayMas: false });
    }
    return Promise.resolve([]);
  });
});
const escribir = (campo: HTMLElement, value: string) => fireEvent.change(campo, { target: { value } });
const enviado = (f: typeof post, ruta: string) => f.mock.calls.find((c) => c[0] === ruta)?.[1];

describe("La lista de devoluciones", () => {
  it("enseña en qué está cada una y lo que falta por abonar, sin sumar las anuladas", async () => {
    montar("/devoluciones");
    const fila = (await screen.findByText("DV2026/00004")).closest("tr")!;
    expect(within(fila).getByText("Abonada")).toBeInTheDocument();
    expect(within(fila).getByRole("button", { name: "R2026/1" })).toBeInTheDocument();
    const totales = screen.getByText("Totales").closest("tr")!;
    expect(totales).toHaveTextContent("60,00 €");
    expect(totales).toHaveTextContent("15,00 €");
  });

  it("filtra en el servidor y descarga lo mismo que se ve", async () => {
    montar("/devoluciones?estado=PorAbonar");
    await screen.findByText("DV2026/00001");
    expect(get).toHaveBeenCalledWith("/devoluciones-venta?estado=PorAbonar");
    const motivos = screen.getByLabelText("Motivo");
    expect(within(motivos).queryByText("Llegó tarde")).toBeNull();
    escribir(motivos, "defecto");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/devoluciones-venta?motivoId=defecto&estado=PorAbonar"));
    fireEvent.click(screen.getByRole("button", { name: "PDF" }));
    expect(archivo.mock.calls[0][0]).toBe("/devoluciones-venta/lista.pdf?motivoId=defecto&estado=PorAbonar");
  });

  it("sin permiso para facturar no se pueden hacer", async () => {
    permisos.sin = "factura.emitir";
    montar("/devoluciones");
    await screen.findByText("DV2026/00001");
    expect(screen.queryByRole("button", { name: "+ Nueva devolución" })).toBeNull();
  });
});

describe("Una devolución nueva", () => {
  it("se busca por el cliente o por el documento, sin los anulados ni las rectificativas", async () => {
    const router = montar("/devoluciones/nuevo");
    fireEvent.change(await screen.findByRole("combobox", { name: /Cliente, o número/ }), { target: { value: "pérez" } });
    const lista = await screen.findByRole("listbox", { name: "Clientes y documentos encontrados" });
    await within(lista).findByText("FA3");
    expect(within(lista).getAllByRole("option").map((x) => x.textContent)).toEqual(["Cliente7Frutas Pérez", "AlbaránALB-7Frutas Pérez04/12/2026", "FacturaFA3Frutas Pérez05/12/2026", "TicketT9Frutas Pérez05/12/2026"]);
    fireEvent.mouseDown(within(lista).getByText("T9"));
    fireEvent.click(within(lista).queryByText("T9") ?? document.body);
    expect(await screen.findByRole("table", { name: "Líneas disponibles" })).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/devoluciones-venta/devolvible?facturaId=t9");
    expect(router.state.location.pathname).toBe("/devoluciones/nuevo");
  });

  it("dice cuánto vuelve de cada línea, de qué lote y adónde va, y puede partirla", async () => {
    post.mockResolvedValue({ ...DEVOLUCION });
    montar("/devoluciones/nuevo?albaran=al1");
    const tabla = await screen.findByRole("table", { name: "Líneas disponibles" });
    expect(within(tabla).getByText(/Facturado en/)).toBeInTheDocument();
    expect(within(tabla).getByText("Sin facturar: 10")).toBeInTheDocument();
    expect(within(tabla).getByText("Ticket")).toBeInTheDocument();
    escribir(screen.getByLabelText("Cantidad a devolver de Zumo"), "5");
    escribir(await screen.findByLabelText("Lote"), "Z-1");
    fireEvent.click(screen.getByRole("button", { name: /Añadir otra ubicación o lote/ }));
    expect(screen.getByText("Otra parte de Zumo")).toBeInTheDocument();
    escribir(screen.getByLabelText("Cantidad a devolver de Zumo, parte 2"), "2");
    escribir(screen.getAllByLabelText("Destino")[1], "NoVuelve");
    // Las líneas no cambian de sitio al escribir en ellas.
    expect(within(tabla).getAllByRole("spinbutton").map((x) => x.getAttribute("aria-label"))).toEqual(["Cantidad a devolver de Zumo", "Cantidad a devolver de Zumo, parte 2", "Cantidad a devolver de Agua", "Cantidad a devolver de Vaso"]);
    expect(screen.getByText(/Valor de la mercancía devuelta/)).toHaveTextContent("31,50 €");
    escribir(screen.getByLabelText(/^Motivo(?! de)/), "sobra");
    fireEvent.click(screen.getByRole("button", { name: /Recibir la devolución/ }));
    await waitFor(() => expect(post).toHaveBeenCalled());
    const cuerpo = enviado(post, "/devoluciones-venta");
    expect(cuerpo).toMatchObject({ motivoId: "sobra", recibida: true });
    expect(cuerpo.lineas).toEqual([
      { cantidad: 5, albaranId: "al1", lineaAlbaranId: "l1", facturaId: null, lineaFacturaId: null, destino: null, lote: "Z-1", motivoId: null },
      { cantidad: 2, albaranId: "al1", lineaAlbaranId: "l1", facturaId: null, lineaFacturaId: null, destino: "NoVuelve", lote: null, motivoId: null },
    ]);
    expect(await screen.findByText("Devolución DV2026/00001 registrada.")).toBeInTheDocument();
  });

  it("no deja devolver más de lo que tiene, ni sin decir por qué", async () => {
    montar("/devoluciones/nuevo?albaran=al1");
    const cuanto = await screen.findByLabelText("Cantidad a devolver de Zumo");
    const hacer = () => fireEvent.click(screen.getByRole("button", { name: /la devolución/ }));
    hacer();
    expect(await screen.findByText("Indica la cantidad a devolver de alguna línea.")).toBeInTheDocument();
    escribir(cuanto, "9");
    // Al escribir no se cambia el campo por otro: se perdería el sitio a media cifra.
    expect(screen.getByLabelText("Cantidad a devolver de Zumo")).toBe(cuanto);
    expect(screen.getByText("Solo puede devolver 8")).toBeInTheDocument();
    hacer();
    expect(await screen.findByText("La cantidad de «Zumo» del ALB-7 supera la máxima a devolver.")).toBeInTheDocument();
    escribir(cuanto, "8");
    hacer();
    expect(await screen.findByText("Indica el motivo de la devolución.")).toBeInTheDocument();
    escribir(screen.getByLabelText(/^Motivo(?! de)/), "otro");
    hacer();
    expect(await screen.findByText("El motivo exige una explicación.")).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();
  });

  it("se puede anunciar antes de que llegue", async () => {
    post.mockResolvedValue({ ...POR_RECIBIR });
    montar("/devoluciones/nuevo?factura=f9");
    escribir(await screen.findByLabelText("Cantidad a devolver de Vaso"), "1");
    escribir(screen.getByLabelText(/^Motivo(?! de)/), "sobra");
    fireEvent.click(screen.getByLabelText(/Pendiente de recibir/));
    fireEvent.click(screen.getByRole("button", { name: /Registrar como pendiente de recibir/ }));
    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(enviado(post, "/devoluciones-venta")).toMatchObject({ recibida: false, lineas: [{ cantidad: 1, albaranId: null, facturaId: "f9", lineaFacturaId: "lf9" }] });
  });
});

describe("La ficha de la devolución", () => {
  it("por abonar: enseña cómo queda cada línea, qué sale y emite la rectificativa", async () => {
    post.mockImplementation((ruta: string) => Promise.resolve(ruta.endsWith("/prever") ? PREVISTO
      : { devolucion: { ...DEVOLUCION, estado: "Abonada", basePorAbonar: 0, abonos: [{ id: "r1", numero: "R2026/1", fecha: "2026-12-12", total: -16.5, divisa: "EUR" }] }, abonos: [{ id: "r1", numero: "R2026/1" }], error: null }));
    montar("/devoluciones/d1");
    expect(await screen.findByText("1 sin facturar · 3 pendiente de abonar")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Abonar" }));
    const dialogo = await screen.findByRole("dialog", { name: "Abonar DV2026/00001" });
    await within(dialogo).findByText("FA-3");
    fireEvent.change(within(dialogo).getByLabelText(/^Descuento, /), { target: { value: "2" } });
    fireEvent.change(within(dialogo).getByLabelText("Concepto"), { target: { value: "Porte" } });
    await waitFor(() => expect(post.mock.calls.filter((c) => c[0].endsWith("/prever")).pop()?.[1]).toMatchObject({ gastos: 2 }));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Emitir la rectificativa" }));
    await screen.findByText("Emitida la rectificativa R2026/1.");
    expect(enviado(post, "/devoluciones-venta/d1/abonar")).toMatchObject({ gastos: 2, conceptoGastos: "Porte" });
    const abonos = screen.getByRole("table", { name: "Abono" });
    expect(within(abonos).getByRole("button", { name: "R2026/1" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Abonar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
  });

  it("si solo se puede abonar una parte, lo dice", async () => {
    post.mockImplementation((ruta: string) => Promise.resolve(ruta.endsWith("/prever") ? PREVISTO : { devolucion: DEVOLUCION, abonos: [{ id: "r1", numero: "R2026/1" }], error: "La factura FA-4 está en otra moneda." }));
    montar("/devoluciones/d1");
    fireEvent.click(await screen.findByRole("button", { name: "Abonar" }));
    const dialogo = await screen.findByRole("dialog", { name: "Abonar DV2026/00001" });
    await within(dialogo).findByText("FA-3");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Emitir la rectificativa" }));
    expect(await screen.findByText("Emitida R2026/1 con incidencias: La factura FA-4 está en otra moneda.")).toBeInTheDocument();
  });

  it("por recibir: se cambia entera y lo escrito se guarda antes de recibirla", async () => {
    put.mockImplementation(() => Promise.resolve({ ...POR_RECIBIR, lineas: [{ ...POR_RECIBIR.lineas[0], cantidad: 6 }] }));
    post.mockResolvedValue({ ...DEVOLUCION, id: "d2" });
    montar("/devoluciones/d2");
    const cuanto = await screen.findByLabelText("Cantidad a devolver de Zumo");
    await waitFor(() => expect(screen.getByLabelText("Cantidad a devolver de Agua")).toBeInTheDocument());
    fireEvent.change(cuanto, { target: { value: "6" } });
    fireEvent.click(screen.getByRole("button", { name: "Recibir" }));
    const dialogo = await screen.findByRole("dialog", { name: "Recibir DV2026/00002" });
    expect(enviado(put, "/devoluciones-venta/d2").lineas).toMatchObject([{ cantidad: 6, lineaAlbaranId: "l1", lote: "Z-1", destino: "Revision" }]);
    fireEvent.change(within(dialogo).getByLabelText("Recibido el"), { target: { value: "2026-12-11" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Recibir" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/devoluciones-venta/d2/recibir", { fecha: "2026-12-11" }));
  });

  it("se cierra sin abono diciendo por qué, y se anula", async () => {
    post.mockResolvedValue({ ...DEVOLUCION, estado: "SinAbono", motivoCierre: "Se le repone", basePorAbonar: 0 });
    montar("/devoluciones/d1");
    fireEvent.click(await screen.findByRole("button", { name: "Cerrar sin abono" }));
    const dialogo = await screen.findByRole("dialog");
    escribir(within(dialogo).getByRole("textbox"), "Se le repone");
    fireEvent.click(within(dialogo).getAllByRole("button").pop()!);
    await waitFor(() => expect(post).toHaveBeenCalledWith("/devoluciones-venta/d1/cerrar", { motivo: "Se le repone" }));
    expect(await screen.findByRole("button", { name: "Volver a abrir" })).toBeInTheDocument();
    expect(screen.getByText(/Se le repone/)).toBeInTheDocument();
  });

  it("de solo lectura no ofrece nada que cambie", async () => {
    permisos.sin = "factura.emitir";
    montar("/devoluciones/d1");
    await screen.findByText("1 sin facturar · 3 pendiente de abonar");
    for (const boton of ["Abonar", "Anular", "Cerrar sin abono", "Guardar"]) expect(screen.queryByRole("button", { name: new RegExp(`^${boton}`) })).toBeNull();
    expect(screen.getByRole("button", { name: "Imprimir" })).toBeInTheDocument();
  });
});

describe("Los motivos", () => {
  it("dicen para qué valen y qué se hace con lo que vuelve", async () => {
    post.mockResolvedValue({});
    montar("/motivos-incidencia");
    const fila = (await screen.findByText("Defectuoso")).closest("tr")!;
    expect(within(fila).getByText("Devoluciones, Reclamaciones")).toBeInTheDocument();
    expect(within(fila).getByText("Retener para revisión")).toBeInTheDocument();
    expect(screen.queryByText("Ya no se usa")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /Incluir los de baja/ }));
    expect(screen.getByText("Ya no se usa")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "+ Nuevo motivo" }));
    const dialogo = await screen.findByRole("dialog", { name: "Nuevo motivo" });
    escribir(within(dialogo).getByLabelText("Código"), "PALET");
    escribir(within(dialogo).getByLabelText("Nombre"), "Devuelve los palés");
    fireEvent.click(within(dialogo).getByLabelText(/Envases o embalajes, sin mercancía/));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/motivos-incidencia", { codigo: "PALET", nombre: "Devuelve los palés", paraDevoluciones: true, paraReclamaciones: false, destino: "Almacen", esDeEnvases: true, pideExplicacion: false, esFalta: false, compensacion: null, activo: true }));
  });

  it("los que solo son de reclamaciones no preguntan adónde va, y se eliminan confirmando", async () => {
    montar("/motivos-incidencia");
    fireEvent.click(await screen.findByText("Llegó tarde"));
    const dialogo = await screen.findByRole("dialog", { name: "Llegó tarde" });
    expect(within(dialogo).queryByText("Destino de la mercancía")).toBeNull();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Eliminar el motivo" }));
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/motivos-incidencia/retraso"));
  });
});
