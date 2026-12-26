// C1 en React: el pedido de compra a página completa (lista, alta y ficha).
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { NINGUNO } from "../lib/cabeceraVenta";
import { hoyIso, masDias } from "../lib/hoy";
import type { ParaPedidoCompra, Pedido } from "../lib/pedidosCompra";
import { lineaCompra, pedidoCompra, resumenCompra, rutasDePedidos } from "../lib/pedidosCompra.fixture";
import { lineaSolicitud, solicitudCompra } from "../lib/solicitudesCompra.fixture";
import { PedidosCompra } from "./PedidosCompra";

const PAPEL = {
  id: "p1", referencia: "PAP", nombre: "Papel A4", precioCompra: 4, seCompra: true, codigoIva: "IVA21", unidad: "paquete", unidadCompra: "caja", factorCompra: 5, unidades: [{ unidad: "caja", factor: 5 }],
};
const TARIFA = {
  referencia: "PA-80", unidad: "caja", factor: 5, precio: 18, descuento: 10, descuento2: 5, precioNeto: 15.39, origen: "Proveedor", divisa: null, faltaCambio: false, precioDesde: "2026-01-01",
  tramoDesde: 0, unidadPedido: "caja", cantidadMinima: 10, multiplo: 5, plazoEntregaDias: 0,
};
const NORTE = { id: "pr4", sujetoId: "s4", codigo: "4", nombre: "Cartonajes Norte SL", regimenIva: "General", codigoIvaDefecto: null, pedidoMinimo: 300, divisa: null };
const USA = { id: "pr5", sujetoId: "s5", codigo: "5", nombre: "Boston Inc", regimenIva: "Importacion", codigoIvaDefecto: null, divisa: "USD" };
const para = (mas: Partial<ParaPedidoCompra["propuesta"]> = {}, resto: Partial<ParaPedidoCompra> = {}): ParaPedidoCompra => ({
  propuesta: {
    incoterm: "EXW", portes: "Debidos", transportista: { id: "tr1", nombre: "Logística Norte" }, formaPago: { id: "fp1", nombre: "Giro 30 días" }, observaciones: "Palets europeos", divisa: null, plazoEntregaDias: 7,
    fechaPrevista: null, pedidoMinimo: 300, idioma: null, comprador: { id: "u1", nombre: "Ana" }, ...mas,
  },
  abiertos: [], aviso: null, ...resto,
});

let datos: Record<string, unknown>;
const BASE = (): Record<string, unknown> => ({
  ...rutasDePedidos(pedidoCompra()), "/compras/pedidos/nuevo": para(), "/compras/pedidos/compradores": [{ id: "u1", nombre: "Ana" }, { id: "u2", nombre: "Blas" }],
  "/proveedores/buscar": { elementos: [NORTE, USA] }, "/proveedores/pr4": NORTE, "/proveedores/pr5": USA, "/sujetos/s4/contactos": [{ id: "k1", nombre: "Rosa Climent" }],
  "/transportistas": [{ id: "tr1", nombre: "Logística Norte" }, { id: "tr2", nombre: "Exprés Levante" }], "/formas-pago": [{ id: "fp1", nombre: "Giro 30 días", activo: true }, { id: "fp2", nombre: "Contado", activo: true }],
  "/inventario/almacenes": [{ id: "a1", codigo: "C", nombre: "Central", activo: true }, { id: "a2", codigo: "T", nombre: "Tienda", activo: true }],
  "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4 }, { codigo: "IMPORT", nombre: "Importación", porcentaje: 0 }],
  "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, clase: "Ordinario", activo: true }],
  "/divisas": [{ codigo: "EUR", nombre: "Euro", simbolo: "€", ultimo: null }, { codigo: "USD", nombre: "Dólar estadounidense", simbolo: "USD", ultimo: { porEuro: 1.25, fecha: "2026-12-01" } }],
  "/divisas/USD/cambio": { divisa: "USD", porEuro: 1.25, fecha: "2026-12-01", tasaEur: 0.8 },
  "/productos/buscar": { elementos: [PAPEL] }, "/productos/p1": PAPEL, "/compras/precio": TARIFA, "/empresas/actual": { regimenIva: "General" },
});
function montar(ruta = "/pedidos-compra", mas: Record<string, unknown> = {}) {
  datos = { ...BASE(), ...mas };
  const router = createMemoryRouter([{ path: "/pedidos-compra/:id?", element: <PedidosCompra /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const abierto = (p: Partial<Pedido> = {}, mas: Record<string, unknown> = {}) => montar("/pedidos-compra/pc1", { ...rutasDePedidos(pedidoCompra(p)), ...mas });
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  permisos.sin = "";
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  for (const f of [post, put, del]) f.mockImplementation(() => Promise.resolve(pedidoCompra()));
});
const boton = (nombre: string | RegExp) => screen.getByRole("button", { name: nombre });
const pulsar = (nombre: string | RegExp) => fireEvent.click(boton(nombre));
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const valor = (etiqueta: string | RegExp) => (screen.getByLabelText(etiqueta) as HTMLInputElement).value;
async function elegir(etiqueta: string, texto: string, opcion: RegExp) {
  escribir(etiqueta, texto);
  fireEvent.mouseDown(await screen.findByRole("option", { name: opcion }));
}
const pestana = (nombre: string) => fireEvent.click(screen.getByRole("tab", { name: nombre }));

describe("Lista de pedidos de compra", () => {
  it("filtra en el servidor, tacha lo cancelado y señala lo retrasado y lo que cambió después de enviarlo", async () => {
    const [uno, dos, tres] = [pedidoCompra(), pedidoCompra({ id: "pc2", numeroCompleto: "PC2026/00002", estado: "Cancelado" }), pedidoCompra({ id: "pc3", numeroCompleto: "PC2026/00003" })];
    montar("/pedidos-compra", { "/compras/pedidos/lista": { hayMas: true, pedidos: [
      resumenCompra(uno, { fechaPrevista: "2026-12-12", retrasado: true, enviado: "Si", referencia: "OF-88" }), resumenCompra(dos, { base: 900, porRecibir: 0 }), resumenCompra(tres, { enviado: "Cambiado", divisa: "USD", baseDivisa: 151.25 }),
    ] } });
    const fila = (await screen.findByText("PC2026/00001")).closest("tr")!;
    expect(fila).toHaveTextContent("OF-88");
    expect(fila).toHaveTextContent("Con retraso");
    expect(fila).toHaveTextContent("Enviado");
    expect(screen.getByText("PC2026/00002").closest("tr")!.querySelector("s")).toHaveTextContent("900,00");
    expect(screen.getByText("PC2026/00003").closest("tr")).toHaveTextContent("Modificado tras el envío");
    expect(screen.getByText("PC2026/00003").closest("tr")).toHaveTextContent("151,25");
    // El cancelado no suma: 121 + 121.
    expect(screen.getByText("Totales").closest("tr")).toHaveTextContent("242,00");
    expect(screen.getByText(/Demasiados resultados/)).toBeInTheDocument();

    escribir("Estado", "retrasados");
    fireEvent.change(await screen.findByLabelText("Comprador"), { target: { value: "u2" } });
    escribir("Buscar pedidos", "papel");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/pedidos/lista?texto=papel&compradorId=u2&pendientes=Retrasados"));
  });

  it("los seleccionados se imprimen juntos y se envía cada uno a su proveedor", async () => {
    const dos = pedidoCompra({ id: "pc2", numeroCompleto: "PC2026/00002" });
    montar("/pedidos-compra", rutasDePedidos(pedidoCompra(), dos));
    fireEvent.click(await screen.findByLabelText("Seleccionar todos"));
    const barra = screen.getByRole("toolbar", { name: "Con los pedidos seleccionados" });
    expect(barra).toHaveTextContent("2 seleccionados · 242,00");
    archivo.mockResolvedValue(undefined);
    fireEvent.click(within(barra).getByRole("button", { name: "Imprimir en un PDF" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/compras/pedidos/impresion", { ids: ["pc1", "pc2"] }));
    post.mockImplementation((r: string) => (r.includes("pc2") ? Promise.reject(new Error("El proveedor no tiene ningún email.")) : Promise.resolve(pedidoCompra())));
    const antes = get.mock.calls.filter(([r]) => String(r).startsWith("/compras/pedidos/lista")).length;
    fireEvent.click(within(barra).getByRole("button", { name: "Enviar por correo" }));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Enviar" }));
    expect(await screen.findByText(/no tiene ningún email/)).toBeInTheDocument();
    // Uno sí ha salido: la lista se vuelve a leer.
    await waitFor(() => expect(get.mock.calls.filter(([r]) => String(r).startsWith("/compras/pedidos/lista")).length).toBeGreaterThan(antes));
  });

  it("quien solo consulta ni crea, ni envía ni cambia", async () => {
    permisos.sin = "compra.gestionar";
    montar();
    fireEvent.click(await screen.findByLabelText("Seleccionar PC2026/00001"));
    expect(screen.queryByRole("button", { name: "+ Nuevo pedido" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Enviar por correo" })).not.toBeInTheDocument();
    fireEvent.click(screen.getByText("PC2026/00001"));
    expect(await screen.findByRole("heading", { name: "Pedido de compra PC2026/00001" })).toBeInTheDocument();
    for (const no of ["Recibir", "Guardar", "Cancelar pedido", "Repetir", "Enviar"]) expect(screen.queryByRole("button", { name: new RegExp(`^${no}`) })).not.toBeInTheDocument();
    expect(screen.getByRole("table", { name: "Líneas" })).toHaveTextContent("Cajas");
    expect(screen.queryByLabelText("Cantidad de Cajas")).not.toBeInTheDocument();
  });

  it("lo factura quien lleva las facturas de compra", async () => {
    permisos.sin = "gasto.gestionar";
    montar();
    fireEvent.click(await screen.findByText("PC2026/00001"));
    expect(await screen.findByRole("heading", { name: "Pedido de compra PC2026/00001" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Facturar/ })).not.toBeInTheDocument();
  });
});

describe("Pedido de compra nuevo", () => {
  it("con el proveedor llega lo habitual en él, la fecha de entrega y su pedido mínimo", async () => {
    const router = montar("/pedidos-compra/nuevo");
    await elegir("Proveedor", "norte", /Cartonajes Norte/);
    await waitFor(() => expect(valor("Comprador")).toBe("u1"));
    escribir("Fecha", "2026-12-01");
    expect(valor("Fecha de entrega")).toBe("2026-12-08");
    expect(screen.getByRole("option", { name: "Según proveedor · Giro 30 días" })).toBeInTheDocument();
    pulsar("Línea sin artículo");
    escribir("Descripción de la línea 1", "Caja 40x30");
    escribir("Cantidad de Caja 40x30", "100");
    escribir("Precio de Caja 40x30", "1");
    expect(screen.getByText(/Pedido mínimo del proveedor/)).toHaveTextContent("Pedido mínimo del proveedor: 300,00 €. Faltan 200,00 €.");
    pestana("Entrega");
    expect([valor("Portes"), valor("Incoterm"), valor("Transportista")]).toEqual(["Debidos", "EXW", "tr1"]);
    escribir("Transportista", "");
    pestana("Notas");
    expect(valor("Observaciones en el pedido")).toBe("Palets europeos");
    escribir("Observaciones en el pedido", "");
    post.mockResolvedValue(pedidoCompra({ estado: "Borrador" }));
    pulsar(/^Guardar en borrador/);
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos", expect.objectContaining({
      proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", confirmar: false, fechaPrevista: "2026-12-08", portes: "Debidos", incoterm: "EXW", transportistaId: NINGUNO, compradorId: "u1", observaciones: "", formaPagoId: null,
      lineas: [expect.objectContaining({ descripcion: "Caja 40x30", cantidad: 100, precioUnitario: 1, codigoIva: null })],
    })));
    expect(await screen.findByText("Pedido PC2026/00001 guardado en borrador.")).toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe("/pedidos-compra/pc1"));
  });

  it("la línea toma lo del proveedor, avisa de lo que sirve y deja de proponer cuando se escribe otro precio", async () => {
    montar("/pedidos-compra/nuevo?proveedor=pr4");
    await screen.findByText("Cartonajes Norte SL", { selector: "button" });
    await elegir("Añadir un artículo", "papel", /Papel A4/);
    await waitFor(() => expect(valor("Precio de Papel A4")).toBe("18"));
    expect([valor("Descuento de Papel A4"), valor("Referencia del proveedor de Papel A4"), valor("Unidad de Papel A4")]).toEqual(["10+5", "PA-80", "caja"]);
    expect(screen.getByText(/Sirve un mínimo de 10 cajas, de 5 en 5/)).toBeInTheDocument();
    pulsar("Pedir 10 cajas");
    expect(valor("Cantidad de Papel A4")).toBe("10");
    const total = (etiqueta: string) => screen.getAllByText(etiqueta).slice(-1)[0].parentElement;
    expect(total("Base imponible")).toHaveTextContent("153,90");
    expect(total("IVA 21 %")).toHaveTextContent("32,32");
    expect(total("Total")).toHaveTextContent("186,22");

    escribir("Precio de Papel A4", "17");
    expect(screen.getByText(/Precio del proveedor: 18,00/)).toBeInTheDocument();
    escribir("Descuento de Papel A4", "40+");
    pulsar("Confirmar pedido");
    expect(await screen.findByText(/Línea 1: «40\+» no es un descuento/)).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();
    escribir("Descuento de Papel A4", "20");
    pulsar("Entrega de Papel A4");
    escribir("Almacén de Papel A4", "a2");
    escribir("Fecha de entrega de Papel A4", "2099-01-15");
    await waitFor(() => expect(get.mock.calls.filter(([r]) => String(r).includes("cantidad=10")).length).toBeGreaterThan(0));
    pulsar("Confirmar pedido");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos", expect.objectContaining({
      confirmar: true, lineas: [expect.objectContaining({ productoId: "p1", cantidad: 10, unidad: "caja", precioUnitario: 17, descuento: 20, descuento2: 0, almacenId: "a2", fechaPrevista: "2099-01-15" })],
    })));
  });

  it("avisa de lo que ya se le ha pedido, de una referencia repetida y de un proveedor bloqueado", async () => {
    const abierta = resumenCompra(pedidoCompra({ id: "pc7", numeroCompleto: "PC2026/00007", referencia: "OF-9", situacion: "RecibidoParcial" }), { fechaPrevista: "2026-12-20" });
    montar("/pedidos-compra/nuevo?proveedor=pr4", { "/compras/pedidos/nuevo": para({}, { abiertos: [abierta], aviso: "Cartonajes Norte SL está bloqueado para pedidos: calidad." }) });
    expect(await screen.findByText(/bloqueado para pedidos: calidad/)).toBeInTheDocument();
    expect(screen.getByText(/Existe un pedido pendiente de recibir/)).toHaveTextContent("recibido en parte");
    escribir("Referencia del proveedor", "of-9");
    expect(screen.getByText(/posible duplicado/)).toHaveTextContent("PC2026/00007");
  });

  it("al proveedor de fuera se le pide en su moneda, con los precios en ella", async () => {
    montar("/pedidos-compra/nuevo", { "/compras/pedidos/nuevo": para({ divisa: "USD", pedidoMinimo: null }) });
    await elegir("Proveedor", "boston", /Boston/);
    await waitFor(() => expect(valor("Divisa")).toBe("USD"));
    await elegir("Añadir un artículo", "papel", /Papel A4/);
    await waitFor(() => expect(get.mock.calls.some(([r]) => String(r).startsWith("/compras/precio?") && String(r).includes("divisa=USD"))).toBe(true));
    await waitFor(() => expect(valor("Precio de Papel A4")).toBe("18"));
    pulsar("Confirmar pedido");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos", expect.objectContaining({ divisa: "USD", cambio: 0 })));
  });

  it("sin ficha basta el nombre; una solicitud aprobada trae sus líneas", async () => {
    montar("/pedidos-compra/nuevo?solicitud=s1", { "/compras/solicitudes/s1": solicitudCompra({ almacenId: "a2", lineas: [
      lineaSolicitud("x", "Taladro", { cantidad: 3, pedida: 1, pendiente: 2, precioEstimado: 80, proveedorTexto: "Ferretería Gómez" }), lineaSolicitud("y", "Brocas", { pendiente: 0, pedida: 1 }),
    ] }) });
    expect(await screen.findByRole("button", { name: "SC2026/00001" })).toBeInTheDocument();
    expect([valor("Nombre del proveedor"), valor("Cantidad de Taladro"), valor("Precio de Taladro"), valor("Almacén")]).toEqual(["Ferretería Gómez", "2", "80", "a2"]);
    expect(screen.queryByLabelText("Cantidad de Brocas")).toBeNull();
    escribir("Precio de Taladro", "90");
    pulsar("Confirmar pedido");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos", expect.objectContaining({
      proveedorId: null, proveedorTexto: "Ferretería Gómez", lineas: [expect.objectContaining({ lineaSolicitudId: "x", descripcion: "Taladro", cantidad: 2, precioUnitario: 90 })],
    })));
  });

  it("repetir un pedido trae sus artículos a los precios de ahora", async () => {
    const viejo = pedidoCompra({ id: "pc8", numeroCompleto: "PC2026/00008", proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", almacenId: "a2", lineas: [
      lineaCompra("v1", "Papel A4", { productoId: "p1", unidad: "caja", cantidad: 20, precioUnitario: 3 }), lineaCompra("v2", "Portes", { cantidad: 1, precioUnitario: 12 }),
    ] });
    montar("/pedidos-compra/nuevo?copia=pc8", { "/compras/pedidos/pc8": viejo });
    expect(await screen.findByText("Copia del PC2026/00008, con precios actuales.")).toBeInTheDocument();
    await waitFor(() => expect(valor("Precio de Papel A4")).toBe("18"));
    expect([valor("Cantidad de Papel A4"), valor("Precio de Portes"), valor("Almacén")]).toEqual(["20", "12", "a2"]);
  });

  it("los artículos habituales del proveedor se añaden de una vez", async () => {
    montar("/pedidos-compra/nuevo?proveedor=pr4", { "/compras/sugerencias/proveedor/pr4/articulos": [
      { productoId: "p1", descripcion: "Papel A4", veces: 4, ultimoPrecio: 17, ultimaFecha: "2026-11-02", unidad: "caja" }, { productoId: "p2", descripcion: "Sobres", veces: 1, ultimoPrecio: 3, ultimaFecha: "2026-10-02", unidad: null },
    ] });
    await screen.findByText("Cartonajes Norte SL", { selector: "button" });
    pulsar("Artículos habituales");
    const dialogo = await screen.findByRole("dialog", { name: "Artículos habituales del proveedor" });
    fireEvent.change(await within(dialogo).findByLabelText("Cantidad de Papel A4"), { target: { value: "6" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: /^Añadir/ }));
    await waitFor(() => expect(valor("Cantidad de Papel A4")).toBe("6"));
    expect(screen.queryByLabelText("Cantidad de Sobres")).not.toBeInTheDocument();
  });
});

describe("Ficha del pedido de compra", () => {
  it("un borrador se cambia y se confirma a la vez", async () => {
    abierto({ estado: "Borrador", hayQueFacturar: false });
    escribir(await screen.findByLabelText("Cantidad de Cajas").then(() => "Cantidad de Cajas"), "12");
    escribir("Referencia del proveedor", "OF-1");
    put.mockResolvedValue(pedidoCompra({ referencia: "OF-1" }));
    pulsar("Confirmar pedido");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/compras/pedidos/pc1", expect.objectContaining({ confirmar: true, referencia: "OF-1", lineas: [expect.objectContaining({ id: "l1", cantidad: 12, precioUnitario: 12.1, codigoIva: "IVA21" })] })));
    expect(await screen.findByText("Pedido confirmado.")).toBeInTheDocument();
    expect(await screen.findByRole("button", { name: "Recibir" })).toBeInTheDocument();
  });

  it("de lo recibido no cambian ni el artículo ni el precio, y no se puede pedir menos de lo que ha llegado", async () => {
    abierto({ estado: "Recibido", situacion: "RecibidoParcial", conMovimiento: true, lineas: [lineaCompra("l1", "Cajas", { cantidadRecibida: 6, pendienteRecibir: 4, conMovimiento: true })] });
    await screen.findByLabelText("Cantidad de Cajas");
    expect(screen.queryByLabelText("Precio de Cajas")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Quitar Cajas" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Cancelar pedido" })).not.toBeInTheDocument();
    expect(screen.getByLabelText("Fecha")).toBeDisabled();
    expect(screen.getByLabelText("Divisa")).toBeDisabled();
    escribir("Cantidad de Cajas", "5");
    expect(screen.getByText(/Es la cantidad mínima/)).toHaveTextContent("Recibido o facturado: 6");
    escribir("Cantidad de Cajas", "10");
    pulsar("Cerrar pendiente");
    const dialogo = await screen.findByRole("dialog");
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Descatalogado" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: /^Cerrar pendiente/ }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc1/cerrar-pendiente", expect.objectContaining({ motivo: "Descatalogado" })));
    expect(put).not.toHaveBeenCalled();
  });

  it("lo que ya no se espera se ve en la línea y se puede volver a abrir", async () => {
    abierto({ estado: "Recibido", situacion: "Recibido", conMovimiento: true, lineas: [lineaCompra("l1", "Cajas", { cantidadRecibida: 6, pendienteRecibir: 0, cantidadAnulada: 4, motivoAnulada: "Sin stock", conMovimiento: true })] });
    expect(await screen.findByText(/Pendiente cerrado: 4: Sin stock/)).toBeInTheDocument();
    pulsar("Volver a abrir");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc1/reabrir", {}));
  });

  it("todo lo recibido ya facturado no ofrece facturar; facturado con mercancía pendiente sí admite recibir", async () => {
    abierto({ estado: "Facturado", hayQueFacturar: false, gastoIds: ["g1"], puedeCambiarse: false, lineas: [lineaCompra("l1", "Cajas", { cantidadFacturada: 10 })] }, {
      "/gastos/g1": { id: "g1", concepto: "Pedido", fecha: "2026-12-11", numeroFacturaProveedor: "E-7781", baseImponible: 121, codigoIva: "IVA21", cuotaIva: 25.41, retencionIrpf: 0, total: 146.41, estado: "Registrado" },
    });
    expect(await screen.findByRole("button", { name: "Recibir" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /^Facturar/ })).not.toBeInTheDocument();
    pestana("Recepciones y facturas");
    expect(await screen.findByRole("table", { name: "Facturas" })).toHaveTextContent("E-7781");
  });

  it("se envía por correo o se apunta que se ha enviado por otro medio, guardando antes lo escrito", async () => {
    abierto({}, { "/compras/pedidos/pc1/destinatarios": [{ email: "pedidos@norte.example", nombre: "Norte", origen: "Pedidos", elegido: true }] });
    await screen.findByLabelText("Cantidad de Cajas");
    escribir("Referencia del proveedor", "OF-2");
    put.mockResolvedValue(pedidoCompra({ referencia: "OF-2" }));
    pulsar("Enviar");
    const dialogo = await screen.findByRole("dialog", { name: "Enviar el pedido PC2026/00001" });
    expect(put).toHaveBeenCalledWith("/compras/pedidos/pc1", expect.objectContaining({ referencia: "OF-2", confirmar: false }));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar envío por otro medio" }));
    escribir("Vía de envío", "Telefono");
    escribir("Destinatario", "Rosa");
    post.mockResolvedValue(pedidoCompra({ enviadoEn: "2026-12-10T09:00:00Z", enviadoPor: "Telefono", enviadoA: "Rosa" }));
    pulsar("Registrar envío");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc1/marcar-enviado", { via: "Telefono", destinatario: "Rosa" }));
    expect(await screen.findByText("Teléfono · Rosa")).toBeInTheDocument();
    pulsar("Anular envío");
    await waitFor(() => expect(del).toHaveBeenCalledWith("/compras/pedidos/pc1/marcar-enviado"));
  });

  it("cancelar avisa de que el proveedor ya lo tiene", async () => {
    abierto({ enviadoEn: "2026-12-10T09:00:00Z", enviadoPor: "Email", enviadoA: "a@b.example", cambiadoTrasEnviar: true });
    expect(await screen.findByText("Modificado tras el envío")).toBeInTheDocument();
    pulsar("Cancelar pedido");
    const dialogo = screen.getByRole("alertdialog");
    expect(dialogo).toHaveTextContent("la cancelación no se le comunica");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Cancelar pedido" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc1/cancelar"));
  });

  it("se recibe en el almacén de cada línea y enseña los precios que cambian, que se pueden no guardar", async () => {
    abierto({ almacenId: "a1", almacenNombre: "Central", lineas: [lineaCompra("l1", "Cajas"), lineaCompra("l2", "Papel A4", { productoId: "p1", unidad: "caja", almacenId: "a2", almacenNombre: "Tienda" })] }, {
      "/compras/pedidos/pc1/cambios-precio": { actualizar: true, cambios: [{ lineaId: "l1", productoId: "p1", articulo: "Cajas", unidad: "caja", anterior: 10, nuevo: 12.1 }] },
    });
    fireEvent.click(await screen.findByRole("button", { name: "Recibir" }));
    const dialogo = await screen.findByRole("dialog", { name: "Recibir · PC2026/00001" });
    expect(await within(dialogo).findByText("Un precio ha cambiado")).toBeInTheDocument();
    expect(within(dialogo).getByText("+21 %")).toBeInTheDocument();
    expect(within(dialogo).getByLabelText("Almacén")).toHaveValue("a1");
    expect(await within(dialogo).findByLabelText("Almacén Papel A4")).toHaveValue("a2");
    const guardar = within(dialogo).getByLabelText(/Guardar como precios del proveedor/);
    expect(guardar).toBeChecked();
    fireEvent.click(guardar);
    post.mockResolvedValue({ avisos: [], lineas: [] });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar recepción" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc1/recibir", expect.objectContaining({
      almacenId: "a1", actualizarPrecios: false, lineas: [{ lineaPedidoId: "l1", cantidad: 10, lote: null }, { lineaPedidoId: "l2", cantidad: 10, almacenId: "a2", lote: null }],
    })));
    expect(await screen.findByText("Mercancía recibida.")).toBeInTheDocument();
  });

  it("se imprime en su idioma o en español", async () => {
    abierto({ idioma: "de" });
    await screen.findByLabelText("Cantidad de Cajas");
    archivo.mockResolvedValue(undefined);
    pulsar("Imprimir en español");
    await waitFor(() => expect(archivo.mock.calls[0][0]).toBe("/compras/pedidos/pc1/pdf?idioma=es"));
    pulsar("Imprimir");
    await waitFor(() => expect(archivo.mock.calls[1][0]).toBe("/compras/pedidos/pc1/pdf"));
  });

  it("si no se puede leer, lo dice", async () => {
    montar("/pedidos-compra/zz");
    get.mockImplementation((r: string) => (r === "/compras/pedidos/zz" ? Promise.reject(new Error("El pedido no existe.")) : Promise.resolve(datos[r.split("?")[0]] ?? [])));
    expect(await screen.findByText("El pedido no existe.")).toBeInTheDocument();
  });

  it("la entrega propuesta no se fija si se cambia la fecha del pedido", async () => {
    montar("/pedidos-compra/nuevo?proveedor=pr4");
    await screen.findByText("Cartonajes Norte SL", { selector: "button" });
    expect(valor("Fecha de entrega")).toBe(masDias(hoyIso(), 7));
    escribir("Fecha de entrega", "2099-02-01");
    escribir("Fecha", "2026-12-02");
    expect(valor("Fecha de entrega")).toBe("2099-02-01");
  });
});
