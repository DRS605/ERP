// V2d2 en React: los documentos de venta en la moneda del cliente, con su cambio, y lo que son en euros.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { ApiError } from "../lib/api";
import type { ResumenAlbaran } from "../lib/albaranesVenta";
import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import { hoyIso } from "../lib/hoy";
import { FacturarAlbaranes } from "../components/FacturarAlbaranes";
import { Facturas } from "./Facturas";
import { PedidosVenta } from "./PedidosVenta";

const DIVISAS = [
  { codigo: "EUR", nombre: "Euro", decimales: 2, ultimo: null, cambios: 0 }, { codigo: "GBP", nombre: "Libra esterlina", decimales: 2, ultimo: null, cambios: 0 },
  { codigo: "JPY", nombre: "Yen japonés", decimales: 0, ultimo: { id: "2", fecha: "2026-12-01", porEuro: 160, tasaEur: 0.00625 }, cambios: 1 },
  { codigo: "USD", nombre: "Dólar estadounidense", decimales: 2, ultimo: { id: "1", fecha: "2026-12-01", porEuro: 1.1, tasaEur: 0.909090909 }, cambios: 1 },
];
const NARANJA = { id: "nar", referencia: "N-1", nombre: "Naranja", precioUnitario: 3.5, codigoIva: "IVA4", controlarStock: true, seguimiento: "Lote", unidad: null };
const oferta = (n: number, mas: object) => ({
  id: `q${n}`, tipo: "Presupuesto", numeroCompleto: `P2026/00000${n}`, fecha: "2026-12-01", validez: "2099-01-01", total: 40, comercialId: null, almacenId: null, direccionEnvio: null, incoterm: null, transportistaId: null, portes: "NoAplica",
  centroCosteId: null, formaPagoId: null, observaciones: null, referencia: null, notasInternas: null, cargos: [],
  lineas: [{ id: `o${n}`, productoId: "nar", descripcion: `Naranja ${n}`, cantidad: 10, cantidadServida: 0, pendienteServir: 10, precioUnitario: 4, porcentajeDescuento: 0, codigoIva: "IVA4", referenciaCliente: null, esKit: false }], ...mas,
});
const FACTURA = facturaDePrueba({
  divisa: "USD", cambio: 1.1, cambioPactado: true, enDivisa: { base: 110, iva: 23.1, recargo: 0, retencion: 0, total: 133.1 },
  impuestos: [{ porcentajeIva: 21, base: 100, cuotaIva: 21, porcentajeRecargo: 0, cuotaRecargo: 0, esIgic: false }], impuestosDivisa: [{ porcentajeIva: 21, base: 110, cuotaIva: 23.1, porcentajeRecargo: 0, cuotaRecargo: 0, esIgic: false }],
  lineas: [{ productoId: null, codigoIva: "IVA21", descripcion: "Portes", cantidad: 1, precioUnitario: 100, porcentajeDescuento: 0, porcentajeIva: 21, base: 100, precioDivisa: 110, baseDivisa: 110 }],
  vencimientos: [{ numero: 1, fecha: "2099-12-31", importe: 121, importeDivisa: 133.1 }], formaPagoId: "fp1", formaPagoNombre: "Transferencia",
});

let datos: Record<string, unknown>;
const BASE = (): Record<string, unknown> => ({
  "/divisas/cambios": DIVISAS, "/divisas/USD/cambio": { divisa: "USD", fecha: "2026-12-01", tasaEur: 0.909090909, porEuro: 1.1 },
  "/pedidos-venta/nuevo": { propuesta: { comercialId: null, transportistaId: null, incoterm: null, portes: "NoAplica", observaciones: null, formaPago: null, proximoReparto: null }, abiertos: [] },
  "/clientes/buscar": { elementos: [{ id: "c1", sujetoId: "s1", codigo: "1", nombre: "Trading Inc" }] }, "/clientes/c1": { id: "c1", sujetoId: "s1", codigo: "1", nombre: "Trading Inc", divisa: "USD" },
  "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA 21%", porcentaje: 21, activo: true }, { codigo: "IVA4", nombre: "IVA 4%", porcentaje: 4, activo: true }],
  "/productos/buscar": { elementos: [NARANJA] }, "/productos/nar": NARANJA, "/inventario/disponibilidad/nar": { fisicoTotal: 80, reservadoTotal: 0, disponibleTotal: 80, porAlmacen: [] },
  "/facturas/lista": { hayMas: false, facturas: [facturaEnLista({ divisa: "USD", totalDivisa: 133.1 })] }, "/facturas/f1": FACTURA, "/formas-pago": [{ id: "fp1", nombre: "Transferencia", activo: true }],
  "/facturas/f1/cobro": { total: 121, cobrado: 0, pendiente: 121, pendienteDivisa: 133.1, situacion: "PorCobrar", cobros: [], vencimientos: [{ numero: 1, fecha: "2099-12-31", importe: 121, pendiente: 121, pendienteDivisa: 133.1, vencido: false, remesaId: null, remesaNumero: null, remesaCobrada: false }] },
});
/** Los precios que da el servidor: 3,85 USD la naranja, o 3,5 €. */
const precios = (c: { divisa?: string; lineas: { productoId: string }[] }) => c.lineas.map(({ productoId }) => {
  const precio = c.divisa ? 3.85 : 3.5;
  return { productoId, precio, precioSinDescuento: precio, descuentoPorcentaje: 0, precioConIva: precio, origen: "Ficha", tarifaId: null, tarifaNombre: null, ambito: null, cantidadDesde: 0, hasta: null, permiteCambiar: true, faltaCambio: null };
});
beforeEach(() => {
  [get, post, put, archivo].forEach((f) => f.mockReset());
  permisos.sin = "";
  datos = BASE();
  get.mockImplementation((r: string) => {
    const ruta = r.split("?")[0];
    if (/^\/divisas\/(?!USD|cambios)/.test(ruta)) return Promise.reject(new ApiError("No hay ningún cambio.", 404, "divisa.sin_tasa"));
    return Promise.resolve(datos[ruta] ?? []);
  });
  post.mockImplementation((r: string, c: never) => (r === "/pedidos-venta" ? new Promise(() => undefined) : Promise.resolve(r === "/precios-venta" ? precios(c) : {})));
  put.mockResolvedValue({});
});
function montar(ruta: string, mas: Record<string, unknown> = {}) {
  Object.assign(datos, mas);
  const router = createMemoryRouter([{ path: "/pedidos-venta/:id?", element: <PedidosVenta /> }, { path: "/facturas/:id?", element: <Facturas /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
}
const liso = (t: string | null) => (t ?? "").replace(/\u00a0/g, " ");
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const pulsar = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));
const mandado = (metodo: typeof post, ruta: string) => metodo.mock.calls.filter((c) => c[0] === ruta).pop()?.[1];
async function nuevoPedido(mas: Record<string, unknown> = {}) {
  montar("/pedidos-venta/nuevo?cliente=c1", mas);
  await screen.findByLabelText("Vía de recepción");
}
async function conNaranja() {
  escribir("Añadir un artículo", "nar");
  fireEvent.mouseDown(await screen.findByRole("option", { name: /Naranja/ }));
  await screen.findByLabelText("Precio de Naranja");
}

describe("Un pedido en la moneda del cliente", () => {
  it("empieza en la suya, con los precios y los importes en ella y lo que es en euros", async () => {
    await nuevoPedido();
    await waitFor(() => expect(screen.getByLabelText("Divisa")).toHaveValue("USD"));
    // Primero las que ya tienen algún cambio; las que no tienen céntimos no se pueden elegir.
    expect(within(screen.getByLabelText("Divisa")).getAllByRole("option").map((o) => o.textContent)).toEqual(["EUR · Euro", "USD · Dólar estadounidense", "GBP · Libra esterlina"]);
    expect(await screen.findByText((t) => liso(t) === "Cambio del 01/12/2026: 1 € = 1,1000 USD")).toBeInTheDocument();
    await conNaranja();
    await waitFor(() => expect(screen.getByLabelText("Precio de Naranja")).toHaveValue(3.85));
    await waitFor(() => expect(mandado(post, "/precios-venta")).toMatchObject({ divisa: "USD", cambio: 1.1 }));
    escribir("Cantidad de Naranja", "10");
    await waitFor(() => expect(liso(screen.getByLabelText("Precio de Naranja").closest("tr")!.textContent)).toContain("38,50 USD"));
    // 38,50 más el 4 % son 40,04 USD.
    expect(screen.getByText((_, e) => e?.className === "nota-totales" && liso(e.textContent) === "Contravalor estimado: 36,40 € (1 € = 1,1000 USD)")).toBeInTheDocument();
    pulsar("Guardar en borrador");
    await waitFor(() => expect(mandado(post, "/pedidos-venta")).toMatchObject({ divisa: "USD", cambio: 0 }));
  });

  it("el cambio acordado manda sobre el del día, y al quitarlo vuelve el del día", async () => {
    await nuevoPedido();
    await conNaranja();
    escribir("Cambio acordado, USD por 1 €", "1.25");
    await waitFor(() => expect(mandado(post, "/precios-venta")).toMatchObject({ divisa: "USD", cambio: 1.25 }));
    escribir("Cambio acordado, USD por 1 €", "");
    await waitFor(() => expect(mandado(post, "/precios-venta")).toMatchObject({ divisa: "USD", cambio: 1.1 }));
    escribir("Cambio acordado, USD por 1 €", "1.25");
    pulsar("Guardar en borrador");
    await waitFor(() => expect(mandado(post, "/pedidos-venta")).toMatchObject({ divisa: "USD", cambio: 1.25 }));
  });

  it("sin ningún cambio lo dice, y lo pone quien puede", async () => {
    await nuevoPedido();
    fireEvent.change(screen.getByLabelText("Divisa"), { target: { value: "GBP" } });
    expect(await screen.findByRole("alert")).toHaveTextContent("Sin tipo de cambio para esa fecha. Registrar tipo de cambio");
    pulsar("Registrar tipo de cambio");
    const dialogo = await screen.findByRole("dialog");
    expect(within(dialogo).getByLabelText("Fecha")).toHaveValue(hoyIso());
    fireEvent.change(within(dialogo).getByLabelText("GBP por 1 €"), { target: { value: "0.85" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/tipos-cambio")).toMatchObject({ divisa: "GBP", fecha: hoyIso(), porEuro: 0.85 }));
  });

  it("quien no lleva los ajustes ve que falta, pero no lo pone", async () => {
    permisos.sin = "empresa.ajustes";
    await nuevoPedido();
    fireEvent.change(screen.getByLabelText("Divisa"), { target: { value: "GBP" } });
    expect(await screen.findByRole("alert")).toHaveTextContent(/^Sin tipo de cambio para esa fecha\.$/);
  });

  it("lo que se recupera va en su moneda, y no se junta con lo de otra", async () => {
    await nuevoPedido({ "/pedidos-venta/nuevo": { ...(BASE()["/pedidos-venta/nuevo"] as object), documentos: [oferta(1, {}), oferta(2, { divisa: "GBP", cambio: 0.9, cambioPactado: true })] } });
    pulsar("Recuperar de sus presupuestos (2)");
    const dialogo = await screen.findByRole("dialog");
    expect(liso(dialogo.textContent)).toMatch(/4,00 €.*4,00 GBP/);
    const [euros, libras] = within(dialogo).getAllByRole("checkbox", { name: /Naranja/ });
    [euros, libras].forEach((x) => fireEvent.click(x));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al pedido" }));
    expect(await within(dialogo).findByText("Los documentos seleccionados en euros y en GBP no se pueden combinar.")).toBeInTheDocument();
    fireEvent.click(euros);
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir al pedido" }));
    await waitFor(() => expect(screen.getByLabelText("Divisa")).toHaveValue("GBP"));
    expect(screen.getByLabelText("Divisa")).toBeDisabled();
    expect(screen.getByLabelText("Cambio acordado, GBP por 1 €")).toHaveValue(0.9);
    expect(screen.getByLabelText("Precio de Naranja 2")).toHaveValue(4);
    pulsar("Recuperar de sus presupuestos (2)");
    expect(await screen.findByText("Documento en euros y líneas recuperadas en GBP: no se pueden combinar.")).toBeInTheDocument();
  });
});

describe("Una factura en otra moneda", () => {
  it("se ve en la suya, con lo que se declara en euros", async () => {
    montar("/facturas/f1");
    await screen.findByRole("heading", { name: "Factura FA2026/000001" });
    const texto = liso(document.body.textContent);
    expect(texto).toContain("USD · 1 € = 1,1000 USD, acordado con el cliente");
    expect(texto).toMatch(/Base imponible110,00 USD.*IVA 21 %23,10 USD.*Total133,10 USD/);
    expect(texto).toContain("Contravalor: 121,00 € (1 € = 1,1000 USD)");
  });

  it("sus vencimientos y lo que falta por cobrar van en su moneda", async () => {
    montar("/facturas/f1");
    fireEvent.click(await screen.findByRole("tab", { name: "Vencimientos y cobros" }));
    expect(await screen.findByLabelText("Importe del vencimiento 1")).toHaveValue(133.1);
    expect(screen.getByRole("columnheader", { name: "Importe, USD" })).toBeInTheDocument();
    expect(liso(document.body.textContent)).toContain("Pendiente: 133,10 USD");
    escribir("Importe del vencimiento 1", "100");
    expect(liso(screen.getByRole("alert").textContent)).toBe("Faltan 33,10 USD por repartir.");
    pulsar("+ Añadir un vencimiento");
    escribir("Fecha del vencimiento 2", "2100-01-31");
    pulsar("Guardar");
    await waitFor(() => expect(mandado(put, "/facturas/f1/gestion")).toMatchObject({ vencimientos: [{ fecha: "2099-12-31", importe: 100 }, { fecha: "2100-01-31", importe: 33.1 }] }));
  });

  it("en la lista cuenta en euros, con lo que es en su moneda debajo", async () => {
    montar("/facturas");
    const fila = (await screen.findByText("FA2026/000001")).closest("tr")!;
    expect(liso(fila.textContent)).toContain("121,00 €133,10 USD");
  });
});

describe("Facturar albaranes de otra moneda", () => {
  const albaran = (n: number, mas: Partial<ResumenAlbaran> = {}) => ({ id: `v${n}`, numeroCompleto: String(n), fecha: hoyIso(), clienteId: "c1", clienteNombre: "Trading Inc", referencia: null, estado: "PendienteFacturar", base: 100, basePendiente: 100, pedidos: [], facturas: [], ...mas }) as unknown as ResumenAlbaran;
  const abrir = (...albaranes: ResumenAlbaran[]) => render(<ProveedorToast><FacturarAlbaranes albaranes={albaranes} riesgo={{ guardar: async (f: (forzar: boolean) => Promise<unknown>) => f(false), dialogo: null } as never} onCerrar={vi.fn()} onHechas={vi.fn()} /></ProveedorToast>);

  it("se ve lo que falta en la suya", async () => {
    abrir(albaran(1, { divisa: "USD", baseDivisa: 110, basePendienteDivisa: 55, basePendiente: 50 }));
    const tabla = await screen.findByRole("table", { name: "Albaranes incluidos" });
    expect(liso(tabla.textContent)).toMatch(/55,00 USD.*Base imponible55,00 USD/);
    expect(screen.getByText("La factura se emite en USD, como sus albaranes.")).toBeInTheDocument();
  });

  it("si van en varias se ven en euros", async () => {
    abrir(albaran(1), albaran(2, { divisa: "USD", baseDivisa: 110, basePendienteDivisa: 55, basePendiente: 50 }));
    const tabla = await screen.findByRole("table", { name: "Albaranes incluidos" });
    expect(liso(tabla.textContent)).toMatch(/100,00 €.*50,00 €.*Base imponible150,00 €/);
  });
});
