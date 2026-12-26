// C3 en React: el albarán de compra a página completa (lista, alta y ficha), directo o de uno o varios pedidos.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import type { AlbaranCompra } from "../lib/albaranesCompra";
import { albaranCompra, lineaAlbaranCompra, paraAlbaranCompra, pedidoPorRecibir, porRecibir, resumenAlbaranCompra, rutasDeAlbaranesCompra } from "../lib/albaranesCompra.fixture";
import { NINGUNO } from "../lib/cabeceraVenta";
import { pedidoCompra, resumenCompra, rutasDePedidos } from "../lib/pedidosCompra.fixture";
import { AlbaranesCompra } from "./AlbaranesCompra";
import { PedidosCompra } from "./PedidosCompra";

const PAPEL = {
  id: "p1", referencia: "PAP", nombre: "Papel A4", precioCompra: 4, seCompra: true, codigoIva: "IVA21", unidad: "paquete", unidadCompra: "caja", factorCompra: 5, unidades: [{ unidad: "caja", factor: 5 }],
};
const ZUMO = { id: "p2", referencia: "ZUM", nombre: "Zumo", precioCompra: 1.35, seCompra: true, codigoIva: "IVA10", unidad: "botella", trazabilidad: "Lote" };
const TARIFA = { referencia: "PA-80", unidad: "caja", factor: 5, precio: 18, descuento: 10, descuento2: 5, precioNeto: 15.39, origen: "Proveedor", divisa: null, faltaCambio: false, unidadPedido: "caja" };
const NORTE = { id: "pr4", sujetoId: "s4", codigo: "4", nombre: "Cartonajes Norte SL", regimenIva: "General", codigoIvaDefecto: null, divisa: null };
const LINEA_PAPEL = porRecibir("lp1", "Papel A4", { productoId: "p1", unidad: "caja", factorUnidad: 5, pendiente: 20, pedida: 20, precioUnitario: 15.5, descuento: 4, referenciaProveedor: "PT-80" });
const LINEA_ZUMO = porRecibir("lp2", "Zumo", { productoId: "p2", unidad: "botella", trazabilidad: "Lote", pendiente: 60, pedida: 60, precioUnitario: 1.35, codigoIva: "IVA10", almacenId: "a2", almacenNombre: "Tienda" });
const UNO = pedidoPorRecibir("pc1", "PC2026/00001", [LINEA_PAPEL, LINEA_ZUMO]);
const DOS = pedidoPorRecibir("pc2", "PC2026/00002", [porRecibir("lp3", "Caja 40x30", { precioUnitario: 1 })], { almacen: { id: "a2", nombre: "Tienda" }, transportista: { id: "tr1", nombre: "Logística Norte" } });

let datos: Record<string, unknown>;
const BASE = (): Record<string, unknown> => ({
  ...rutasDeAlbaranesCompra(albaranCompra()), "/compras/albaranes/nuevo": paraAlbaranCompra([UNO, DOS]), "/compras/pedidos/pc1": { proveedorId: "pr4" }, "/proveedores/buscar": { elementos: [NORTE] }, "/proveedores/pr4": NORTE,
  "/transportistas": [{ id: "tr1", nombre: "Logística Norte" }, { id: "tr2", nombre: "Exprés Levante" }], "/formas-pago": [{ id: "fp1", nombre: "Giro 30 días", activo: true }, { id: "fp2", nombre: "Contado", activo: true }],
  "/inventario/almacenes": [{ id: "a1", codigo: "C", nombre: "Central", activo: true }, { id: "a2", codigo: "T", nombre: "Tienda", activo: true }],
  "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4 }],
  "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, clase: "Ordinario", activo: true }],
  "/divisas": [{ codigo: "EUR", nombre: "Euro", simbolo: "€", ultimo: null }, { codigo: "USD", nombre: "Dólar estadounidense", simbolo: "USD", ultimo: { porEuro: 1.25, fecha: "2026-12-01" } }],
  "/productos/buscar": { elementos: [PAPEL] }, "/productos/p1": PAPEL, "/productos/p2": ZUMO, "/compras/precio": TARIFA, "/empresas/actual": { regimenIva: "General" },
});
function montar(ruta = "/albaranes-compra", mas: Record<string, unknown> = {}) {
  datos = { ...BASE(), ...mas };
  const router = createMemoryRouter([{ path: "/albaranes-compra/:id?", element: <AlbaranesCompra /> }, { path: "/pedidos-compra/:id?", element: <PedidosCompra /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const abierto = (a: Partial<AlbaranCompra> = {}, mas: Record<string, unknown> = {}) => montar("/albaranes-compra/ac1", { ...rutasDeAlbaranesCompra(albaranCompra(a)), ...mas });
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  permisos.sin = "";
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  for (const f of [post, put, del]) f.mockImplementation(() => Promise.resolve(albaranCompra()));
  archivo.mockResolvedValue(undefined);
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
/** Lo que se ha mandado guardar. */
const mandado = (f: typeof post, ruta: string) => f.mock.calls.find(([r]) => r === ruta)?.[1] as Record<string, unknown> & { lineas: Record<string, unknown>[] };

describe("Lista de albaranes de compra", () => {
  it("filtra en el servidor, enlaza sus pedidos, señala lo que no tiene precio y no suma lo anulado", async () => {
    const [uno, dos, tres] = [
      albaranCompra({ pedidos: [{ id: "pc1", numeroCompleto: "PC2026/00001" }, { id: "pc2", numeroCompleto: "PC2026/00002" }] }),
      albaranCompra({ id: "ac2", numeroCompleto: "AC2026/00002", estado: "Anulado" }), albaranCompra({ id: "ac3", numeroCompleto: "AC2026/00003", estado: "PendienteValorar" }),
    ];
    montar("/albaranes-compra", { "/compras/albaranes": { hayMas: true, albaranes: [resumenAlbaranCompra(uno), resumenAlbaranCompra(dos, { base: 900, porFacturar: 0 }), resumenAlbaranCompra(tres, { lineas: 3, sinPrecio: 1, divisa: "USD", baseDivisa: 151.25 })] } });
    const fila = (await screen.findByText("AC2026/00001")).closest("tr")!;
    expect(within(fila).getAllByRole("button").map((a) => a.textContent)).toEqual(["PC2026/00001", "PC2026/00002"]);
    expect(fila).toHaveTextContent("ALB-77");
    expect(screen.getByText("AC2026/00002").closest("tr")!.querySelector("s")).toHaveTextContent("900,00");
    expect(screen.getByText("AC2026/00003").closest("tr")).toHaveTextContent("Sin precio1 de 3 líneas");
    expect(screen.getByText("AC2026/00003").closest("tr")).toHaveTextContent("151,25");
    expect(screen.getByText("Totales").closest("tr")).toHaveTextContent("242,00");
    expect(screen.getByText(/Demasiados resultados/)).toBeInTheDocument();

    escribir("Estado", "pendientes");
    fireEvent.change(await screen.findByLabelText("Almacén"), { target: { value: "a2" } });
    escribir("Buscar albaranes", "papel");
    await waitFor(() => expect(get.mock.calls.some(([r]) => String(r).startsWith("/compras/albaranes?") && ["texto=papel", "almacenId=a2", "porFacturar=true"].every((x) => String(r).includes(x)))).toBe(true));
  });

  it("los seleccionados se imprimen juntos; quien solo consulta no crea", async () => {
    permisos.sin = "compra.gestionar";
    montar("/albaranes-compra", rutasDeAlbaranesCompra(albaranCompra(), albaranCompra({ id: "ac2", numeroCompleto: "AC2026/00002" })));
    fireEvent.click(await screen.findByLabelText("Seleccionar todos"));
    expect(screen.queryByRole("button", { name: "+ Nuevo albarán" })).not.toBeInTheDocument();
    const barra = screen.getByRole("toolbar", { name: "Con los albaranes seleccionados" });
    expect(barra).toHaveTextContent("2 seleccionados · 242,00");
    expect(within(barra).queryByRole("button", { name: "Enviar por correo" })).not.toBeInTheDocument();
    fireEvent.click(within(barra).getByRole("button", { name: "Imprimir en un PDF" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/compras/albaranes/impresion", { ids: ["ac1", "ac2"] }));
  });
});

describe("Albarán de compra nuevo", () => {
  it("sin pedido: con el proveedor llega lo habitual en él y la línea toma su tarifa; sin precio se queda pendiente", async () => {
    const router = montar("/albaranes-compra/nuevo", { "/compras/albaranes/nuevo": paraAlbaranCompra() });
    await elegir("Proveedor", "norte", /Cartonajes Norte/);
    await waitFor(() => expect(screen.getByRole("option", { name: "Según proveedor · Giro 30 días" })).toBeInTheDocument());
    expect(screen.queryByRole("button", { name: "Recuperar de pedidos" })).not.toBeInTheDocument();
    await elegir("Añadir un artículo", "papel", /Papel A4/);
    await waitFor(() => expect(valor("Precio de Papel A4")).toBe("18"));
    expect([valor("Descuento de Papel A4"), valor("Referencia del proveedor de Papel A4"), valor("Unidad de Papel A4")]).toEqual(["10+5", "PA-80", "caja"]);
    escribir("Cantidad de Papel A4", "10");
    // El precio puede depender de la cantidad: se vuelve a preguntar.
    await waitFor(() => expect(get.mock.calls.some(([r]) => String(r).startsWith("/compras/precio?") && String(r).includes("cantidad=10"))).toBe(true));
    pulsar("Línea sin artículo");
    escribir("Descripción de la línea 2", "Archivadores");
    escribir("Cantidad de Archivadores", "12");
    expect(screen.getByText("Sin precio.")).toBeInTheDocument();
    escribir("Nº de albarán del proveedor", " TK-9 ");
    pestana("Transporte");
    expect([valor("Portes"), valor("Transportista")]).toEqual(["Debidos", "tr1"]);
    escribir("Transportista", "");
    pestana("Notas");
    expect(valor("Observaciones en el albarán")).toBe("Palets europeos");

    pulsar(/^Registrar albarán/);
    await waitFor(() => expect(mandado(post, "/compras/albaranes")).toBeDefined());
    expect(mandado(post, "/compras/albaranes")).toMatchObject({
      proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL", referencia: "TK-9", almacenId: "a1", portes: "Debidos", incoterm: "EXW", transportistaId: NINGUNO, formaPagoId: NINGUNO, observaciones: "Palets europeos", actualizarPrecios: null,
      lineas: [
        { productoId: "p1", lineaPedidoId: null, cantidad: 10, unidad: "caja", precioUnitario: 18, descuento: 10, descuento2: 5, sinPrecio: false, lotes: [] },
        { productoId: null, descripcion: "Archivadores", cantidad: 12, precioUnitario: null, sinPrecio: true, lotes: [] },
      ],
    });
    expect(await screen.findByText("Albarán AC2026/00001 registrado.")).toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe("/albaranes-compra/ac1"));
  });

  it("de un pedido: trae lo pendiente con su precio, su cabecera y su almacén, y pide los lotes", async () => {
    montar("/albaranes-compra/nuevo?pedidos=pc1");
    await waitFor(() => expect(valor("Cantidad de Zumo")).toBe("60"));
    expect([valor("Cantidad de Papel A4"), valor("Precio de Papel A4"), valor("Descuento de Papel A4"), valor("Almacén de Zumo")]).toEqual(["20", "15.5", "4", "a2"]);
    expect(screen.getByLabelText("Cantidad de Papel A4").closest("td")).toHaveTextContent("Pendiente 20");
    // La unidad es la del pedido y su precio no se vuelve a preguntar.
    expect(screen.queryByLabelText("Unidad de Papel A4")).not.toBeInTheDocument();
    expect(get.mock.calls.some(([r]) => String(r).startsWith("/compras/precio"))).toBe(false);
    pestana("Transporte");
    expect([valor("Portes"), valor("Transportista")]).toEqual(["Pagados", "tr2"]);
    pestana("Albarán");

    escribir("Cantidad de Papel A4", "25");
    expect(screen.getByText(/Supera lo pendiente del pedido en 5 cajas/)).toBeInTheDocument();
    escribir("Precio de Papel A4", "16");
    expect(screen.getByText(/Precio del pedido: 15,5/)).toBeInTheDocument();
    pulsar("Usarlo");
    expect(valor("Precio de Papel A4")).toBe("15.5");
    escribir("Cantidad de Papel A4", "8");

    pulsar(/^Registrar albarán/);
    expect(await screen.findByText(/lote/i, { selector: ".error, [role=alert]" })).toHaveTextContent("Zumo");
    expect(mandado(post, "/compras/albaranes")).toBeUndefined();
    escribir("Lote de Zumo", "Z-1");
    pulsar("Otro lote");
    escribir("Lote 2 de Zumo", "Z-2");
    escribir("Cantidad del lote 1 de Zumo", "36");
    escribir("Cantidad del lote 2 de Zumo", "24");
    fireEvent.click(screen.getByLabelText("Actualizar los precios del proveedor"));
    pulsar(/^Registrar albarán/);
    await waitFor(() => expect(mandado(post, "/compras/albaranes")).toBeDefined());
    expect(mandado(post, "/compras/albaranes")).toMatchObject({
      actualizarPrecios: false,
      lineas: [{ lineaPedidoId: "lp1", cantidad: 8, precioUnitario: 15.5, descuento: 4 }, { lineaPedidoId: "lp2", cantidad: 60, almacenId: "a2", lotes: [{ codigo: "Z-1", cantidad: 36 }, { codigo: "Z-2", cantidad: 24 }] }],
    });
  });

  it("de varios pedidos: se recuperan las líneas recibidas y la cabecera solo toma lo que coincide", async () => {
    montar("/albaranes-compra/nuevo?proveedor=pr4");
    expect(await screen.findByText(/pedidos pendientes de recibir/)).toHaveTextContent("PC2026/00001");
    pulsar("Recuperar de pedidos");
    const dialogo = screen.getByRole("dialog");
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar todas las líneas del pedido PC2026/00002"));
    fireEvent.click(within(dialogo).getByLabelText(/Seleccionar Papel A4/));
    fireEvent.click(within(dialogo).getByRole("button", { name: /Añadir al albarán/ }));
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect([valor("Cantidad de Papel A4"), valor("Cantidad de Caja 40x30")]).toEqual(["20", "10"]);
    expect(valor("Almacén")).toBe("");
    expect(screen.getByRole("option", { name: "Según pedido" })).toBeInTheDocument();
    pestana("Transporte");
    expect([valor("Portes"), valor("Transportista")]).toEqual(["Pagados", ""]);
    pulsar(/^Registrar albarán/);
    await waitFor(() => expect(mandado(post, "/compras/albaranes")).toMatchObject({ almacenId: null, lineas: [{ lineaPedidoId: "lp1" }, { lineaPedidoId: "lp3" }] }));
  });

  it("los pedidos en otra moneda no se combinan; un pedido ya recibido o un proveedor bloqueado se avisan", async () => {
    const enDolares = pedidoPorRecibir("pc3", "PC2026/00003", [porRecibir("lp9", "Film")], { divisa: "USD", cambio: 1.25 });
    const primero = montar("/albaranes-compra/nuevo?pedidos=pc1,pc3", { "/compras/albaranes/nuevo": paraAlbaranCompra([UNO, enDolares], { aviso: "Cartonajes Norte SL está bloqueado para recepciones: calidad." }) });
    expect(await screen.findByText(/no se pueden combinar/)).toHaveTextContent("euros");
    expect(screen.getByText(/bloqueado para recepciones: calidad/)).toBeInTheDocument();
    expect(valor("Cantidad de Papel A4")).toBe("20");
    expect(screen.queryByLabelText("Cantidad de Film")).not.toBeInTheDocument();
    primero.dispose();
  });

  it("sin ficha basta el nombre del proveedor", async () => {
    montar("/albaranes-compra/nuevo");
    pulsar(/^Registrar albarán/);
    expect(await screen.findByText("Selecciona el proveedor.")).toBeInTheDocument();
    pulsar("Proveedor sin ficha");
    escribir("Nombre del proveedor", "Ferretería Gómez");
    pulsar("Línea sin artículo");
    escribir("Descripción de la línea 1", "Taladro");
    escribir("Precio de Taladro", "0");
    expect(screen.queryByText("Sin precio.")).not.toBeInTheDocument();
    pulsar(/^Registrar albarán/);
    await waitFor(() => expect(mandado(post, "/compras/albaranes")).toMatchObject({ proveedorId: null, proveedorTexto: "Ferretería Gómez", lineas: [{ descripcion: "Taladro", precioUnitario: 0, sinPrecio: false }] }));
  });
});

describe("Ficha del albarán de compra", () => {
  const DEL_PEDIDO = lineaAlbaranCompra("l1", "Zumo", {
    productoId: "p2", unidad: "botella", lineaPedidoId: "lp2", pedidoId: "pc1", pedidoNumero: "PC2026/00001", pendientePedido: 5, precioPedido: 1.2, precioUnitario: 1.35, precioSinConceptos: 1.35, cantidad: 60, pendienteFacturar: 60,
    lotes: [{ codigo: "Z-1", cantidad: 36, caducidad: "2027-05-24" }, { codigo: "Z-2", cantidad: 24, caducidad: null }],
  });

  it("se cambia entero: los lotes que no se tocan viajan sin decir y lo pendiente cuenta lo suyo", async () => {
    abierto({ lineas: [DEL_PEDIDO], pedidos: [{ id: "pc1", numeroCompleto: "PC2026/00001" }] });
    expect(await screen.findByRole("heading", { name: "Albarán de compra AC2026/00001" })).toBeInTheDocument();
    expect(screen.getByText("Sin facturar")).toHaveClass("pill");
    await waitFor(() => expect(screen.getByLabelText("Cantidad de Zumo").closest("td")).toHaveTextContent("Pendiente 65"));
    expect(screen.getByText(/Precio del pedido: 1,2/)).toBeInTheDocument();
    await waitFor(() => expect(valor("Lote 1 de Zumo")).toBe("Z-1"));
    expect(valor("Caducidad del lote 1 de Zumo")).toBe("2027-05-24");
    escribir("Precio de Zumo", "1.4");
    put.mockResolvedValue(albaranCompra({ lineas: [{ ...DEL_PEDIDO, precioUnitario: 1.4, precioSinConceptos: 1.4 }] }));
    pulsar(/^Guardar/);
    await waitFor(() => expect(mandado(put, "/compras/albaranes/ac1")).toMatchObject({ referencia: "ALB-77", conceptos: [], actualizarPrecios: null, lineas: [{ id: "l1", lineaPedidoId: "lp2", cantidad: 60, precioUnitario: 1.4, lotes: null }] }));
    expect(await screen.findByText("Albarán guardado.")).toBeInTheDocument();
  });

  it("se anula o se cierra sin factura con su motivo", async () => {
    abierto({ pedidos: [{ id: "pc1", numeroCompleto: "PC2026/00001" }] });
    await screen.findByRole("heading", { name: /AC2026/ });
    pulsar("Anular");
    expect(screen.getByRole("dialog")).toHaveTextContent("vuelve a quedar pendiente en su pedido");
    escribir("Motivo", "Mercancía equivocada");
    post.mockResolvedValue(albaranCompra({ estado: "Anulado", puedeCambiarse: false, puedeAnularse: false, motivoCierre: "Mercancía equivocada", cerradoEn: "2026-12-11T09:30:00Z" }));
    fireEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: /^Anular/ }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/albaranes/ac1/anular", { motivo: "Mercancía equivocada" }));
    expect(await screen.findByText(/Mercancía equivocada\. La mercancía ha salido del almacén/)).toBeInTheDocument();
    for (const no of ["Anular", "Guardar", "Cerrar sin factura", "Etiquetas"]) expect(screen.queryByRole("button", { name: new RegExp(`^${no}`) })).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Cantidad de Cajas")).not.toBeInTheDocument();
  });

  it("cerrado sin factura se puede volver a abrir", async () => {
    abierto({ estado: "SinFactura", puedeCambiarse: false, motivoCierre: "Muestras", cerradoEn: "2026-12-11T09:30:00Z" });
    expect(await screen.findByText(/Cerrado sin factura el .*Muestras/)).toBeInTheDocument();
    pulsar("Volver a abrir");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/albaranes/ac1/reabrir", {}));
    expect(await screen.findByLabelText("Cantidad de Cajas")).toBeInTheDocument();
  });

  it("facturado en parte solo deja los precios de lo que falta por facturar", async () => {
    const conceptos = [{ id: "c1", concepto: "Portes", calculo: "Importe", valor: 10, destino: "Aparte", importe: 10, codigoIva: "IVA21" }] as unknown as AlbaranCompra["conceptos"];
    abierto({
      estado: "FacturadoParcial", conFactura: true, puedeAnularse: false, gastoIds: ["g1"], conceptos,
      lineas: [lineaAlbaranCompra("l1", "Cajas", { cantidadFacturada: 10, pendienteFacturar: 0 }), lineaAlbaranCompra("l2", "Precinto")],
    }, { "/gastos/g1": { id: "g1", numeroFacturaProveedor: "F-9", fecha: "2026-12-12", total: 146.41, estado: "Registrado" } });
    expect(await screen.findByText(/solo se modifican los precios de las líneas pendientes/)).toBeInTheDocument();
    pestana("Facturas");
    expect(await screen.findByText("F-9")).toBeInTheDocument();
    pestana("Albarán");
    expect(screen.queryByLabelText("Precio de Cajas")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Cantidad de Precinto")).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Añadir artículo" })).not.toBeInTheDocument();
    expect(screen.getByLabelText("Fecha de recepción")).toBeDisabled();
    escribir("Precio de Precinto", "2");
    pulsar(/^Guardar/);
    await waitFor(() => expect(mandado(put, "/compras/albaranes/ac1")).toMatchObject({ conceptos: null, lineas: [{ id: "l1", precioUnitario: 12.1 }, { id: "l2", precioUnitario: 2 }] }));
  });

  it("enseña el coste de entrada, con lo que ha cambiado cada factura", async () => {
    abierto({
      lineas: [lineaAlbaranCompra("l1", "Papel A4", { productoId: "p1", costeEntrada: 13.1 }), lineaAlbaranCompra("l2", "Zumo", { productoId: "p2", costeEntrada: null, sinPrecio: true }), lineaAlbaranCompra("l3", "Montaje", { costeEntrada: 5 })],
      ajustesDeCoste: [{ lineaId: "l1", origen: "Precio", concepto: "Precio de factura", importe: 6, facturaId: "f1", factura: "FC2026/00001" }, { lineaId: "l1", origen: "Imputacion", concepto: "Descarga", importe: 4, facturaId: "f2", factura: "FC2026/00002" }],
    });
    await screen.findByLabelText("Fecha de recepción");
    pestana("Coste de entrada");
    const tabla = await screen.findByRole("table", { name: "Coste de entrada" });
    expect(within(tabla).getByRole("row", { name: /^Papel A4/ })).toHaveTextContent(/121,00.*10,00.*131,00.*13,10/);
    expect(within(tabla).getByRole("row", { name: /^Zumo/ })).toHaveTextContent("Sin precio");
    expect(within(tabla).queryByText("Montaje")).toBeNull();
    const ajustes = screen.getByRole("table", { name: "Ajustes por facturas" });
    expect(within(ajustes).getAllByRole("button").map((b) => b.textContent)).toEqual(["FC2026/00001", "FC2026/00002"]);
    expect(ajustes).toHaveTextContent("Descarga");
  });

  it("se imprime con precios o sin ellos, guardando antes lo que haya cambiado", async () => {
    abierto();
    await screen.findByRole("heading", { name: /AC2026/ });
    pulsar("Imprimir sin precios");
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/compras/albaranes/ac1/pdf?valorado=false"));
    expect(put).not.toHaveBeenCalled();
    escribir("Nº de albarán del proveedor", "ALB-78");
    pulsar("Imprimir");
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/compras/albaranes/ac1/pdf"));
    expect(mandado(put, "/compras/albaranes/ac1")).toMatchObject({ referencia: "ALB-78" });
  });

  it("lo que llega de otro país lleva su transporte internacional y el origen de la mercancía", async () => {
    abierto({ lineas: [DEL_PEDIDO] });
    await screen.findByLabelText("Cantidad de Zumo");
    pestana("Transporte");
    expect(screen.queryByLabelText("Contenedor")).not.toBeInTheDocument();
    pulsar("Añadir transporte internacional");
    escribir("Modalidad de transporte", "1");
    escribir("Contenedor", "CSQU3054384");
    expect(screen.getByText("Dígito de control incorrecto: CSQU3054384.")).toBeInTheDocument();
    escribir("Contenedor", "CSQU 305438-3");
    expect(screen.queryByText(/Dígito de control/)).not.toBeInTheDocument();
    escribir("País de expedición", "MA");
    pestana("Albarán");
    pulsar("Más datos de Zumo");
    expect(valor("País de origen de Zumo")).toBe("");
    escribir("País de origen de Zumo", "TN");
    pulsar(/^Guardar/);
    await waitFor(() => expect(mandado(put, "/compras/albaranes/ac1")).toMatchObject({
      internacional: { modo: "1", contenedor: "CSQU 305438-3", paisExpedicion: "MA", precinto: null, naturaleza: null }, lineas: [{ id: "l1", paisOrigen: "TN" }],
    }));
  });

  it("si el proveedor es de fuera se ofrece sin pedirlo, y vacío no se manda", async () => {
    abierto({ lineas: [DEL_PEDIDO] }, { "/proveedores/pr4": { ...NORTE, pais: "FR", regimenIva: "Intracomunitario" } });
    await screen.findByLabelText("Cantidad de Zumo");
    pestana("Transporte");
    expect(await screen.findByRole("option", { name: "Según proveedor (Francia)" })).toBeInTheDocument();
    expect(valor("Naturaleza de la transacción")).toBe("11");
    escribir("Bultos", "4");
    pulsar(/^Guardar/);
    await waitFor(() => expect(mandado(put, "/compras/albaranes/ac1")).toMatchObject({ bultos: 4, internacional: null, lineas: [{ paisOrigen: "" }] }));
  });

  it("quien solo consulta lo lee entero, con los lotes y su transporte", async () => {
    permisos.sin = "compra.gestionar";
    abierto({
      lineas: [{ ...DEL_PEDIDO, paisOrigen: "TN" }], transportistaId: "tr1", transportistaNombre: "Logística Norte", matricula: "4821 LKM", bultos: 7, pesoKg: 74.5,
      internacional: { modo: "4", contenedor: null, precinto: null, medio: "IB6166", conocimiento: "075-41872236", lugarCarga: null, lugarDescarga: null, paisExpedicion: "MA", naturaleza: "21" },
    });
    expect(await screen.findByRole("table", { name: "Líneas" })).toHaveTextContent("Z-1");
    expect(screen.getByRole("table", { name: "Líneas" })).toHaveTextContent("Origen: Túnez");
    for (const no of ["Anular", "Guardar", "Cerrar sin factura"]) expect(screen.queryByRole("button", { name: new RegExp(`^${no}`) })).not.toBeInTheDocument();
    pestana("Transporte");
    expect(screen.getByRole("tabpanel")).toHaveTextContent("4821 LKM");
    for (const dato of ["74,5 kg", "Aéreo", "IB6166", "075-41872236", "Marruecos", "21 · Devolución de mercancías"]) expect(screen.getByRole("tabpanel")).toHaveTextContent(dato);
  });
});

describe("Del pedido al albarán", () => {
  it("la ficha del pedido y la lista abren un albarán con lo pendiente, si es de un solo proveedor", async () => {
    const [uno, dos, tres] = [pedidoCompra({ proveedorId: "pr4" }), pedidoCompra({ id: "pc2", numeroCompleto: "PC2026/00002", proveedorId: "pr4" }), pedidoCompra({ id: "pc3", numeroCompleto: "PC2026/00003", proveedorId: "pr9" })];
    const router = montar("/pedidos-compra", { ...rutasDePedidos(uno, dos, tres), "/compras/pedidos/lista": { hayMas: false, pedidos: [uno, dos, tres].map((p) => resumenCompra(p)) } });
    for (const n of ["PC2026/00001", "PC2026/00002", "PC2026/00003"]) fireEvent.click(await screen.findByLabelText(`Seleccionar ${n}`));
    const barra = screen.getByRole("toolbar", { name: "Con los pedidos seleccionados" });
    expect(within(barra).queryByRole("button", { name: "Nuevo albarán" })).not.toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Seleccionar PC2026/00003"));
    fireEvent.click(within(barra).getByRole("button", { name: "Nuevo albarán" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/albaranes-compra/nuevo?pedidos=pc1,pc2"));
    expect(await screen.findByLabelText("Cantidad de Caja 40x30")).toBeInTheDocument();
  });
});
