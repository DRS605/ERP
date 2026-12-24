// V2a en React: el pedido de venta a página completa (lista, alta y ficha).
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ApiError } from "../lib/api";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { NINGUNO } from "../lib/cabeceraVenta";
import { hoyIso } from "../lib/hoy";
import { cargoEscrito, type CargoVenta } from "../lib/cargosVenta";
import { baseDeLinea, conRecuperadas, ivaDeLinea, libresPara, lineaRecuperada, lineasPorCalcular, quedaPorEntregar, type DocumentoRecuperable, type LineaRecuperable } from "../lib/lineasAlbaran";
import type { Articulo } from "../lib/articulos";
import {
  conCargosDePresupuestos, conceptosDeLasRecuperadas, conRetraso, copiaDeCargos, copiaDeLineas, filtrosApi, filtrosDeConsulta, lineaDePedido, propuestaDePedido, situacionDe, textoCarga, type LineaPedido, type ParaPedido, type PedidoVenta, type ResumenPedido,
} from "../lib/pedidosVenta";
import { PedidosVenta } from "./PedidosVenta";

const NARANJA = { id: "nar", referencia: "N-1", nombre: "Naranja", precioUnitario: 3.5, codigoIva: "IVA4", controlarStock: true, seguimiento: "Lote", unidad: null } as unknown as Articulo;
const linea = (id: string, descripcion: string, mas: Partial<LineaPedido> = {}): LineaPedido => ({
  id, productoId: "nar", descripcion, cantidad: 10, precioUnitario: 3, porcentajeDescuento: 0, codigoIva: "IVA4", base: 30, cantidadServida: 0, cantidadFacturada: 0, cantidadSinFactura: 0, cantidadAnulada: 0,
  pendienteServir: 10, reservado: 0, conMovimiento: false, ...mas,
});
const pedido = (mas: Partial<PedidoVenta> = {}): PedidoVenta => ({
  id: "p1", estado: "Confirmado", situacion: "Confirmado", numeroCompleto: "PV2026/000001", clienteId: "c1", clienteNombre: "Frutas Pérez", fecha: "2026-12-02", fechaEntrega: "2099-12-05", referencia: "PO-77",
  facturaIds: [], comercialId: "co1", comercialNombre: "Lucía", almacenId: null, direccionEnvio: "Muelle 3", incoterm: null, transportistaId: null, portes: "NoAplica", formaPagoId: null, formaPagoCliente: "Giro 30 días",
  solicitadoPor: "Pepa", via: "Telefono", urgente: false, observaciones: null, notasInternas: null, total: 30, servidoCompleto: false, puedeCambiarse: true, conMovimiento: false, hayQueFacturar: true,
  lineas: [linea("l1", "Naranja")], cargos: [], totales: { base: 30, iva: 1.2, recargo: 0, total: 31.2, desglose: [{ codigoIva: "IVA4", porcentaje: 4, base: 30, cuota: 1.2, recargo: 0 }] } as never,
  carga: { kilos: 150, bultos: 10, pales: 0.5, sinPeso: 0 }, ...mas,
});
const servido = () => pedido({ estado: "Servido", situacion: "ServidoParcial", conMovimiento: true, lineas: [linea("l1", "Naranja", { cantidadServida: 6, pendienteServir: 4, conMovimiento: true }), linea("l2", "Limón", { productoId: "lim" })] });
const resumen = (n: number, mas: Partial<ResumenPedido> = {}): ResumenPedido => ({
  id: `p${n}`, numeroCompleto: `PV2026/00000${n}`, fecha: "2026-12-02", fechaEntrega: null, clienteId: "c1", clienteNombre: `Cliente ${n}`, referencia: null, situacion: "Confirmado", urgente: false, via: null, solicitadoPor: null,
  comercialNombre: null, almacenNombre: null, transportistaNombre: null, formaPagoNombre: null, direccionEnvio: null, lineas: 1, base: 100, porServir: 100, porFacturar: 100, ...mas,
});
const PARA = {
  propuesta: { comercialId: "co1", transportistaId: null, incoterm: "CPT", portes: "Pagados", observaciones: "Llamar antes", formaPago: { id: "fp1", nombre: "Giro 30 días" }, proximoReparto: "2099-01-07" },
  abiertos: [resumen(4, { referencia: "PO-90", fechaEntrega: "2099-01-02", situacion: "ServidoParcial" })],
};

const recuperable = (id: string, descripcion: string, mas: Partial<LineaRecuperable> = {}): LineaRecuperable =>
  ({ id, productoId: "nar", descripcion, cantidad: 10, cantidadServida: 6, pendienteServir: 4, precioUnitario: 3, porcentajeDescuento: 5, codigoIva: "IVA4", referenciaCliente: null, esKit: false, ...mas });
const cargo = (concepto: string, valor: number, mas: Partial<CargoVenta> = {}): CargoVenta =>
  ({ id: concepto, concepto, valor, codigoIva: "IVA21", porcentaje: false, esAbono: false, calculo: "Importe", destino: "Aparte", reparto: "PorImporte", base: "Neto", porDefecto: false, porcentajeIva: 21, cantidad: 1, importe: valor, ...mas }) as CargoVenta;
const oferta = (n: number, mas: Partial<DocumentoRecuperable> = {}): DocumentoRecuperable => ({
  id: `q${n}`, tipo: "Presupuesto", numeroCompleto: `P2026/00000${n}`, fecha: "2026-12-01", validez: "2099-01-01", total: 120, comercialId: "co2", almacenId: "a2", direccionEnvio: "Muelle 9", incoterm: "DAP", transportistaId: null,
  portes: "Debidos", centroCosteId: null, formaPagoId: "fp2", observaciones: null, referencia: `OF-${n}`, atencionDe: "Pepa", notasInternas: "Mirar el palé", cargos: [cargo("Montaje", 50)], lineas: [recuperable(`o${n}`, "Naranja")], ...mas,
});

let datos: Record<string, unknown>;
const BASE = (): Record<string, unknown> => ({
  "/pedidos-venta/lista": { pedidos: [resumen(1)], hayMas: false }, "/pedidos-venta/p1": pedido(), "/pedidos-venta/p9": pedido({ id: "p9", numeroCompleto: "PV2026/000009" }), "/pedidos-venta/nuevo": PARA,
  "/clientes/buscar": { elementos: [{ id: "c1", sujetoId: "s1", codigo: "C-1", nombre: "Frutas Pérez" }, { id: "c2", codigo: "C-2", nombre: "Quizá SL", esPotencial: true }] },
  "/clientes/c1": { id: "c1", sujetoId: "s1", codigo: "C-1", nombre: "Frutas Pérez" },
  "/sujetos/s1/contactos": [{ id: "k1", nombre: "Pepa Ruiz" }], "/sujetos/s1/direcciones": [{ id: "d1", uso: "Envio", calle: "Muelle 3", codigoPostal: "46024", poblacion: "Valencia", provincia: null, pais: "ES", predeterminada: true }],
  "/inventario/almacenes": [{ id: "a1", codigo: "C", nombre: "Central", activo: true, sirveVentas: true }, { id: "a2", codigo: "T", nombre: "Tienda", activo: true, sirveVentas: true }],
  "/comerciales": [{ id: "co1", nombre: "Lucía" }, { id: "co2", nombre: "Marcos" }], "/formas-pago": [{ id: "fp1", nombre: "Giro 30 días", activo: true }, { id: "fp2", nombre: "Contado", activo: true }],
  "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA 21%", porcentaje: 21, activo: true }, { codigo: "IVA4", nombre: "IVA 4%", porcentaje: 4, activo: true }],
  "/productos/buscar": { elementos: [NARANJA] }, "/productos/nar": NARANJA, "/productos/lim": { ...NARANJA, id: "lim", nombre: "Limón" },
  "/inventario/disponibilidad/nar": { fisicoTotal: 8, reservadoTotal: 0, disponibleTotal: 8, porAlmacen: [{ almacenId: "a1", almacenNombre: "Central", fisico: 8, reservado: 0, disponible: 8, noServible: 0, huecos: [] }] },
});
function montar(ruta = "/pedidos-venta", mas: Record<string, unknown> = {}) {
  datos = { ...BASE(), ...mas };
  const router = createMemoryRouter([{ path: "/pedidos-venta/:id?", element: <PedidosVenta /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
beforeEach(() => {
  [get, post, put, archivo].forEach((f) => f.mockReset());
  permisos.sin = "";
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string) => Promise.resolve(r === "/precios-venta" || r === "/ventas/cargos/calcular" ? [] : pedido({ id: "p9", numeroCompleto: "PV2026/000009" })));
  put.mockImplementation(() => Promise.resolve(pedido()));
});
const boton = (nombre: string | RegExp) => screen.getByRole("button", { name: nombre });
const pulsar = (nombre: string | RegExp) => fireEvent.click(boton(nombre));
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const mandado = (metodo: typeof post, ruta: string) => metodo.mock.calls.filter((c) => c[0] === ruta).pop()?.[1];
const liso = (t: string | null) => (t ?? "").replace(/\u00a0/g, " ");
const ficha = async () => (await screen.findByRole("heading", { name: /^Pedido PV/ })).closest<HTMLElement>(".ficha-pagina")!;
async function elegirCliente() {
  escribir("Cliente", "fru");
  fireEvent.mouseDown(await screen.findByRole("option", { name: /Frutas Pérez/ }));
  await screen.findByLabelText("Vía de recepción");
}
async function anadirNaranja() {
  escribir("Añadir un artículo", "nar");
  fireEvent.mouseDown(await within(await screen.findByRole("listbox")).findByRole("option", { name: /Naranja/ }));
  return screen.findByRole("table", { name: "Líneas" });
}

describe("La lista de pedidos", () => {
  it("dice en qué está cada uno, cuáles van con retraso y qué queda por servir; lo cancelado no suma", async () => {
    const router = montar("/pedidos-venta", {
      "/pedidos-venta/lista": { hayMas: true, pedidos: [
        resumen(1, { fechaEntrega: "2020-01-05", urgente: true, referencia: "PO-77" }), resumen(2, { situacion: "Facturado", fechaEntrega: "2020-01-05", porServir: 0, porFacturar: 0 }),
        resumen(3, { situacion: "Cancelado", porServir: 0, porFacturar: 0, base: 900 }),
      ] },
    });
    const fila = async (n: string) => (await screen.findByText(n)).closest("tr")!;
    expect(await fila("PV2026/000001")).toHaveTextContent("Con retraso");
    expect(await fila("PV2026/000001")).toHaveTextContent("Urgente");
    expect(await fila("PV2026/000001")).toHaveTextContent("PO-77");
    expect(await fila("PV2026/000002")).not.toHaveTextContent("Con retraso");
    expect(liso(screen.getByRole("table").textContent)).toContain("200,00 €");
    expect(screen.getByText(/Demasiados resultados/)).toBeInTheDocument();
    pulsar("Entregar en bloque");
    await waitFor(() => expect(router.state.location.pathname).toBe("/entregas-bloque"));
  });

  it("los filtros los aplica el servidor, y llegan también por la dirección", async () => {
    montar("/pedidos-venta?estado=servir");
    await screen.findByText("PV2026/000001");
    expect(get).toHaveBeenCalledWith("/pedidos-venta/lista?pendientes=DeServir");
    fireEvent.click(screen.getByLabelText("Solo urgentes"));
    escribir("Para entregar hasta", "2026-12-31");
    await waitFor(() => expect(get).toHaveBeenLastCalledWith(expect.stringMatching(/entregaHasta=2026-12-31.*urgentes=true|urgentes=true.*entregaHasta=2026-12-31/)));
    expect(filtrosDeConsulta(new URLSearchParams("estado=Inventado&urgentes=x"))).toMatchObject({ estado: "", urgentes: "" });
    expect(filtrosApi(filtrosDeConsulta(new URLSearchParams("estado=facturar")))).toMatchObject({ pendientes: "DeFacturar" });
  });

  it("quien no vende la mira, sin hacer pedidos", async () => {
    permisos.sin = "factura.emitir";
    montar();
    await screen.findByText("PV2026/000001");
    expect(screen.queryByRole("button", { name: "+ Nuevo pedido" })).toBeNull();
  });
});

describe("Pedido nuevo", () => {
  it("con el cliente llega lo suyo y lo que ya tiene pedido, y se confirma de una vez", async () => {
    const router = montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nuevo pedido" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/pedidos-venta/nuevo"));
    pulsar("Confirmar pedido");
    expect(await screen.findByText("Selecciona el cliente.")).toBeInTheDocument();
    await elegirCliente();
    await waitFor(() => expect(screen.getByLabelText("Comercial")).toHaveValue("co1"));
    expect(screen.getByLabelText("Fecha de entrega")).toHaveValue("2099-01-07");
    expect(screen.getByLabelText("Fecha de entrega")).toHaveAttribute("min", hoyIso());
    expect(screen.getByRole("option", { name: "Según cliente · Giro 30 días" })).toBeInTheDocument();
    expect(liso(screen.getByText(/Existe un pedido pendiente de entregar/).textContent)).toContain("PV2026/000004 (PO-90) del 02/12/2026, para el 02/01/2099: 100,00 €, servido en parte");

    pulsar("Confirmar pedido");
    expect(await screen.findByText("Añade al menos una línea.")).toBeInTheDocument();
    escribir("Pedido del cliente", "po-90");
    expect(screen.getByText(/posible duplicado/)).toHaveTextContent("El número PO-90 figura en el pedido PV2026/000004: posible duplicado.");
    escribir("Pedido del cliente", "PO-91");
    expect(screen.queryByText(/posible duplicado/)).toBeNull();
    escribir("Solicitado por", "Pepa Ruiz");
    escribir("Vía de recepción", "WhatsApp");
    escribir("Forma de pago", "fp2");
    fireEvent.click(screen.getByLabelText("Urgente"));
    const tabla = await anadirNaranja();
    escribir("Cantidad de Naranja", "12");
    // Es un pedido: dice lo que queda libre, sin lotes ni entregas.
    expect(await within(tabla).findByText(/^Disponible: 8. Faltan 4/)).toBeInTheDocument();
    pulsar("Confirmar pedido");
    await waitFor(() => expect(mandado(post, "/pedidos-venta")).toBeDefined());
    expect(mandado(post, "/pedidos-venta")).toMatchObject({
      clienteId: "c1", confirmar: true, fecha: hoyIso(), fechaEntrega: "2099-01-07", referencia: "PO-91", solicitadoPor: "Pepa Ruiz", via: "WhatsApp", urgente: true, formaPagoId: "fp2", comercialId: "co1", transportistaId: NINGUNO,
      incoterm: "CPT", portes: "Pagados", observaciones: "Llamar antes", lineas: [{ productoId: "nar", cantidad: 12 }],
    });
    expect(mandado(post, "/pedidos-venta").direccionEnvio).toContain("Muelle 3");
    expect(await screen.findByText("Pedido PV2026/000009 confirmado.")).toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe("/pedidos-venta/p9"));
  });

  it("a un cliente potencial no se le hace; el borrador se guarda sin confirmar", async () => {
    post.mockImplementation((r: string) => Promise.resolve(r === "/pedidos-venta" ? pedido({ id: "p9", numeroCompleto: "PV2026/000009", estado: "Borrador", situacion: "Borrador" }) : []));
    montar("/pedidos-venta/nuevo");
    fireEvent.change(await screen.findByLabelText("Cliente"), { target: { value: "qui" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Quizá SL/ }));
    expect(await screen.findByText("Quizá SL es un cliente potencial: solo admite presupuestos.")).toBeInTheDocument();
    await elegirCliente();
    await anadirNaranja();
    pulsar("Guardar en borrador");
    await waitFor(() => expect(mandado(post, "/pedidos-venta")).toMatchObject({ confirmar: false }));
    expect(await screen.findByText("Pedido PV2026/000009 guardado en borrador.")).toBeInTheDocument();
  });

  it("se repite otro con los precios de hoy; lo que se describió a mano conserva el suyo", async () => {
    const original = pedido({ lineas: [linea("l1", "Naranja", { cantidad: 7, precioUnitario: 1 }), linea("l2", "Montaje", { productoId: null, precioUnitario: 40, cantidad: 1 })] });
    montar("/pedidos-venta/nuevo?copia=p1", { "/pedidos-venta/p1": original });
    const tabla = await screen.findByRole("table", { name: "Líneas" });
    expect(screen.getByText(/Copia del? .*PV2026\/000001, con precios actuales/)).toBeInTheDocument();
    expect(within(tabla).getByLabelText("Cantidad de Naranja")).toHaveValue(7);
    // Ni su número ni sus fechas se copian: son de aquel pedido.
    expect(screen.getByLabelText("Pedido del cliente")).toHaveValue("");
    expect(screen.getByLabelText("Solicitado por")).toHaveValue("Pepa");
    pulsar("Confirmar pedido");
    await waitFor(() => expect(mandado(post, "/pedidos-venta")?.lineas).toMatchObject([{ productoId: "nar", cantidad: 7, precioUnitario: null }, { productoId: null, descripcion: "Montaje", precioUnitario: 40 }]));
    expect(mandado(post, "/pedidos-venta").lineas[0].id).toBeFalsy();
  });
});

describe("La ficha del pedido", () => {
  it("se cambia la cabecera y las líneas, y se guarda entero", async () => {
    montar("/pedidos-venta/p1");
    const cabecera = await ficha();
    expect(cabecera).toHaveTextContent("Confirmado");
    expect(cabecera).toHaveTextContent("150 kg, 10 bultos y 0,5 palés");
    await waitFor(() => expect(screen.getByLabelText("Forma de pago")).toHaveValue(""));
    escribir("Forma de pago", "fp2");
    escribir("Cantidad de Naranja", "20");
    expect(cabecera).not.toHaveTextContent("150 kg"); // Lo que pesa es de lo guardado.
    fireEvent.click(screen.getByRole("tab", { name: "Notas" }));
    escribir("Notas internas", "Cobrar antes");
    pulsar("Guardar");
    await waitFor(() => expect(mandado(put, "/pedidos-venta/p1")).toMatchObject({
      formaPagoId: "fp2", notasInternas: "Cobrar antes", fecha: "2026-12-02", referencia: "PO-77", confirmar: false, cargos: [], lineas: [{ id: "l1", productoId: "nar", cantidad: 20, precioUnitario: 3 }],
    }));
    expect(await screen.findByText("Pedido guardado.")).toBeInTheDocument();
  });

  it("el borrador se confirma con lo que se haya cambiado; si el riesgo lo para, quien puede lo fuerza", async () => {
    montar("/pedidos-venta/p1", { "/pedidos-venta/p1": pedido({ estado: "Borrador", situacion: "Borrador" }) });
    put.mockRejectedValueOnce(new ApiError("El cliente supera su límite de riesgo.", 409, "riesgo.superado"));
    fireEvent.click(await screen.findByRole("button", { name: "Confirmar pedido" }));
    const aviso = await screen.findByRole("alertdialog", { name: "Límite de riesgo superado" });
    fireEvent.click(within(aviso).getByText("Continuar con la venta"));
    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/pedidos-venta/p1", expect.objectContaining({ confirmar: true }), { "X-Forzar-Riesgo": "true" }));
    expect(await screen.findByText("Pedido confirmado.")).toBeInTheDocument();
  });

  it("servido en parte: lo que ha salido no se cambia y se entrega lo que falta, guardando antes lo escrito", async () => {
    const router = montar("/pedidos-venta/p1", { "/pedidos-venta/p1": servido() });
    const tabla = await screen.findByRole("table", { name: "Líneas" });
    expect(screen.getByLabelText("Fecha")).toBeDisabled();
    expect(within(tabla).getByRole("columnheader", { name: "Servido" })).toBeInTheDocument();
    expect(within(tabla).queryByLabelText("Precio de Naranja")).toBeNull();
    expect(within(tabla).getByLabelText("Precio de Limón")).toBeInTheDocument();
    expect(within(tabla).queryByRole("button", { name: /Quitar Naranja/ })).toBeNull();
    escribir("Cantidad de Naranja", "5");
    expect(within(tabla).getByText(/^Entregado 6/)).toBeInTheDocument();
    escribir("Cantidad de Naranja", "8");
    put.mockResolvedValue(servido());
    pulsar("Entregar pendiente");
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/albaranes/nuevo?pedido=p1"));
    // Con algo entregado, los cargos no se tocan.
    expect(mandado(put, "/pedidos-venta/p1")).toMatchObject({ cargos: null, lineas: [{ id: "l1", cantidad: 8 }, { id: "l2" }] });
  });

  it("si no se ha cambiado nada, se entrega sin guardar", async () => {
    const router = montar("/pedidos-venta/p1");
    await screen.findByRole("table", { name: "Líneas" });
    fireEvent.click(await screen.findByRole("button", { name: "Entregar" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/albaranes/nuevo"));
    expect(put).not.toHaveBeenCalled();
  });

  it("lo que ya no se va a entregar se da por servido, y se puede volver a abrir", async () => {
    montar("/pedidos-venta/p1", { "/pedidos-venta/p1": servido() });
    fireEvent.click(await screen.findByRole("button", { name: "Cerrar pendiente" }));
    const dialogo = await screen.findByRole("dialog", { name: "Cerrar pendiente de PV2026/000001" });
    expect(within(dialogo).getByRole("table")).toHaveTextContent("6 de 10");
    fireEvent.click(within(dialogo).getByLabelText("Limón"));
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Sin existencias" } });
    const cerrada = pedido({ estado: "Servido", situacion: "ServidoParcial", conMovimiento: true, lineas: [linea("l1", "Naranja", { cantidadServida: 6, cantidadAnulada: 4, motivoAnulada: "Sin existencias", pendienteServir: 0, conMovimiento: true, base: 18 }), linea("l2", "Limón", { productoId: "lim" })] });
    post.mockResolvedValue(cerrada);
    fireEvent.click(within(dialogo).getByRole("button", { name: "Cerrar pendiente" }));
    await waitFor(() => expect(mandado(post, "/pedidos-venta/p1/dar-por-servido")).toEqual({ lineas: ["l1"], motivo: "Sin existencias" }));
    expect(await screen.findByText(/4 canceladas/)).toBeInTheDocument();
    expect(screen.queryByLabelText("Cantidad de Naranja")).toBeNull();
    post.mockResolvedValue(servido());
    pulsar("Volver a abrir");
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/pedidos-venta/p1/reabrir", {}, undefined));
    expect(await screen.findByLabelText("Cantidad de Naranja")).toBeInTheDocument();
  });

  it("con albaranes sin facturar ofrece facturar lo entregado", async () => {
    montar("/pedidos-venta/p1", { "/pedidos-venta/p1": servido() });
    post.mockImplementation((r: string) => Promise.resolve(r.endsWith("/facturar") ? { id: "f1", numeroCompleto: "F2026/000003", total: 18.72 } : []));
    fireEvent.click(await screen.findByRole("button", { name: "Facturar entregas" }));
    expect(screen.queryByRole("button", { name: "Cancelar pedido" })).toBeNull(); // Con algo entregado, lo que no se quiera se da por servido.
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pedidos-venta/p1/facturar", {}, undefined));
    expect(liso((await screen.findByText(/^Factura F2026\/000003 emitida/)).textContent)).toBe("Factura F2026/000003 emitida: 18,72 €.");
  });

  it("se cancela diciendo qué supone", async () => {
    montar("/pedidos-venta/p1", { "/pedidos-venta/p1": pedido({ presupuestos: [{ id: "q1", numero: "P2026/000001" }] }) });
    fireEvent.click(await screen.findByRole("button", { name: "Cancelar pedido" }));
    const dialogo = await screen.findByRole("alertdialog", { name: "Cancelar PV2026/000001" });
    expect(dialogo).toHaveTextContent("Las líneas del presupuesto P2026/000001 vuelven a estar pendientes.");
    post.mockResolvedValue(pedido({ estado: "Cancelado", situacion: "Cancelado", puedeCambiarse: false, hayQueFacturar: false }));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Cancelar pedido" }));
    expect(await screen.findByText("Este pedido está cancelado.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Entregar|Facturar|Cancelar pedido|Enviar/ })).toBeNull();
  });

  it.each([["Facturado", pedido({ estado: "Facturado", situacion: "Facturado", puedeCambiarse: false, hayQueFacturar: false })], ["ajeno", pedido()]])("el %s se lee entero, con sus impuestos, y se imprime", async (cual, p) => {
    if (cual === "ajeno") permisos.sin = "factura.emitir";
    archivo.mockRejectedValue(new Error("Sin conexión."));
    montar("/pedidos-venta/p1", { "/pedidos-venta/p1": p });
    const tabla = await screen.findByRole("table", { name: "Líneas" });
    expect(tabla).toHaveTextContent("Naranja");
    const escrito = liso((await ficha()).textContent);
    ["Vía de recepciónTeléfono", "Solicitado porPepa", "Forma de pagoGiro 30 días", "Base imponible30,00 €", "IVA 4 %1,20 €", "Total31,20 €"].forEach((t) => expect(escrito).toContain(t));
    expect(screen.queryByLabelText("Pedido del cliente")).toBeNull();
    pulsar("Imprimir");
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/pedidos-venta/p1/pdf"));
    expect(await screen.findByText("Sin conexión.")).toBeInTheDocument();
  });

  it("si no se puede leer, dice por qué", async () => {
    get.mockImplementation((r: string) => (r === "/pedidos-venta/p7" ? Promise.reject(new Error("No existe el pedido.")) : Promise.resolve(datos[r.split("?")[0]] ?? [])));
    montar("/pedidos-venta/p7");
    expect(await screen.findByText("No existe el pedido.")).toBeInTheDocument();
  });
});

describe("Lo que se pide de un presupuesto", () => {
  it("se elige de sus presupuestos con su precio, su cabecera y sus cargos, y se puede pedir más de lo que quedaba", async () => {
    montar("/pedidos-venta/nuevo", { "/pedidos-venta/nuevo": { ...PARA, documentos: [oferta(1, { lineas: [recuperable("o1", "Naranja"), recuperable("o2", "Limón", { productoId: null })] }), oferta(2)] } });
    await screen.findByLabelText("Cliente");
    await elegirCliente();
    pulsar("Recuperar de sus presupuestos (2)");
    const dialogo = await screen.findByRole("dialog", { name: "Recuperar de presupuestos" });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al pedido" }));
    expect(await within(dialogo).findByText("Selecciona las líneas a pedir.")).toBeInTheDocument();
    const suya = within(dialogo).getByRole("table", { name: "Pendiente del P2026/000001" });
    expect(within(suya).getAllByRole("columnheader").map((c) => c.textContent)).toEqual(["", "Artículo", "Presupuestado", "Pendiente", "A pedir", "Precio"]);
    fireEvent.change(within(suya).getByLabelText("Cantidad a pedir de Naranja"), { target: { value: "6" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al pedido" }));

    const tabla = await screen.findByRole("table", { name: "Líneas" });
    expect(liso(tabla.textContent)).toMatch(/Del presupuesto P2026\/000001\. Pendiente: 4; el exceso mantiene el precio/);
    expect(screen.getByLabelText("Cantidad de Naranja")).not.toHaveAttribute("aria-invalid");
    expect(screen.getByLabelText("Pedido del cliente")).toHaveValue("OF-1");
    expect(screen.getByLabelText("Solicitado por")).toHaveValue("Pepa");
    expect(screen.getByLabelText("Comercial")).toHaveValue("co2");
    escribir("Pedido del cliente", "PO-12");
    escribir("Solicitado por", "");
    pulsar("Confirmar pedido");
    await waitFor(() => expect(mandado(post, "/pedidos-venta")).toMatchObject({
      clienteId: "c1", referencia: "PO-12", solicitadoPor: "", almacenId: "a2", formaPagoId: "fp2", centroCosteId: NINGUNO, incoterm: "DAP", portes: "Debidos", direccionEnvio: "Muelle 9", notasInternas: "Mirar el palé", confirmar: true,
      lineas: [{ id: null, productoId: "nar", cantidad: 6, precioUnitario: 3, porcentajeDescuento: 5, codigoIva: "IVA4", presupuestoId: "q1", lineaPresupuestoId: "o1" }], cargos: [{ concepto: "Montaje", valor: 50 }],
    }));
  });

  it("desde el presupuesto entra todo lo que le falta; con otro cliente sale, con sus cargos", async () => {
    montar("/pedidos-venta/nuevo?presupuesto=q1", { "/presupuestos/q1": { clienteId: "c1" }, "/pedidos-venta/nuevo": { ...PARA, documentos: [oferta(1)] } });
    expect(await screen.findByLabelText("Cantidad de Naranja")).toHaveValue(4);
    await waitFor(() => expect(screen.getByDisplayValue("Montaje")).toBeInTheDocument());
    await anadirNaranja();
    pulsar("Cambiar");
    escribir("Cliente", "fru");
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Frutas Pérez/ }));
    await waitFor(() => expect(screen.getAllByLabelText("Cantidad de Naranja")).toHaveLength(1));
    expect(screen.queryByDisplayValue("Montaje")).toBeNull();
    expect(screen.queryByText(/Del presupuesto/)).toBeNull();
  });

  it("si ya no le queda nada lo dice, y al quitar la última línea de un presupuesto salen sus cargos", async () => {
    montar("/pedidos-venta/nuevo?presupuesto=q7", { "/presupuestos/q7": { clienteId: "c1" }, "/pedidos-venta/nuevo": { ...PARA, documentos: [oferta(1)] } });
    expect(await screen.findByText("El presupuesto no tiene cantidades pendientes de pedir.")).toBeInTheDocument();
    pulsar("Recuperar de sus presupuestos (1)");
    const dialogo = await screen.findByRole("dialog", { name: "Recuperar de presupuestos" });
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar todas las líneas del presupuesto P2026/000001"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al pedido" }));
    await waitFor(() => expect(screen.getByDisplayValue("Montaje")).toBeInTheDocument());
    pulsar("Quitar Naranja");
    await screen.findByText("Sin líneas.");
    escribir("Añadir un artículo", "nar");
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Naranja/ }));
    await screen.findByLabelText("Cantidad de Naranja");
    expect(screen.queryByDisplayValue("Montaje")).toBeNull();
  });

  it("también al cambiar un pedido, contando con lo que ya se llevaba", async () => {
    const suyo = pedido({ presupuestos: [{ id: "q1", numero: "P2026/000001" }], lineas: [linea("l1", "Naranja", { presupuestoId: "q1", lineaPresupuestoId: "o1", cantidad: 8, cantidadPresupuesto: 6, codigoIva: "IVA21" })] });
    montar("/pedidos-venta/p1", { "/pedidos-venta/p1": suyo, "/pedidos-venta/nuevo": { ...PARA, documentos: [oferta(1), oferta(2)] } });
    expect(await screen.findByText("P2026/000001")).toBeInTheDocument();
    pulsar("Recuperar de sus presupuestos");
    const dialogo = await screen.findByRole("dialog", { name: "Recuperar de presupuestos" });
    expect(within(within(dialogo).getByRole("table", { name: "Pendiente del P2026/000001" })).getByLabelText("Cantidad a pedir de Naranja")).toHaveValue(2);
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar todas las líneas del presupuesto P2026/000001"));
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar todas las líneas del presupuesto P2026/000002"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al pedido" }));
    await waitFor(() => expect(screen.getByDisplayValue("Montaje")).toBeInTheDocument());
    pulsar("Guardar");
    await waitFor(() => expect(mandado(put, "/pedidos-venta/p1")).toMatchObject({
      lineas: [{ id: "l1", cantidad: 10, codigoIva: "IVA21", presupuestoId: null }, { id: null, cantidad: 4, presupuestoId: "q2", lineaPresupuestoId: "o2" }], cargos: [{ concepto: "Montaje", valor: 50 }],
    }));
  });

  it("lo que dicen varios presupuestos lo pone el primero que lo diga, y las referencias van todas si caben", () => {
    const para = { ...PARA, documentos: [oferta(1, { almacenId: null, portes: "NoAplica", referencia: "A".repeat(40) }), oferta(2, { incoterm: "EXW" }), oferta(3, { referencia: "B".repeat(40) })] } as unknown as ParaPedido;
    const de = (...n: number[]) => propuestaDePedido(para, n.map((i) => lineaRecuperada(para.documentos![i - 1], para.documentos![i - 1].lineas[0])), "Muelle 3");
    expect(de(1, 2)).toMatchObject({ almacenId: "a2", portes: "Debidos", incoterm: "DAP", direccionEnvio: "Muelle 9", referencia: `${"A".repeat(40)}, OF-2`, fechaEntrega: "2099-01-07" });
    expect(de(1, 3).referencia).toBe("A".repeat(40));
    expect(de()).toMatchObject({ comercialId: "co1", direccionEnvio: "Muelle 3", referencia: "", solicitadoPor: "", fechaEntrega: "2099-01-07" });
  });

  it("los cargos no se repiten, y si los lleva otro de los presupuestos que siguen, se quedan", () => {
    const propio = cargoEscrito(cargo("Portes", 20));
    const [uno, otro] = [oferta(1), oferta(2, { cargos: [cargo("Montaje", 50), cargo("Seguro", 9)] })];
    const con = conCargosDePresupuestos([propio], [uno, otro], []);
    expect(con.map((c) => c.concepto)).toEqual(["Portes", "Montaje", "Seguro"]);
    expect(conCargosDePresupuestos(con, [], [otro], [uno]).map((c) => c.concepto)).toEqual(["Portes", "Montaje"]);
    expect(conCargosDePresupuestos(con, [], [uno, otro])).toEqual([propio]);
  });

  it("los de una línea entran con ella; los de importe fijo, solo en la primera que se pide de la suya", () => {
    const suyos = [cargo("Montaje", 50), cargo("Envases", 4, { lineaId: "o1" }), cargo("Lavado", 0.1, { lineaId: "o1", calculo: "PorKilo" }), cargo("De otra", 1, { lineaId: "o9" })];
    const documento = oferta(1, { cargos: suyos as never });
    const [una, otra] = [lineaRecuperada(documento, documento.lineas[0]), lineaRecuperada(documento, documento.lineas[0])];
    expect(conceptosDeLasRecuperadas([una], [una.clave], [documento]).map((c) => [c.concepto, c.deLinea])).toEqual([["Envases", una.clave], ["Lavado", una.clave]]);
    expect(conceptosDeLasRecuperadas([una, otra], [otra.clave], [documento]).map((c) => [c.concepto, c.deLinea])).toEqual([["Lavado", otra.clave]]);
    expect(conceptosDeLasRecuperadas([una, otra], [una.clave, otra.clave], [documento]).map((c) => [c.concepto, c.deLinea])).toEqual([["Envases", una.clave], ["Lavado", una.clave], ["Lavado", otra.clave]]);
    expect(conceptosDeLasRecuperadas([{ ...una, id: "l1" }], [una.clave], [documento])).toEqual([]);
    // Los de todo el documento van por su lado.
    expect(conCargosDePresupuestos([], [documento], []).map((c) => c.concepto)).toEqual(["Montaje"]);
  });

  it("la copia de un pedido deja cada concepto en su línea", () => {
    const p = { lineas: [linea("l1", "Naranja"), linea("l2", "Limón")], cargos: [cargo("Portes", 9), cargo("Envases", 4, { lineaId: "l2" })] };
    expect(copiaDeCargos(p as never)!.map((c) => c.lineaId ?? null)).toEqual([null, copiaDeLineas(p as never)[1].clave]);
  });

  it("de lo pedido de más no vuelve nada, lo que ya no se espera no se amplía y los cargos de siempre no se ponen dos veces", () => {
    const p = pedido({ presupuestos: [{ id: "q1", numero: "P2026/000001" }], cargos: [cargo("Ecotasa", 1, { porDefecto: true, destino: "Precio" as never })] });
    const suya = lineaDePedido(linea("l1", "Naranja", { presupuestoId: "q1", lineaPresupuestoId: "o1", cantidad: 12, cantidadPresupuesto: 10 }), p);
    const queda = recuperable("o1", "Naranja", { pendienteServir: 0 });
    expect(suya.origen).toMatchObject({ tipo: "Presupuesto", numero: "P2026/000001", tomaba: 10 });
    expect([quedaPorEntregar(queda, [suya], [suya]), quedaPorEntregar(queda, [{ ...suya, cantidad: 7 }], [suya])]).toEqual([0, 3]);
    const nueva = lineaRecuperada(oferta(1), recuperable("o1", "Naranja"));
    expect(conRecuperadas([suya], [nueva])[0].cantidad).toBe(16);
    expect(conRecuperadas([{ ...suya, anulada: 2 }], [nueva])).toHaveLength(2);
    const conElSuyo = lineaDePedido(linea("l2", "Naranja", { presupuestoId: "q1", lineaPresupuestoId: "o2", cargos: [{ orden: 1 } as never] }), p);
    expect(lineasPorCalcular([suya, nueva, conElSuyo], (l) => l.codigoIva).map((l) => l.deOtroDocumento)).toEqual([true, true, false]);
    const regimen = { codigo: "EXENTO", nombre: "Exento", porcentaje: 0 } as never;
    const tipos = [{ codigo: "IVA4", nombre: "IVA 4%", porcentaje: 4 }] as never;
    expect([ivaDeLinea(suya, tipos, regimen), ivaDeLinea(nueva, tipos, regimen)]).toEqual(["IVA4", "EXENTO"]);
  });
});

describe("Las cuentas del pedido", () => {
  it("lo que ya no se entrega no se cobra, y lo servido con su precio no se reparte de nuevo", () => {
    const l = lineaDePedido(linea("l1", "Naranja", { cantidad: 10, cantidadServida: 6, cantidadAnulada: 4, conMovimiento: true, precioUnitario: 3.5, precioSinCargos: 3 }), pedido({ conMovimiento: true }));
    expect(l).toMatchObject({ precioUnitario: 3, suman: 0.5, movida: true, minima: 6, anulada: 4 });
    expect(baseDeLinea(l)).toBe(21);
  });

  it("lo libre cuenta con lo que él ya tiene reservado", () => {
    const d = BASE()["/inventario/disponibilidad/nar"] as never;
    const suya = lineaDePedido(linea("l1", "Naranja", { cantidad: 12, cantidadServida: 2 }), pedido());
    expect(libresPara("nar", [suya], d, "", [{ id: "l1", productoId: "nar", cantidadServida: 2, reservado: 1 }])).toEqual({ hay: 9, faltan: 1 });
    expect(libresPara("nar", [suya], d, "a2")).toEqual({ hay: 0, faltan: 12 });
  });

  it("el retraso es de lo que falta por salir, y la copia no arrastra lo servido", () => {
    expect([conRetraso({ fechaEntrega: "2020-01-01", porServir: 1 }), conRetraso({ fechaEntrega: "2020-01-01", porServir: 0 }), conRetraso({ fechaEntrega: null, porServir: 1 })]).toEqual([true, false, false]);
    expect(copiaDeLineas(servido())[0]).toMatchObject({ cantidad: 10, facturada: 0 });
    expect(copiaDeLineas(servido())[0].id).toBeUndefined();
    expect(situacionDe({ situacion: "Nueva" }).nombre).toBe("Nueva");
    expect(textoCarga({ kilos: null, bultos: 1, pales: 1, sinPeso: 2 }, String)).toBe("1 bulto y 1 palé, sin contar el peso de 2 líneas");
  });
});
