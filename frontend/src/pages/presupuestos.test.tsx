// V2b1 en React: el presupuesto a página completa (lista, alta y ficha), con sus versiones y lo que contesta el cliente.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ApiError } from "../lib/api";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import type { Articulo } from "../lib/articulos";
import { hoyIso, masDias } from "../lib/hoy";
import { caducaPronto, conFecha, cuerpoPresupuesto, escritoEn, faltaEnPresupuesto, filtrosDeConsulta, formularioDePresupuesto, lineasParaOtroCliente, type CabeceraPresupuesto, type LineaPresupuesto, type Presupuesto, type ResumenPresupuesto } from "../lib/presupuestos";
import type { PrecioResuelto } from "../lib/tarifas";
import { Presupuestos } from "./Presupuestos";

const NARANJA = { id: "nar", referencia: "N-1", nombre: "Naranja", precioUnitario: 3.5, codigoIva: "IVA4", controlarStock: true, seguimiento: "Lote", unidad: null } as unknown as Articulo;
const linea = (id: string, descripcion: string, mas: Partial<LineaPresupuesto> = {}): LineaPresupuesto =>
  ({ id, productoId: "nar", descripcion, cantidad: 10, cantidadServida: 0, cantidadPedida: 0, cantidadCerrada: 0, motivoCerrada: null, pendiente: 10, precioUnitario: 3, precioSinCargos: 3, porcentajeDescuento: 0, codigoIva: "IVA4", base: 30, cargos: [], ...mas });
const CABECERA: CabeceraPresupuesto = {
  referencia: "OF-77", atencionDe: "Pepa Ruiz", plazoEntrega: "10 días", comercialId: "co1", comercialNombre: "Lucía", almacenId: null, almacenNombre: null, direccionEnvio: "Muelle 3", incoterm: null, transportistaId: null,
  transportistaNombre: null, portes: "NoAplica", centroCosteId: null, formaPagoId: null, formaPagoNombre: null, observaciones: "Precios de campaña", notasInternas: null,
};
const presupuesto = (mas: Partial<Presupuesto> = {}): Presupuesto => ({
  id: "q1", numeroCompleto: "P2026/000001", clienteId: "c1", clienteNombre: "Frutas Pérez", fecha: "2026-12-02", validez: "2099-01-01", estado: "Borrador", situacion: "Borrador", abierto: true, version: 1, versiones: [],
  cabecera: CABECERA, formaPagoCliente: "Giro 30 días", enviadoEn: null, enviadoA: null, rechazadoEn: null, motivoRechazo: null, total: 31.2, facturaId: null, conPendiente: true, lineas: [linea("l1", "Naranja")], cargos: [],
  totales: { base: 30, iva: 1.2, recargo: 0, total: 31.2, desglose: [{ codigoIva: "IVA4", porcentaje: 4, base: 30, cuota: 1.2, porcentajeRecargo: 0, recargo: 0 }] }, carga: { kilos: 150, bultos: 10, pales: null, sinPeso: 0 }, ...mas,
});
const enviado = (mas: Partial<Presupuesto> = {}) => presupuesto({ estado: "Enviado", situacion: "Enviado", enviadoEn: "2026-12-02T09:30:00Z", enviadoA: "compras@perez.es", ...mas });
const aceptado = (mas: Partial<Presupuesto> = {}) => presupuesto({ estado: "Aceptado", situacion: "EnPedido", abierto: false, conPendiente: false, ...mas });
const resumen = (n: number, mas: Partial<ResumenPresupuesto> = {}): ResumenPresupuesto => ({
  id: `q${n}`, numeroCompleto: `P2026/00000${n}`, fecha: "2026-12-02", validez: "2099-01-01", clienteId: "c1", clienteNombre: `Cliente ${n}`, situacion: "Borrador", abierto: true, version: 1, referencia: null, atencionDe: null,
  comercialNombre: null, formaPagoNombre: null, lineas: 1, base: 100, total: 121, enviadoEn: null, motivoRechazo: null, acaboEn: null, ...mas,
});
const precio = (mas: Partial<PrecioResuelto> = {}): PrecioResuelto => ({
  productoId: "nar", precio: 3.5, precioSinDescuento: 3.5, descuentoPorcentaje: 0, precioConIva: 3.64, origen: "Tarifa", tarifaId: "t1", tarifaNombre: "Mayorista", ambito: "Articulo", cantidadDesde: 0, hasta: null, permiteCambiar: true, faltaCambio: null, sobre: null, ...mas,
});
const PARA = {
  propuesta: { comercialId: "co1", transportistaId: null, incoterm: "CPT", portes: "Pagados", observaciones: "Llamar antes", formaPago: { id: "fp1", nombre: "Giro 30 días" }, proximoReparto: null }, diasValidez: 15,
  abiertos: [resumen(4, { referencia: "OF-60", situacion: "Enviado" })],
};

let datos: Record<string, unknown>;
const BASE = (): Record<string, unknown> => ({
  "/presupuestos/lista": { presupuestos: [resumen(1)], hayMas: false }, "/presupuestos/q1": presupuesto(), "/presupuestos/q9": presupuesto({ id: "q9", numeroCompleto: "P2026/000009" }), "/presupuestos/nuevo": PARA,
  "/presupuestos/q1/destinatarios": [{ email: "compras@perez.es", nombre: "Pepa", origen: "Ficha", recomendado: true }], "/presupuestos/q9/destinatarios": [],
  "/clientes/buscar": { elementos: [{ id: "c1", sujetoId: "s1", codigo: "C-1", nombre: "Frutas Pérez" }, { id: "c2", codigo: "C-2", nombre: "Quizá SL", esPotencial: true, regimenIva: "Intracomunitario" }] },
  "/clientes/c1": { id: "c1", sujetoId: "s1", codigo: "C-1", nombre: "Frutas Pérez" }, "/clientes/c2": { id: "c2", codigo: "C-2", nombre: "Quizá SL", esPotencial: true },
  "/sujetos/s1/contactos": [{ id: "k1", nombre: "Pepa Ruiz" }], "/sujetos/s1/direcciones": [{ id: "d1", uso: "Envio", calle: "Muelle 3", codigoPostal: "46024", poblacion: "Valencia", provincia: null, pais: "ES", predeterminada: true }],
  "/inventario/almacenes": [{ id: "a1", codigo: "C", nombre: "Central", activo: true, sirveVentas: true }, { id: "a2", codigo: "T", nombre: "Tienda", activo: true, sirveVentas: true }],
  "/comerciales": [{ id: "co1", nombre: "Lucía" }, { id: "co2", nombre: "Marcos" }], "/formas-pago": [{ id: "fp1", nombre: "Giro 30 días", activo: true }, { id: "fp2", nombre: "Contado", activo: true }],
  "/tipos-iva": [{ codigo: "IVA4", nombre: "IVA 4%", porcentaje: 4, activo: true, clase: "Ordinario" }, { codigo: "INTRA", nombre: "Entrega intracomunitaria exenta", porcentaje: 0, clase: "Intracomunitario", activo: true, repercute: false }],
  "/impuestos": [{ codigo: "IVA21", nombre: "IVA 21%", porcentaje: 21 }, { codigo: "IVA4", nombre: "IVA 4%", porcentaje: 4 }],
  "/productos/buscar": { elementos: [NARANJA] }, "/productos/nar": NARANJA,
});
function montar(ruta = "/presupuestos", mas: Record<string, unknown> = {}) {
  datos = { ...BASE(), ...mas };
  const router = createMemoryRouter([{ path: "/presupuestos/:id?", element: <Presupuestos /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  permisos.sin = "";
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string) => Promise.resolve(r === "/precios-venta" || r === "/ventas/cargos/calcular" ? [] : presupuesto({ id: "q9", numeroCompleto: "P2026/000009" })));
  put.mockImplementation(() => Promise.resolve(presupuesto()));
  del.mockResolvedValue(undefined);
});
const boton = (nombre: string | RegExp) => screen.getByRole("button", { name: nombre });
const pulsar = (nombre: string | RegExp) => fireEvent.click(boton(nombre));
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const mandado = (metodo: typeof post, ruta: string) => metodo.mock.calls.filter((c) => c[0] === ruta).pop()?.[1];
const liso = (t: string | null) => (t ?? "").replace(/\u00a0/g, " ");
const ficha = async () => (await screen.findByRole("heading", { name: /^Presupuesto P2/ })).closest<HTMLElement>(".ficha-pagina")!;
const acciones = async () => within(await ficha()).getAllByRole("button").map((b) => b.textContent);
async function elegir(cliente: RegExp) {
  escribir("Cliente", "a");
  fireEvent.mouseDown(await screen.findByRole("option", { name: cliente }));
  await screen.findByLabelText("Vale hasta");
}
async function anadirNaranja() {
  escribir("Añadir un artículo", "nar");
  fireEvent.mouseDown(await screen.findByRole("option", { name: /Naranja/ }));
  return screen.findByRole("table", { name: "Lo que se ofrece" });
}

describe("La lista de presupuestos", () => {
  it("dice en qué está cada uno, en qué ha acabado y cuáles van a caducar", async () => {
    montar("/presupuestos", {
      "/presupuestos/lista": { hayMas: true, presupuestos: [
        resumen(1, { situacion: "Enviado", validez: masDias(hoyIso(), 3), referencia: "OF-77", atencionDe: "Pepa" }), resumen(2, { situacion: "EnPedido", abierto: false, acaboEn: "Pedido PV2026/000004" }),
        resumen(3, { situacion: "Rechazado", abierto: false, motivoRechazo: "Caro" }),
      ] },
    });
    const fila = async (n: string) => (await screen.findByText(n)).closest("tr")!;
    for (const t of ["Enviado", "Caduca en 3 días", "OF-77", "Pepa"]) expect(await fila("P2026/000001")).toHaveTextContent(t);
    expect(await fila("P2026/000002")).toHaveTextContent("En pedidoPedido PV2026/000004");
    expect(await fila("P2026/000003")).toHaveTextContent("RechazadoCaro");
    expect(liso(screen.getByRole("table").textContent)).toContain("363,00 €");
    expect(screen.getByText(/Hay más presupuestos de los que caben/)).toBeInTheDocument();
  });

  it("los filtros los aplica el servidor, y llegan también por la dirección", async () => {
    montar("/presupuestos?situacion=Caducados");
    await screen.findByText("P2026/000001");
    expect(get).toHaveBeenCalledWith("/presupuestos/lista?situacion=Caducados");
    escribir("Caducan hasta", "2026-12-31");
    await waitFor(() => expect(get).toHaveBeenLastCalledWith(expect.stringContaining("caducaHasta=2026-12-31")));
    expect(filtrosDeConsulta(new URLSearchParams("situacion=Inventada")).situacion).toBe("");
  });

  it("quien no vende la mira, sin hacer presupuestos", async () => {
    permisos.sin = "factura.emitir";
    montar();
    await screen.findByText("P2026/000001");
    expect(screen.queryByRole("button", { name: "+ Nuevo presupuesto" })).toBeNull();
  });
});

describe("Presupuesto nuevo", () => {
  it("con el cliente llega lo suyo, los días que vale y lo que tiene sin contestar; se guarda y se le manda", async () => {
    const router = montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nuevo presupuesto" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/presupuestos/nuevo"));
    pulsar("Guardar");
    expect(await screen.findByText("Elige para quién es el presupuesto.")).toBeInTheDocument();
    await elegir(/Frutas Pérez/);
    await waitFor(() => expect(screen.getByLabelText("Comercial")).toHaveValue("co1"));
    expect(screen.getByLabelText("Vale hasta")).toHaveValue(masDias(hoyIso(), 15));
    expect(screen.getByText("15 días")).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "La del cliente · Giro 30 días" })).toBeInTheDocument();
    expect(liso(screen.getByText(/Ya tiene un presupuesto sin contestar/).textContent)).toContain("P2026/000004 (OF-60) del 02/12/2026: 100,00 €, enviado");

    // Al cambiar la fecha vale los mismos días.
    escribir("Fecha", "2027-02-01");
    expect(screen.getByLabelText("Vale hasta")).toHaveValue("2027-02-16");
    pulsar("Guardar");
    expect(await screen.findByText("Añade lo que se ofrece.")).toBeInTheDocument();
    escribir("A la atención de", "Pepa Ruiz");
    escribir("Plazo de entrega", "10 días desde el pedido");
    escribir("Su referencia", "OF-61");
    const tabla = await anadirNaranja();
    escribir("Cantidad de Naranja", "12");
    // Lo que haya hoy en el almacén no dice nada de lo que se ofrece.
    expect(get.mock.calls.some(([r]) => String(r).startsWith("/inventario/disponibilidad"))).toBe(false);
    expect(within(tabla).queryByRole("columnheader", { name: "Lote" })).toBeNull();
    pulsar("Guardar y enviar");
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos")).toMatchObject({
      clienteId: "c1", fecha: "2027-02-01", validez: "2027-02-16", lineas: [{ productoId: "nar", cantidad: 12, precioUnitario: null }],
      cabecera: { referencia: "OF-61", atencionDe: "Pepa Ruiz", plazoEntrega: "10 días desde el pedido", comercialId: "co1", transportistaId: null, incoterm: "CPT", portes: "Pagados", observaciones: "Llamar antes", formaPagoId: null },
    });
    expect(mandado(post, "/presupuestos").cabecera.direccionEnvio).toContain("Muelle 3");
    await waitFor(() => expect(router.state.location.pathname).toBe("/presupuestos/q9"));
    expect(await screen.findByRole("dialog", { name: "Enviar el presupuesto P2026/000009" })).toBeInTheDocument();
  });

  it("a un cliente potencial sí se le hace, con el IVA de su régimen", async () => {
    montar("/presupuestos/nuevo", { "/presupuestos/nuevo": { ...PARA, abiertos: [] } });
    await screen.findByLabelText("Cliente");
    await elegir(/Quizá SL/);
    await anadirNaranja();
    pulsar("Guardar");
    await waitFor(() => expect(mandado(post, "/presupuestos")).toMatchObject({ clienteId: "c2", lineas: [{ productoId: "nar", codigoIva: "INTRA" }] }));
    expect(await screen.findByText("Presupuesto P2026/000009 guardado.")).toBeInTheDocument();
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("avisa del impuesto del plástico que añadirá la factura, y no deja tocar el precio de una tarifa fija", async () => {
    post.mockImplementation((r: string, d: { lineas?: unknown[] }) => Promise.resolve(r === "/precios-venta" ? d.lineas!.map(() => precio({ kgPlastico: 0.5, permiteCambiar: false })) : []));
    montar("/presupuestos/nuevo?cliente=c1");
    await screen.findByLabelText("Vale hasta");
    await anadirNaranja();
    escribir("Cantidad de Naranja", "10");
    await waitFor(() => expect(screen.getAllByRole("note").map((n) => liso(n.textContent))).toContain("En la factura se añaden 2,25 € del impuesto de los envases de plástico, por 5 kg."));
    expect(screen.getByLabelText("Precio de Naranja")).toBeDisabled();
    expect(screen.getByLabelText("Descuento de Naranja")).toBeDisabled();
    expect(liso(document.querySelector(".totales-documento")!.textContent)).toContain("Total36,40 €"); // Sin él.
  });

  it("se copia otro con los precios de hoy y sus cargos; para otro cliente, con lo suyo", async () => {
    const PORTES = { id: "k", concepto: "Portes", valor: 30, codigoIva: "IVA21", calculo: "Importe", esAbono: false, destino: "Aparte", reparto: "PorImporte", base: "Neto", porDefecto: false, cantidad: 1, importe: 30 } as const;
    montar("/presupuestos/nuevo?copia=q1", { "/presupuestos/q1": enviado({ cargos: [{ ...PORTES }], lineas: [linea("l1", "Naranja", { precioUnitario: 1 }), linea("l2", "Montaje", { productoId: null, precioUnitario: 40, precioSinCargos: 40, cantidad: 1 })] }) });
    await screen.findByRole("table", { name: "Lo que se ofrece" });
    expect(screen.getByText("Es lo mismo que el P2026/000001, con los precios de hoy.")).toBeInTheDocument();
    expect(screen.getByLabelText("A la atención de")).toHaveValue("Pepa Ruiz");
    expect(screen.getByLabelText("Su referencia")).toHaveValue("");
    expect(screen.getByDisplayValue("Portes")).toBeInTheDocument();
    pulsar("Cambiar");
    await elegir(/Quizá SL/);
    expect(screen.getByLabelText("A la atención de")).toHaveValue("");
    pulsar("Guardar");
    await waitFor(() => expect(mandado(post, "/presupuestos")).toMatchObject({
      clienteId: "c2", cargos: [{ concepto: "Portes", valor: 30 }], cabecera: { plazoEntrega: "10 días", referencia: null }, lineas: [{ productoId: "nar", precioUnitario: null }, { productoId: null, descripcion: "Montaje", precioUnitario: 40 }],
    }));
  });
});

describe("La ficha del presupuesto", () => {
  it("el borrador se cambia entero y conserva el precio que se ofreció", async () => {
    post.mockImplementation((r: string, d: { lineas?: unknown[] }) => Promise.resolve(r === "/precios-venta" ? d.lineas!.map(() => precio({ precioSinDescuento: 5, precio: 5 })) : []));
    montar("/presupuestos/q1");
    const cabecera = await ficha();
    expect(cabecera).toHaveTextContent("Borrador");
    expect(cabecera).toHaveTextContent("150 kg y 10 bultos");
    await screen.findByLabelText("Precio de Naranja");
    expect(screen.getByLabelText("Precio de Naranja")).toHaveValue(3);
    expect(liso((await screen.findByText(/^Tarifa Mayorista/)).textContent)).toContain("5,00 €");
    expect(screen.getByLabelText("Precio de Naranja")).toHaveValue(3);
    expect(mandado(post, "/precios-venta")).toMatchObject({ clienteId: "c1", fecha: "2026-12-02" });
    // Lo que tiene no lo pisa la ficha del cliente.
    expect(screen.getByLabelText("Su referencia")).toHaveValue("OF-77");
    escribir("Vale hasta", "2099-02-01");
    escribir("Forma de pago", "fp2");
    escribir("Cantidad de Naranja", "20");
    expect(cabecera).not.toHaveTextContent("150 kg"); // Lo que pesa es de lo guardado.
    fireEvent.click(screen.getByRole("tab", { name: "Envío" }));
    expect(screen.getByLabelText("Portes")).toHaveValue("NoAplica");
    pulsar("Guardar");
    await waitFor(() => expect(mandado(put, "/presupuestos/q1")).toMatchObject({
      clienteId: "c1", fecha: "2026-12-02", validez: "2099-02-01", cargos: [], lineas: [{ productoId: "nar", cantidad: 20, precioUnitario: 3 }],
      cabecera: { formaPagoId: "fp2", referencia: "OF-77", direccionEnvio: "Muelle 3", portes: "NoAplica", incoterm: null, observaciones: "Precios de campaña" },
    }));
    expect(await screen.findByText("Presupuesto guardado.")).toBeInTheDocument();
  });

  it("si se cambia de cliente, los precios y lo habitual son los del otro", async () => {
    montar("/presupuestos/q1", { "/presupuestos/nuevo": { ...PARA, propuesta: { ...PARA.propuesta, comercialId: "co2" } } });
    await screen.findByLabelText("Precio de Naranja");
    pulsar("Cambiar");
    await elegir(/Quizá SL/);
    pulsar("Guardar");
    await waitFor(() => expect(mandado(put, "/presupuestos/q1")).toMatchObject({ clienteId: "c2", lineas: [{ productoId: "nar", precioUnitario: null }], cabecera: { incoterm: "CPT", portes: "Pagados", atencionDe: null } }));
  });

  it("al mandarlo se guarda antes lo escrito; si ya lo tiene, solo se marca", async () => {
    montar("/presupuestos/q1");
    await screen.findByLabelText("Precio de Naranja");
    escribir("Plazo de entrega", "Mañana");
    pulsar("Enviar al cliente");
    let dialogo = await screen.findByRole("dialog", { name: "Enviar el presupuesto P2026/000001" });
    expect(mandado(put, "/presupuestos/q1")).toMatchObject({ cabecera: { plazoEntrega: "Mañana" } });
    await within(dialogo).findByText("compras@perez.es");
    datos["/presupuestos/q1"] = enviado();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Enviar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/presupuestos/q1/enviar", { email: "compras@perez.es" }));
    await waitFor(() => expect(boton("Aceptar")).toBeInTheDocument());
    expect(liso((await ficha()).textContent)).toMatch(/Enviado02\/12\/2026.* a compras@perez\.es/);
    expect(await acciones()).toEqual(expect.arrayContaining(["Rechazar", "Volver a borrador", "Versión nueva", "Copiar", "Enviar", "Imprimir", "Aceptar"]));
    expect(screen.queryByRole("button", { name: "Eliminar" })).toBeNull();

    post.mockResolvedValue(presupuesto());
    pulsar("Volver a borrador");
    await screen.findByText("Vuelve a ser un borrador.");
    pulsar("Enviar al cliente");
    dialogo = await screen.findByRole("dialog", { name: "Enviar el presupuesto P2026/000001" });
    post.mockResolvedValue(enviado({ enviadoA: null }));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Ya lo tiene: marcarlo como enviado" }));
    expect(await screen.findByText("Marcado como enviado.")).toBeInTheDocument();
    expect(post).toHaveBeenLastCalledWith("/presupuestos/q1/enviado", {});
  });

  it("enviado solo cambian los días que vale y las notas de casa", async () => {
    montar("/presupuestos/q1", { "/presupuestos/q1": enviado() });
    const tabla = await screen.findByRole("table", { name: "Lo que se ofrece" });
    expect(within(tabla).queryByRole("spinbutton")).toBeNull();
    put.mockResolvedValue(enviado({ validez: "2099-03-01" }));
    escribir("Vale hasta", "2099-03-01");
    fireEvent.click(screen.getByRole("tab", { name: "Notas" }));
    escribir("Notas internas", " Contesta el lunes ");
    pulsar("Guardar");
    await waitFor(() => expect(mandado(put, "/presupuestos/q1/seguimiento")).toEqual({ validez: "2099-03-01", notasInternas: "Contesta el lunes" }));
  });

  it("para ofrecer otra cosa se hace otra versión, que se abre; al borrarla vuelve la anterior", async () => {
    const v2 = presupuesto({ id: "q2", numeroCompleto: "P2026/000001 v2", version: 2, versiones: [{ id: "q2", numeroCompleto: "P2026/000001 v2", version: 2, fecha: "2026-12-05", situacion: "Borrador", total: 31.2 }, { id: "q1", numeroCompleto: "P2026/000001", version: 1, fecha: "2026-12-02", situacion: "Sustituido", total: 40 }] });
    const router = montar("/presupuestos/q1", { "/presupuestos/q1": enviado(), "/presupuestos/q2": v2 });
    post.mockImplementation((r: string) => Promise.resolve(r.endsWith("/version") ? v2 : []));
    fireEvent.click(await screen.findByRole("button", { name: "Versión nueva" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/presupuestos/q2"));
    expect(await screen.findByText("Versión 2 en borrador: cámbiala y mándasela.")).toBeInTheDocument();
    fireEvent.click(await screen.findByRole("tab", { name: "Versiones" }));
    expect(liso(screen.getByRole("table", { name: "Versiones del presupuesto" }).textContent)).toContain("1P2026/00000102/12/2026Sustituido40,00 €");
    pulsar("Eliminar");
    const dialogo = await screen.findByRole("alertdialog", { name: "Eliminar P2026/000001 v2" });
    expect(dialogo).toHaveTextContent("La versión anterior vuelve a estar como estaba.");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Eliminar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/presupuestos/q2"));
    await waitFor(() => expect(router.state.location.pathname).toBe("/presupuestos/q1"));
  });

  it("aceptado, se hace el pedido con su fecha y su número, y se abre", async () => {
    const router = montar("/presupuestos/q1", { "/presupuestos/q1": enviado({ situacion: "Caducado", validez: "2026-12-10" }) });
    expect(await screen.findByText(/^Valía hasta el 10\/12\/2026\. Dale más días/)).toBeInTheDocument();
    pulsar("Aceptar");
    const dialogo = await screen.findByRole("dialog", { name: "Aceptar P2026/000001" });
    expect(within(dialogo).getByRole("alert")).toHaveTextContent("Valía hasta el 10/12/2026");
    fireEvent.change(within(dialogo).getByLabelText("Fecha de entrega"), { target: { value: "2026-12-30" } });
    expect(within(dialogo).getByLabelText("Su número de pedido")).toHaveValue("OF-77");
    fireEvent.change(within(dialogo).getByLabelText("Su número de pedido"), { target: { value: "PO-5" } });
    post.mockResolvedValue({ id: "p9", numeroCompleto: "PV2026/000009", estado: "Confirmado" });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Hacer el pedido" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pedidos-venta/desde-presupuesto", { presupuestoId: "q1", fechaEntrega: "2026-12-30", referencia: "PO-5", confirmar: true }, undefined));
    await waitFor(() => expect(router.state.location.pathname).toBe("/pedidos-venta/p9"));
  });

  it("o se factura ya; si el riesgo lo para, quien puede lo fuerza", async () => {
    montar("/presupuestos/q1", { "/presupuestos/q1": enviado() });
    fireEvent.click(await screen.findByRole("button", { name: "Aceptar" }));
    const dialogo = await screen.findByRole("dialog", { name: "Aceptar P2026/000001" });
    fireEvent.click(within(dialogo).getByLabelText(/Facturarlo ya/));
    expect(liso(dialogo.textContent)).toContain("Se emite la factura de 31,20 €");
    post.mockRejectedValueOnce(new ApiError("El cliente supera su límite de riesgo.", 409, "riesgo.superado"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Emitir la factura" }));
    post.mockResolvedValue({ id: "f1", numeroCompleto: "F2026/000003", total: 31.2 });
    fireEvent.click(within(await screen.findByRole("alertdialog", { name: "Límite de riesgo superado" })).getByText("Vender igualmente"));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/presupuestos/q1/aceptar", {}, { "X-Forzar-Riesgo": "true" }));
    expect(liso((await screen.findByText(/^Factura F2026\/000003 emitida/)).textContent)).toBe("Factura F2026/000003 emitida: 31,20 €.");
  });

  it("o se entrega con un albarán; empezado, solo queda entregar lo que falta", async () => {
    const router = montar("/presupuestos/q1", { "/presupuestos/q1": enviado() });
    fireEvent.click(await screen.findByRole("button", { name: "Aceptar" }));
    const dialogo = await screen.findByRole("dialog", { name: "Aceptar P2026/000001" });
    fireEvent.click(within(dialogo).getByLabelText(/Entregarlo ya con un albarán/));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Preparar el albarán" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/albaranes/nuevo?presupuesto=q1"));
  });

  it("entregado en parte no se rechaza ni se convierte: se entrega o se pide lo que falta", async () => {
    const router = montar("/presupuestos/q1", { "/presupuestos/q1": aceptado({ situacion: "EntregadoParcial", conPendiente: true, lineas: [linea("l1", "Naranja", { cantidadServida: 4, pendiente: 6 })] }) });
    const tabla = await screen.findByRole("table", { name: "Lo que se ofrece" });
    expect(within(tabla).getByRole("columnheader", { name: "Entregado" })).toBeInTheDocument();
    expect(await ficha()).toHaveTextContent("Entregado en parte");
    const botones = await acciones();
    expect(botones).toContain("Entregar lo que falta");
    for (const nombre of ["Rechazar", "Aceptar", "Versión nueva", "Guardar"]) expect(botones).not.toContain(nombre);
    pulsar("Pedir lo que falta");
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/pedidos-venta/nuevo?presupuesto=q1"));
  });

  it("si solo quiere una parte, se elige en el pedido", async () => {
    const router = montar("/presupuestos/q1", { "/presupuestos/q1": enviado() });
    fireEvent.click(await screen.findByRole("button", { name: "Aceptar" }));
    const dialogo = await screen.findByRole("dialog", { name: "Aceptar P2026/000001" });
    fireEvent.click(within(dialogo).getByLabelText(/Hacer un pedido con una parte/));
    expect(within(dialogo).queryByLabelText("Fecha de entrega")).toBeNull();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Elegir qué se pide" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/pedidos-venta/nuevo?presupuesto=q1"));
    expect(post).not.toHaveBeenCalled();
  });

  it("pedido en parte dice lo que falta, y lo que ya no quiere se da por cerrado y se vuelve a abrir", async () => {
    const parcial = (mas: Partial<LineaPresupuesto> = {}, conPendiente = true) => aceptado({
      situacion: conPendiente ? "PedidoParcial" : "EnPedido", conPendiente, lineas: [linea("l1", "Naranja", { cantidadPedida: 6, pendiente: 4 }), linea("l2", "Limón", { cantidadServida: 3, pendiente: 7 }), linea("l3", "Pomelo", { cantidadPedida: 10, pendiente: 0, ...mas })],
    });
    montar("/presupuestos/q1", { "/presupuestos/q1": parcial() });
    const filas = () => within(screen.getByRole("table", { name: "Lo que se ofrece" })).getAllByRole("row").map((f) => liso(f.textContent));
    await screen.findByRole("table", { name: "Lo que se ofrece" });
    expect(await ficha()).toHaveTextContent("Pedido en parte");
    expect(filas()[0]).toContain("CantidadEn pedidosEntregadoFalta");
    expect(filas()[1]).toContain("Naranja1064");
    expect(filas()[2]).toContain("Limón1037");
    expect(await acciones()).toEqual(expect.arrayContaining(["Pedir lo que falta", "Entregar lo que falta", "Dar por cerrado"]));

    pulsar("Dar por cerrado");
    const dialogo = await screen.findByRole("dialog", { name: "Dar por cerrado P2026/000001" });
    expect(within(dialogo).getAllByRole("row").map((f) => f.textContent)).toEqual(["ArtículoAceptadoFalta", "Naranja6 de 104", "Limón3 de 107"]);
    fireEvent.click(within(dialogo).getByLabelText("Naranja"));
    fireEvent.click(within(dialogo).getByLabelText("Limón"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Dar por cerrado" }));
    expect(await within(dialogo).findByText("Elige qué ya no se espera.")).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByLabelText("Limón"));
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: " Compra en otro sitio " } });
    post.mockResolvedValue(parcial({ cantidadPedida: 8, cantidadCerrada: 2, motivoCerrada: "Compra en otro sitio" }, false));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Dar por cerrado" }));
    await waitFor(() => expect(mandado(post, "/presupuestos/q1/cerrar")).toEqual({ lineas: ["l2"], motivo: "Compra en otro sitio" }));
    expect(await screen.findByText("Ya no se esperan 2: Compra en otro sitio")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /lo que falta|Dar por cerrado/ })).toBeNull();

    post.mockResolvedValue(parcial());
    pulsar("Volver a abrir");
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/presupuestos/q1/reabrir", {}));
    expect(await screen.findByText("Lo que faltaba se puede volver a pedir.")).toBeInTheDocument();
  });

  it("quien no vende ni lo entrega ni lo acepta", async () => {
    permisos.sin = "factura.emitir";
    montar("/presupuestos/q1", { "/presupuestos/q1": aceptado({ situacion: "EntregadoParcial", conPendiente: true, lineas: [linea("l1", "Naranja", { cantidadServida: 4, pendiente: 6 })] }) });
    await screen.findByRole("table", { name: "Lo que se ofrece" });
    expect((await acciones()).filter((b) => /Entregar|Aceptar|Copiar|Guardar/.test(b ?? ""))).toEqual([]);
    expect(screen.queryByRole("button", { name: /Pedir|Dar por cerrado/ })).toBeNull();
  });

  it("rechazado dice por qué, y se puede volver a abrir", async () => {
    montar("/presupuestos/q1", { "/presupuestos/q1": enviado() });
    fireEvent.click(await screen.findByRole("button", { name: "Rechazar" }));
    const dialogo = await screen.findByRole("dialog", { name: "Rechazar P2026/000001" });
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Caro" } });
    post.mockResolvedValue(enviado({ estado: "Rechazado", situacion: "Rechazado", abierto: false, motivoRechazo: "Caro", rechazadoEn: "2026-12-04T10:00:00Z" }));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Rechazar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos/q1/rechazar")).toEqual({ motivo: "Caro" }));
    expect(await screen.findByText(/^El cliente lo rechazó el 04\/12\/2026.*: Caro$/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Aceptar" })).toBeNull();
    post.mockResolvedValue(enviado());
    pulsar("Volver a abrir");
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/presupuestos/q1/reabrir", {}));
    expect(await screen.findByRole("button", { name: "Aceptar" })).toBeInTheDocument();
  });

  it("una versión anterior lleva a la última y ya no se manda", async () => {
    montar("/presupuestos/q1", { "/presupuestos/q1": enviado({ estado: "Sustituido", situacion: "Sustituido", abierto: false, versiones: [{ id: "q3", numeroCompleto: "P2026/000001 v3", version: 3, fecha: "2026-12-07", situacion: "Enviado", total: 1 }] }) });
    expect(await screen.findByText(/^Ya no vale: hay una versión más nueva/)).toHaveTextContent("P2026/000001 v3");
    const botones = await acciones();
    for (const nombre of ["Enviar", "Aceptar", "Versión nueva", "Guardar"]) expect(botones).not.toContain(nombre);
  });

  it.each([["ya aceptado", aceptado()], ["ajeno", presupuesto()]])("el %s se lee entero, con sus impuestos, y se imprime", async (cual, p) => {
    if (cual === "ajeno") permisos.sin = "factura.emitir";
    archivo.mockRejectedValue(new Error("Sin conexión."));
    montar("/presupuestos/q1", { "/presupuestos/q1": { ...p, mencionPlastico: "En la factura se añaden 9,00 € de plástico." } });
    expect(await screen.findByRole("table", { name: "Lo que se ofrece" })).toHaveTextContent("Naranja");
    const escrito = liso((await ficha()).textContent);
    ["Su referenciaOF-77", "A la atención dePepa Ruiz", "Plazo de entrega10 días", "Vale hasta01/01/2099", "Forma de pagoGiro 30 días", "Base imponible30,00 €", "IVA 4 %1,20 €", "Total31,20 €", "9,00 € de plástico"].forEach((t) => expect(escrito).toContain(t));
    expect(screen.queryByLabelText("Su referencia")).toBeNull();
    pulsar("Imprimir");
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/presupuestos/q1/pdf"));
    expect(await screen.findByText("Sin conexión.")).toBeInTheDocument();
  });

  it("los apuntes de casa se pueden añadir aunque ya esté aceptado", async () => {
    montar("/presupuestos/q1", { "/presupuestos/q1": aceptado() });
    await screen.findByRole("table", { name: "Lo que se ofrece" });
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    fireEvent.click(screen.getByRole("tab", { name: "Notas" }));
    escribir("Notas internas", "Repetir en marzo");
    put.mockResolvedValue(aceptado());
    pulsar("Guardar");
    await waitFor(() => expect(mandado(put, "/presupuestos/q1/seguimiento")).toEqual({ validez: "2099-01-01", notasInternas: "Repetir en marzo" }));
  });

  it("si no se puede leer, dice por qué", async () => {
    montar("/presupuestos/q7");
    get.mockImplementation((r: string) => (r === "/presupuestos/q7" ? Promise.reject(new Error("No existe el presupuesto.")) : Promise.resolve(datos[r.split("?")[0]] ?? [])));
    expect(await screen.findByText("No existe el presupuesto.")).toBeInTheDocument();
  });
});

describe("Las cuentas del presupuesto", () => {
  it("avisa de los que van a caducar, solo si los tiene el cliente", () => {
    const en = (validez: string, situacion: ResumenPresupuesto["situacion"] = "Enviado") => caducaPronto({ situacion, validez }, "2026-12-30");
    expect([en("2026-12-30"), en("2026-12-31"), en("2027-01-06"), en("2027-01-07"), en("2026-12-29"), en("2026-12-30", "Borrador")]).toEqual(["Caduca hoy", "Caduca mañana", "Caduca en 7 días", "", "", ""]);
    expect(conFecha({ fecha: "2026-12-30", validez: "2026-12-31" }, "2027-01-30")).toEqual({ fecha: "2027-01-30", validez: "2027-01-31" });
    expect(conFecha({ fecha: "2026-12-30", validez: "" }, "2027-01-30").validez).toBe("");
  });

  it("dice lo que falta en las líneas, y uno de antes sin cabecera también se puede cambiar", () => {
    const f = formularioDePresupuesto(presupuesto({ cabecera: null, lineas: [linea("l1", "Naranja", { precioUnitario: 3.5, precioSinCargos: 3, porcentajeDescuento: 5 })] }));
    expect(cuerpoPresupuesto("c1", f, (l) => l.codigoIva)).toMatchObject({ cabecera: { portes: "NoAplica", comercialId: null }, lineas: [{ precioUnitario: 3, porcentajeDescuento: 5 }] });
    expect(faltaEnPresupuesto([{ ...f.lineas[0], productoId: "", descripcion: " " }])).toBe("Describe qué se ofrece en la línea 1.");
    expect(faltaEnPresupuesto([{ ...f.lineas[0], cantidad: 0 }])).toBe("Indica cuánto se ofrece de «Naranja».");
    expect(faltaEnPresupuesto([{ ...f.lineas[0], precioUnitario: null }])).toBe("Ponle precio a «Naranja».");
    expect(faltaEnPresupuesto(f.lineas)).toBeNull();
    // Que la tarifa diga lo mismo no es un cambio; otro precio, sí.
    const con = (mas: object) => escritoEn({ ...f, lineas: [{ ...f.lineas[0], ...mas }] }, (l) => l.codigoIva) === escritoEn(f, (l) => l.codigoIva);
    expect([con({ aMano: false, acordado: undefined }), con({ precioUnitario: 4 })]).toEqual([true, false]);
    // Para otro cliente vale su tarifa, salvo lo que se acaba de escribir.
    expect(lineasParaOtroCliente([f.lineas[0], { ...f.lineas[0], precioUnitario: 4 }, { ...f.lineas[0], productoId: "" }]).map((l) => l.aMano)).toEqual([false, true, true]);
  });
});
