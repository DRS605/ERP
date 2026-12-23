// V1a2 en React: el albarán que se escribe o que recupera líneas de pedidos y presupuestos, los lotes elegidos y las líneas que se cambian después.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo: vi.fn() } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { ApiError } from "../lib/api";
import type { AlbaranVenta, LineaAlbaran } from "../lib/albaranesVenta";
import { conLeida, conRecuperadas, cuerpoLineaAlbaran, existenciasPara, faltaEnLineas, lineaDeArticulo, lineaLibre, lineaRecuperada, lotesParaServir, partida, quedaPorEntregar, yaSalido, type DocumentoRecuperable, type LineaRecuperable } from "../lib/lineasAlbaran";
import type { Articulo } from "../lib/articulos";
import type { DisponibilidadArticulo, Hueco } from "../lib/movimientosStock";
import { AlbaranesVenta } from "./AlbaranesVenta";
import { nombreEstadoPedido, PedidosVenta } from "./PedidosVenta";
import { Presupuestos } from "./Presupuestos";

const porServir = (id: string, productoId: string, descripcion: string, mas: Partial<LineaRecuperable> = {}): LineaRecuperable =>
  ({ id, productoId, descripcion, cantidad: 10, cantidadServida: 0, pendienteServir: 10, precioUnitario: 3, porcentajeDescuento: 0, codigoIva: "IVA4", referenciaCliente: null, esKit: false, ...mas });
const documento = (id: string, tipo: "Pedido" | "Presupuesto", numeroCompleto: string, lineas: LineaRecuperable[], mas: Partial<DocumentoRecuperable> = {}): DocumentoRecuperable =>
  ({ id, tipo, numeroCompleto, fecha: "2026-12-01", validez: null, total: 30, comercialId: null, almacenId: null, direccionEnvio: null, incoterm: null, transportistaId: null, portes: "NoAplica", centroCosteId: null, observaciones: null, lineas, ...mas });
const PARA = {
  propuesta: { comercialId: "co1", transportistaId: "tr1", incoterm: "CPT", portes: "Debidos", observaciones: "Llamar antes" },
  documentos: [
    documento("p1", "Pedido", "PV2026/000001", [porServir("lp1", "nar", "Naranja", { cantidadServida: 4, pendienteServir: 6 }), porServir("lp2", "lim", "Limón", { porcentajeDescuento: 10 })], { comercialId: "co2", direccionEnvio: "Nave 7", portes: "Pagados" }),
    documento("p2", "Pedido", "PV2026/000002", [porServir("lp3", "nar", "Naranja", { precioUnitario: 2.8, pendienteServir: 5, cantidad: 5 })]),
    documento("q1", "Presupuesto", "PRE2026/000003", [porServir("lq1", "lim", "Limón", { pendienteServir: 2, cantidad: 2 })], { validez: "2020-01-31" }),
  ],
};
const hueco = (lote: string | null, cantidad: number, mas: Partial<Hueco> = {}): Hueco => ({ ubicacionId: null, ubicacion: null, lote, caducidad: null, entrada: null, cantidad, estado: "Servible", ...mas }) as Hueco;
const hay = (huecos: Hueco[], almacenId = "a1"): DisponibilidadArticulo =>
  ({ fisicoTotal: 0, reservadoTotal: 0, disponibleTotal: 0, porAlmacen: [{ almacenId, almacenNombre: "Central", fisico: 0, reservado: 0, disponible: 0, noServible: 0, huecos }] });
const NARANJA = { id: "nar", referencia: "N-1", nombre: "Naranja", precioUnitario: 3.5, codigoIva: "IVA4", controlarStock: true, seguimiento: "Lote", unidad: null } as unknown as Articulo;
const LIMON = { ...NARANJA, id: "lim", referencia: "L-1", nombre: "Limón", seguimiento: "Ninguno" } as Articulo;
const lineaGuardada = (id: string, productoId: string | null, descripcion: string, mas: Partial<LineaAlbaran> = {}): LineaAlbaran =>
  ({ id, lineaPedidoId: null, pedidoId: null, productoId, descripcion, cantidad: 6, precioUnitario: 3, porcentajeDescuento: 0, codigoIva: "IVA4", base: 18, cantidadFacturada: 0, pendienteFacturar: 6, lotes: [], ...mas });
const HECHO = {
  id: "v9", numeroCompleto: "ALB2026/000009", estado: "PendienteFacturar", clienteId: "c1", clienteNombre: "Frutas Pérez", fecha: "2026-12-04", referencia: null, comercialId: null, comercialNombre: null, almacenId: "a1",
  almacenNombre: "Central", direccionEnvio: null, incoterm: null, transportistaId: null, transportistaNombre: null, portes: "NoAplica", matricula: null, conductor: null, fechaSalida: null, fechaLlegada: null,
  centroCosteId: null, observaciones: null, notasInternas: null, bultos: null, pesoKg: null, motivoCierre: null, cerradoEn: null, creadoEn: "2026-12-04T08:00:00Z", base: 18, basePendiente: 18,
  pedidos: [{ id: "p1", numero: "PV2026/000001", estado: "Parcial" }], presupuestos: [], facturas: [], cartas: [], totales: null, mencionPlastico: null,
  lineas: [lineaGuardada("l1", "nar", "Naranja", { pedidoId: "p1", lineaPedidoId: "lp1", lotes: [{ productoId: "nar", lote: "N-22", cantidad: 6 }] })],
} as unknown as AlbaranVenta;

const BASE: Record<string, unknown> = {
  "/albaranes-venta": { albaranes: [], hayMas: false }, "/albaranes-venta/nuevo": PARA, "/albaranes-venta/v9": HECHO,
  "/clientes/buscar": { elementos: [{ id: "c1", sujetoId: "s1", codigo: "C-1", nombre: "Frutas Pérez" }, { id: "c2", codigo: "C-2", nombre: "Quizá SL", esPotencial: true }] },
  "/clientes/c1": { id: "c1", sujetoId: "s1", codigo: "C-1", nombre: "Frutas Pérez" }, "/pedidos-venta/p1": { clienteId: "c1" }, "/pedidos-venta/p0": { clienteId: "c1" },
  "/sujetos/s1/direcciones": [
    { id: "d1", uso: "Envio", calle: "Calle Mayor 1", codigoPostal: "46001", poblacion: "Valencia", provincia: null, pais: "ES", predeterminada: false },
    { id: "d2", uso: "Envio", calle: "Muelle 3", codigoPostal: "46024", poblacion: "Valencia", provincia: null, pais: "ES", predeterminada: true },
    { id: "d3", uso: "Facturacion", calle: "Apartado 9", codigoPostal: "46001", poblacion: "Valencia", provincia: null, pais: "ES", predeterminada: true },
  ],
  "/inventario/almacenes": [{ id: "a1", codigo: "C", nombre: "Central", activo: true, sirveVentas: true }, { id: "a2", codigo: "T", nombre: "Tienda", activo: true, sirveVentas: true }, { id: "a3", codigo: "Q", nombre: "Cuarentena", activo: true, sirveVentas: false }],
  "/comerciales": [{ id: "co1", nombre: "Lucía" }, { id: "co2", nombre: "Marcos" }], "/transportistas": [{ id: "tr1", nombre: "Fríos del Sur", activo: true }],
  "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA 21%", porcentaje: 21, activo: true }, { codigo: "IVA4", nombre: "IVA 4%", porcentaje: 4, activo: true }],
  "/productos/buscar": { elementos: [NARANJA] }, "/productos/nar": NARANJA, "/productos/lim": LIMON,
  "/inventario/disponibilidad/nar": hay([hueco("N-22", 4, { caducidad: "2027-01-03" }), hueco("N-30", 20, { caducidad: "2027-02-01" })]), "/inventario/disponibilidad/lim": hay([hueco(null, 50)]),
};
const responder = (mas: Record<string, unknown> = {}) => get.mockImplementation((r: string) => Promise.resolve({ ...BASE, ...mas }[r.split("?")[0]] ?? []));
function montar(ruta: string) {
  const router = createMemoryRouter([{ path: "/albaranes/:id?", element: <AlbaranesVenta /> }, { path: "/pedidos-venta/:id?", element: <PedidosVenta /> }, { path: "/presupuestos/:id?", element: <Presupuestos /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const boton = (nombre: string | RegExp) => screen.getByRole("button", { name: nombre });
const pulsar = (nombre: string | RegExp) => fireEvent.click(boton(nombre));
const tabla = () => screen.findByRole("table", { name: "Lo que se entrega" });
const enviado = () => post.mock.calls.filter((c) => c[0] === "/albaranes-venta").pop()![1];

describe("Albarán de venta nuevo", () => {
  beforeEach(() => {
    [get, post, put].forEach((f) => f.mockReset());
    permisos.sin = "";
    responder();
    post.mockImplementation((r: string) => Promise.resolve(r === "/albaranes-venta" ? HECHO : []));
  });

  it("avisa si se mezclan pedidos de quien quiere un albarán por cada uno, y ofrece los que faltan a quien los quiere juntos", async () => {
    responder({ "/albaranes-venta/nuevo": { ...PARA, albaranes: "UnoPorPedido", documentos: [{ ...PARA.documentos[0], referencia: "PO-77" }, ...PARA.documentos.slice(1)] } });
    montar("/albaranes/nuevo");
    fireEvent.change(await screen.findByLabelText("Cliente"), { target: { value: "fru" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Frutas Pérez/ }));
    fireEvent.click(await screen.findByRole("button", { name: "Recuperar de sus pedidos y presupuestos (3)" }));
    const dialogo = await screen.findByRole("dialog");
    fireEvent.click(within(dialogo).getByLabelText("Elegir todo lo del pedido PV2026/000001"));
    expect(within(dialogo).getByText(/PO-77/)).toBeInTheDocument();
    expect(within(dialogo).queryByText(/quiere un albarán por pedido/)).toBeNull();
    fireEvent.click(within(dialogo).getByLabelText("Elegir todo lo del pedido PV2026/000002"));
    const aviso = "Este cliente quiere un albarán por pedido, y aquí van PV2026/000001 y PV2026/000002.";
    expect(within(dialogo).getByText(aviso)).toBeInTheDocument();
    // Es un aviso: se puede seguir.
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al albarán" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(screen.getByText(aviso)).toBeInTheDocument();
  });

  it("a quien quiere todo junto se le añade de una vez lo de sus otros pedidos", async () => {
    responder({ "/albaranes-venta/nuevo": { ...PARA, albaranes: "Juntos" } });
    montar("/albaranes/nuevo");
    fireEvent.change(await screen.findByLabelText("Cliente"), { target: { value: "fru" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Frutas Pérez/ }));
    fireEvent.click(await screen.findByRole("button", { name: "Recuperar de sus pedidos y presupuestos (3)" }));
    const dialogo = await screen.findByRole("dialog");
    fireEvent.click(within(dialogo).getByLabelText("Elegir todo lo del pedido PV2026/000001"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al albarán" }));
    expect(await screen.findByText(/quiere sus pedidos en un solo albarán, y le falta el PV2026\/000002/)).toBeInTheDocument();
    pulsar("Añadirlo");
    expect(await tabla()).toHaveTextContent("Del pedido PV2026/000002");
    expect(screen.queryByRole("button", { name: "Añadirlo" })).toBeNull();
  });

  it("se elige el cliente, llega lo que tiene por servir y se hace con lo que se escoge", async () => {
    const router = montar("/albaranes");
    fireEvent.click(await screen.findByRole("button", { name: "+ Nuevo albarán" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/albaranes/nuevo"));
    pulsar("Hacer el albarán");
    expect(await screen.findByText("Elige a quién se le entrega.")).toBeInTheDocument();
    escribir("Cliente", "fru");
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Frutas Pérez/ }));
    // Lo habitual del cliente, y su dirección de envío predeterminada.
    await waitFor(() => expect(screen.getByLabelText("Comercial")).toHaveValue("co1"));
    fireEvent.click(await screen.findByRole("button", { name: "Recuperar de sus pedidos y presupuestos (3)" }));

    const dialogo = await screen.findByRole("dialog");
    expect(within(dialogo).getByText(/Caducó el 31\/01\/2020/)).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al albarán" }));
    expect(await screen.findByText("Elige qué se entrega.")).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByLabelText("Elegir todo lo del pedido PV2026/000001"));
    fireEvent.change(within(dialogo).getAllByLabelText("Cuánto se entrega de Limón")[0], { target: { value: "11" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al albarán" }));
    expect(await screen.findByText("De «Limón» solo quedan 10 por entregar.")).toBeInTheDocument();
    fireEvent.change(within(dialogo).getAllByLabelText("Cuánto se entrega de Limón")[0], { target: { value: "8" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al albarán" }));

    // La cabecera pasa a ser la del pedido, y lo que él no dice se queda sin poner.
    await waitFor(() => expect(screen.getByLabelText("Comercial")).toHaveValue("co2"));
    expect(await tabla()).toHaveTextContent("Del pedido PV2026/000001");
    pulsar("Hacer el albarán");
    await waitFor(() => expect(router.state.location.pathname).toBe("/albaranes/v9"));
    expect(enviado()).toMatchObject({
      clienteId: "c1", almacenId: null, comercialId: "co2", transportistaId: "00000000-0000-0000-0000-000000000000", portes: "Pagados", direccionEnvio: "Nave 7", incoterm: "", observaciones: "",
      lineas: [
        { pedidoId: "p1", lineaPedidoId: "lp1", productoId: "nar", cantidad: 6, precioUnitario: 3, porcentajeDescuento: 0, lote: null }, { pedidoId: "p1", lineaPedidoId: "lp2", cantidad: 8, porcentajeDescuento: 10, presupuestoId: null },
      ],
    });
  });

  it("desde un pedido entra con todo lo que le falta; un artículo suelto lleva el precio del cliente, que lo pone el servidor", async () => {
    montar("/albaranes/nuevo?pedido=p1");
    expect(await screen.findByLabelText("Cantidad de Naranja")).toHaveValue(6);
    expect(screen.getByLabelText("Cantidad de Limón")).toHaveValue(10);
    escribir("Añadir un artículo", "nar");
    fireEvent.mouseDown(await screen.findByRole("option", { name: /N-1 Naranja/ }));
    await waitFor(() => expect(screen.getAllByLabelText("Cantidad de Naranja")).toHaveLength(2));
    pulsar("Línea sin artículo");
    pulsar("Hacer el albarán");
    expect(await screen.findByText("Describe qué se entrega en la línea 4.")).toBeInTheDocument();
    escribir("Descripción de la línea 4", "Palé prestado");
    pulsar("Hacer el albarán");
    await waitFor(() => expect(post.mock.calls.some((c) => c[0] === "/albaranes-venta")).toBe(true));
    expect(enviado().lineas.slice(2)).toMatchObject([
      { productoId: "nar", descripcion: null, cantidad: 1, precioUnitario: null, sinPrecio: false, pedidoId: null }, { productoId: null, descripcion: "Palé prestado", precioUnitario: null, sinPrecio: true },
    ]);
  });

  it("de un pedido ya servido lo dice, y a un cliente potencial no se le entrega", async () => {
    montar("/albaranes/nuevo?pedido=p0");
    expect(await screen.findByText("A ese documento no le queda nada por entregar.")).toBeInTheDocument();
    pulsar("Cambiar");
    fireEvent.change(await screen.findByLabelText("Cliente"), { target: { value: "qui" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Quizá SL/ }));
    expect(await screen.findByText(/Quizá SL es un cliente potencial/)).toBeInTheDocument();
    expect(screen.queryByLabelText("Almacén")).toBeNull();
  });

  it("se elige el lote, se parte la línea en dos y avisa de lo que no hay", async () => {
    montar("/albaranes/nuevo?pedido=p1");
    const lote = await screen.findByLabelText("Lote de Naranja");
    await waitFor(() => expect(within(lote).getAllByRole("option").map((x) => x.textContent)).toEqual(["El que toque", "N-22, caduca 03/01/2027: 4", "N-30, caduca 01/02/2027: 20"]));
    fireEvent.change(lote, { target: { value: "N-22" } });
    expect(await screen.findByText("Del lote N-22 solo hay 4.")).toBeInTheDocument();
    pulsar("Servir Naranja de otro lote más");
    expect(screen.getAllByLabelText("Cantidad de Naranja").map((x) => (x as HTMLInputElement).value)).toEqual(["4", "2"]);
    expect(screen.queryByText(/solo hay/)).toBeNull();
    fireEvent.change(screen.getAllByLabelText("Lote de Naranja")[1], { target: { value: "N-30" } });
    // De la tienda no hay: se avisa, pero se puede entregar.
    escribir("Almacén", "a2");
    expect(await screen.findByText("Del lote N-30 no queda nada.")).toBeInTheDocument();
    escribir("Almacén", "a1");
    // Solo se ofrecen los almacenes de los que se vende.
    expect(within(screen.getByLabelText("Almacén")).queryByText("Cuarentena")).toBeNull();
    pulsar("Hacer el albarán");
    await waitFor(() => expect(post.mock.calls.some((c) => c[0] === "/albaranes-venta")).toBe(true));
    expect(enviado()).toMatchObject({ almacenId: "a1", lineas: [{ lineaPedidoId: "lp1", lote: "N-22", cantidad: 4 }, { lineaPedidoId: "lp1", lote: "N-30", cantidad: 2 }, { lineaPedidoId: "lp2" }] });
  });

  it("la dirección de envío se elige entre las suyas o se escribe otra", async () => {
    montar("/albaranes/nuevo?cliente=c1");
    fireEvent.click(await screen.findByRole("tab", { name: "Envío" }));
    const cual = await screen.findByLabelText("Dirección de envío guardada");
    await waitFor(() => expect((cual as HTMLSelectElement).value).toMatch(/Muelle 3/));
    expect(within(cual).queryByText(/Apartado 9/)).toBeNull();
    expect(screen.getByLabelText("Incoterm")).toHaveValue("CPT");
    fireEvent.change(cual, { target: { value: "__otra" } });
    escribir("Dirección de envío", "Mercado, puesto 14");
    expect(cual).toHaveValue("__otra");
  });

  it("si supera el riesgo lo explica y quien puede lo entrega igualmente", async () => {
    let veces = 0;
    post.mockImplementation((r: string) => (r !== "/albaranes-venta" ? Promise.resolve([]) : ++veces === 1 ? Promise.reject(new ApiError("Supera el límite en 40,00 €.", 409, "riesgo.superado")) : Promise.resolve(HECHO)));
    const router = montar("/albaranes/nuevo?pedido=p1");
    await tabla();
    pulsar("Hacer el albarán");
    expect(await screen.findByText(/Supera el límite en 40,00 €/)).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/albaranes/nuevo");
    pulsar(/igualmente|de todos modos/i);
    await waitFor(() => expect(router.state.location.pathname).toBe("/albaranes/v9"));
    expect(post.mock.calls.filter((c) => c[0] === "/albaranes-venta")[1][2]).toBeTruthy();
  });

  it("al ya hecho se le cambian las líneas y se le añaden de sus pedidos, contando con lo que ya se llevó", async () => {
    responder({ "/albaranes-venta/nuevo": { ...PARA, documentos: [documento("p1", "Pedido", "PV2026/000001", [porServir("lp1", "nar", "Naranja", { cantidad: 10, cantidadServida: 6, pendienteServir: 4 })])] } });
    put.mockResolvedValue(HECHO);
    montar("/albaranes/v9");
    await tabla();
    escribir("Cantidad de Naranja", "5");
    pulsar("Recuperar de pedidos y presupuestos");
    const dialogo = await screen.findByRole("dialog");
    expect(within(dialogo).getByLabelText("Cuánto se entrega de Naranja")).toHaveValue(5);
    fireEvent.click(within(dialogo).getByLabelText("Elegir Naranja"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al albarán" }));
    await waitFor(() => expect(screen.getByLabelText("Cantidad de Naranja")).toHaveValue(10));
    // Sus 6 siguen contando como suyas: hay 4 en el lote y se llevó 6.
    await waitFor(() => expect(within(screen.getByLabelText("Lote de Naranja")).getByText("N-22, caduca 03/01/2027: 10")).toBeInTheDocument());
    pulsar("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalled());
    expect(put.mock.calls[0][1].lineas).toMatchObject([{ id: "l1", cantidad: 10, precioUnitario: 3, lote: null, lineaPedidoId: null }]);
  });

  it("con su carta de porte hecha solo se cambian los precios", async () => {
    responder({ "/albaranes-venta/v9": { ...HECHO, cartas: [{ id: "cp1", numeroCompleto: "2026/00005", fechaExpedicion: "2026-12-04" }] } });
    montar("/albaranes/v9");
    expect(await screen.findByText(/Va en la carta de porte 2026\/00005/)).toBeInTheDocument();
    expect(screen.queryByLabelText("Cantidad de Naranja")).toBeNull();
    expect(screen.queryByRole("button", { name: "Quitar Naranja" })).toBeNull();
    expect(screen.queryByRole("button", { name: /Recuperar/ })).toBeNull();
    expect(screen.getByLabelText("Precio de Naranja")).toBeEnabled();
    await waitFor(() => expect(screen.getByLabelText("Almacén")).toBeDisabled());
  });

  it("quien no factura no hace albaranes", async () => {
    permisos.sin = "factura.emitir";
    montar("/albaranes");
    await waitFor(() => expect(get).toHaveBeenCalled());
    expect(screen.queryByRole("button", { name: "+ Nuevo albarán" })).toBeNull();
  });
});

describe("Entregar desde el pedido y desde el presupuesto", () => {
  beforeEach(() => {
    [get, post, put].forEach((f) => f.mockReset());
    permisos.sin = "";
  });
  const lineaDe = (cantidad: number, cantidadServida: number) => ({ id: "x1", descripcion: "Naranja", cantidad, cantidadServida, pendienteServir: cantidad - cantidadServida, cantidadFacturada: 0, precioUnitario: 3, porcentajeDescuento: 0, codigoIva: "IVA4", porcentajeIva: 4, base: 30 });
  const pedido = (estado: string, servida: number) => ({ id: "p1", numeroCompleto: "13", estado, clienteId: "c1", clienteNombre: "Frutas Pérez", fecha: "2026-12-01", total: 30, facturaId: null, servidoCompleto: servida >= 10, lineas: [lineaDe(10, servida)] });
  const presupuesto = (estado: string, servida: number) => ({ id: "q1", numeroCompleto: "P2026/000003", estado, clienteId: "c1", clienteNombre: "Frutas Pérez", fecha: "2026-12-01", validez: "2027-01-31", total: 31.2, baseImponible: 30, cuotaIva: 1.2, facturaId: null, pedidoVentaId: null, lineas: [lineaDe(10, servida)] });
  const abrir = async (ruta: string, documento: object) => {
    responder({ [ruta]: documento });
    const router = montar(ruta);
    const dialogo = await screen.findByRole("dialog");
    return { router, dialogo };
  };

  it("el pedido servido en parte lo dice y deja entregar lo que falta", async () => {
    const { router, dialogo } = await abrir("/pedidos-venta/p1", pedido("Servido", 8));
    expect(within(dialogo).getByText("Servido en parte")).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Entregar lo que falta" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/albaranes/nuevo?pedido=p1"));
    expect(nombreEstadoPedido(pedido("Servido", 0))).toBe("Facturado en parte");
    expect(nombreEstadoPedido(pedido("Servido", 10))).toBe("Servido");
  });

  it.each([["Borrador", 0], ["Facturado", 0], ["Cancelado", 0], ["Servido", 10]])("del pedido %s con %i de 10 servidos no se entrega nada", async (estado, servida) => {
    const { dialogo } = await abrir("/pedidos-venta/p1", pedido(estado, servida));
    expect(within(dialogo).queryByRole("button", { name: /Entregar/ })).toBeNull();
  });

  it("el presupuesto se entrega sin hacer un pedido; empezado, solo se entrega lo que falta", async () => {
    const { router, dialogo } = await abrir("/presupuestos/q1", presupuesto("Borrador", 0));
    expect(within(dialogo).getByRole("button", { name: "Convertir en pedido" })).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Entregar" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/albaranes/nuevo?presupuesto=q1"));
  });

  it("empezado a entregar, el presupuesto ya no se convierte ni se factura entero", async () => {
    const { dialogo } = await abrir("/presupuestos/q1", presupuesto("Aceptado", 4));
    expect(within(dialogo).getByText("Entregado en parte")).toBeInTheDocument();
    expect(within(dialogo).getByRole("button", { name: "Entregar lo que falta" })).toBeInTheDocument();
    for (const nombre of ["Rechazar", "Cambiar", "Convertir en pedido", "Aceptar y facturar"]) expect(within(dialogo).queryByRole("button", { name: nombre })).toBeNull();
  });

  it("entregado del todo no queda nada que hacer, ni quien no factura lo entrega", async () => {
    permisos.sin = "factura.emitir";
    const { dialogo } = await abrir("/presupuestos/q1", presupuesto("Aceptado", 4));
    expect(within(dialogo).queryByRole("button", { name: /Entregar/ })).toBeNull();
  });
});

describe("Las líneas de un albarán", () => {
  const pedido = PARA.documentos[0];
  const [naranja] = pedido.lineas;

  it("lo recuperado suma en su línea y nunca pasa de lo que falta", () => {
    const una = lineaRecuperada(pedido, naranja, 2);
    expect(quedaPorEntregar(naranja, [una])).toBe(4);
    expect(conRecuperadas([una], [lineaRecuperada(pedido, naranja, 4)]).map((l) => l.cantidad)).toEqual([6]);
    // Con otro lote elegido o ya facturada, va en otra línea.
    expect(conRecuperadas([{ ...una, lote: "N-22" }], [lineaRecuperada(pedido, naranja, 4)])).toHaveLength(2);
    expect(conRecuperadas([{ ...una, facturada: 2 }], [lineaRecuperada(pedido, naranja, 4)])).toHaveLength(2);
    expect(quedaPorEntregar(naranja, [{ ...una, cantidad: 8 }])).toBe(0);
  });

  it("lo leído suma si es el mismo artículo y el mismo lote", () => {
    const leido = (lote: string | null) => ({ producto: NARANJA, cantidad: 3, lote, serie: null, delCliente: null }) as unknown as Parameters<typeof conLeida>[1];
    const dos = conLeida(conLeida(conLeida([], leido("N-22")), leido("N-22")), leido("N-30"));
    expect(dos.map((l) => [l.lote, l.cantidad])).toEqual([["N-22", 6], ["N-30", 3]]);
  });

  it("los lotes que se ofrecen no incluyen lo retenido, y lo caducado solo cuenta eligiéndolo", () => {
    const d = hay([hueco("A", 5), hueco("B", 7, { estado: "Caducado", caducidad: "2020-01-01" }), hueco("C", 9, { estado: "Retenido", retenido: "Bloqueado" }), hueco("A", 1.5)]);
    expect(lotesParaServir("nar", d, "").map((l) => [l.lote, l.cantidad])).toEqual([["A", 6.5], ["B", 7]]);
    expect(lotesParaServir("nar", d, "a9")).toEqual([]);
    const l = lineaDeArticulo(NARANJA, 8);
    expect(existenciasPara(l, [l], d, "")).toEqual({ hay: 6.5, piden: 8 });
    expect(existenciasPara({ ...l, lote: "B" }, [{ ...l, lote: "B" }, l], d, "")).toEqual({ hay: 7, piden: 8 });
    // Lo que este albarán ya se llevó vuelve a contar.
    expect(existenciasPara(l, [l], d, "", yaSalido([lineaGuardada("x", "nar", "Naranja", { cantidad: 3, lotes: [{ productoId: "nar", lote: "A", cantidad: 2 }] })])).hay).toBe(9.5);
  });

  it("al partir, la primera se queda con lo que hay de su lote; y lo que falta se dice", () => {
    const l = { ...lineaDeArticulo(NARANJA, 10, "A"), id: "l1" };
    const [a, b] = partida([l], l.clave, 6.5);
    expect([a.cantidad, a.id, b.cantidad, b.id, b.lote]).toEqual([6.5, "l1", 3.5, undefined, ""]);
    expect(faltaEnLineas([])).toMatch(/Añade lo que se entrega/);
    expect(faltaEnLineas([{ ...l, cantidad: 0 }])).toBe("Indica cuánto se entrega de «Naranja».");
    expect(faltaEnLineas([lineaLibre("IVA21")])).toBe("Describe qué se entrega en la línea 1.");
    expect(faltaEnLineas([l])).toBeNull();
    // El precio de la tarifa lo pone el servidor; el escrito a mano va tal cual.
    expect(cuerpoLineaAlbaran(l)).toMatchObject({ precioUnitario: null, porcentajeDescuento: null, sinPrecio: false, descripcion: null });
    expect(cuerpoLineaAlbaran({ ...l, precioUnitario: 2, descuento: 5, aMano: true })).toMatchObject({ precioUnitario: 2, porcentajeDescuento: 5, sinPrecio: false });
    expect(cuerpoLineaAlbaran({ ...l, precioUnitario: null, aMano: true })).toMatchObject({ precioUnitario: null, sinPrecio: true });
  });
});
