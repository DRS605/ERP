// C4 en React: la factura de compra a página completa (lista, alta y ficha), con lo que tiene por facturar el proveedor, sus impuestos, vencimientos, pagos, asiento y documentos.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";
import { hoyIso } from "../lib/hoy";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.sin.includes(p), token: "t", usuario: null, empresa: null } }));

import {
  conceptoDeAcreedor, documentoPorFacturar, facturaCompra, facturaCompraAbierta, facturaCompraEnLista, lineaFacturaCompra, lineaParaFactura, lineaPorFacturarse, lineasParaFactura, pagosDeFacturaCompra, paraFacturaCompra, rutasDeFacturasCompra,
} from "../lib/facturasCompra.fixture";
import type { FacturaCompra } from "../lib/facturasCompra";
import { apartarConceptos } from "../lib/conceptosAcreedor";
import { albaranCompra, resumenAlbaranCompra, rutasDeAlbaranesCompra } from "../lib/albaranesCompra.fixture";
import { lineaCompra, pedidoCompra, rutasDePedidos } from "../lib/pedidosCompra.fixture";
import { AlbaranesCompra } from "./AlbaranesCompra";
import { FacturasCompra } from "./FacturasCompra";
import { PedidosCompra } from "./PedidosCompra";

const PAPEL = { id: "p1", referencia: "PAP", nombre: "Papel A4", precioCompra: 4, seCompra: true, codigoIva: "IVA21", unidad: "paquete" };
const NORTE = { id: "pr4", sujetoId: "s4", codigo: "4", nombre: "Cartonajes Norte SL", regimenIva: "General", codigoIvaDefecto: null, divisa: null, porcentajeIrpfDefecto: 0 };
const ARRENDADOR = { ...NORTE, id: "pr1", codigo: "1", nombre: "Inmuebles Centro SL", porcentajeIrpfDefecto: 19, claveRetencion: "ARR" };
const AGRICULTOR = { ...NORTE, id: "pa", codigo: "7", nombre: "Joaquín Pérez Lloret", regimenIva: "Agricultura", codigoIvaDefecto: "REAGP12", porcentajeIrpfDefecto: 2, claveRetencion: "H01" };
const ALBARAN = documentoPorFacturar("ac1", "AC2026/00001", [lineaPorFacturarse("la1", "Cajas", { pedido: "PC2026/00009" }), lineaPorFacturarse("la2", "Precinto", { cantidad: 6, pendiente: 4, precioUnitario: 2, importe: 8, sinPrecio: true })], { referencia: "ALB-77" });
const PEDIDO = documentoPorFacturar("pc1", "PC2026/00001", [lineaPorFacturarse("lp1", "Palés", { cantidad: 3, pendiente: 3, precioUnitario: 9, importe: 27 })]);
const EN_DOLARES = documentoPorFacturar("pc2", "PC2026/00002", [lineaPorFacturarse("lp2", "Film")], { divisa: "USD" });
const CENTROS = [{ id: "c1", codigo: "CC01", nombre: "Taller", activo: true }];

let datos: Record<string, unknown>;
const BASE = (): Record<string, unknown> => ({
  ...rutasDeFacturasCompra(facturaCompra()), "/compras/facturas/nueva": paraFacturaCompra(), "/proveedores/buscar": { elementos: [NORTE, ARRENDADOR, AGRICULTOR] }, "/proveedores/pr4": NORTE, "/proveedores/pr1": ARRENDADOR, "/proveedores/pa": AGRICULTOR,
  "/formas-pago": [{ id: "fp1", codigo: "01", nombre: "Giro 30 días", medio: "Giro", activo: true }, { id: "fp2", codigo: "02", nombre: "Contado", medio: "Efectivo", activo: true }], "/centros-coste": CENTROS,
  "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4 }, { codigo: "INTRA", nombre: "Adquisición intracomunitaria", porcentaje: 0 }],
  "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, clase: "Ordinario", activo: true }],
  "/impuestos/claves-retencion": [{ codigo: "ARR", nombre: "Arrendamiento de inmuebles", modelo: "115" }, { codigo: "H01", nombre: "Agrícolas", modelo: "111" }],
  "/divisas": [{ codigo: "EUR", nombre: "Euro", simbolo: "€", ultimo: null }, { codigo: "USD", nombre: "Dólar estadounidense", simbolo: "USD", ultimo: { porEuro: 1.25, fecha: "2026-12-01" } }],
  "/productos/buscar": { elementos: [PAPEL] }, "/productos/p1": PAPEL, "/compras/precio": { precio: 4, descuento: 0, descuento2: 0, unidad: null, factor: 1, origen: "Ficha", divisa: null, faltaCambio: false },
  "/empresas/actual": { regimenIva: "General" }, "/contabilidad/cuentas-articulo": [{ codigo: "624", nombre: "Transportes", enPlan: true }, { codigo: "621", nombre: "Arrendamientos y cánones", enPlan: true }],
});
/** Lo que calcula el servidor: la base y el 21 % de lo que se le manda. */
let calculada: (cuerpo: { factura: Record<string, unknown> & { lineas: { descripcion: string; cantidad: number; precioUnitario: number; codigoIva: string | null }[] } }) => { factura: FacturaCompra; avisos: string[] };
const calcular: typeof calculada = ({ factura }) => {
  const lineas = factura.lineas.map((l, i) => lineaFacturaCompra(`c${i}`, l.descripcion, { cantidad: l.cantidad, precioUnitario: l.precioUnitario, importe: l.cantidad * l.precioUnitario, base: l.cantidad * l.precioUnitario, codigoIva: l.codigoIva ?? "IVA21" }));
  const base = lineas.reduce((t, l) => t + l.base, 0), irpf = Number(factura.porcentajeIrpf ?? 0), cuota = Math.round(base * 21) / 100, retencion = Math.round(base * irpf) / 100;
  const total = Math.round((base + cuota - retencion) * 100) / 100;
  return {
    avisos: [],
    factura: facturaCompra({
      lineas, baseImponible: base, cuotaIva: cuota, porcentajeIrpf: irpf, retencionIrpf: retencion, total, vencimientos: [{ numero: 1, fecha: "2027-01-24", importe: total }],
      desglose: [{ codigoIva: "IVA21", porcentajeIva: 21, porcentajeRecargo: 0, operacion: "Interior", porcentajeDeducible: 100, base, cuota, recargo: 0, cuotaDeducible: cuota }],
    }),
  };
};
let recuperadas = lineasParaFactura([]);

function montar(ruta = "/facturas-compra", mas: Record<string, unknown> = {}) {
  datos = { ...BASE(), ...mas };
  const router = createMemoryRouter([
    { path: "/facturas-compra/:id?", element: <FacturasCompra /> }, { path: "/pedidos-compra/:id?", element: <PedidosCompra /> }, { path: "/albaranes-compra/:id?", element: <AlbaranesCompra /> }, { path: "*", element: <p>otra pantalla</p> },
  ], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const abierta = (f: Partial<FacturaCompra> = {}, mas: Record<string, unknown> = {}) => montar("/facturas-compra/f1", { ...rutasDeFacturasCompra(facturaCompra(f)), ...mas });
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  permisos.sin = [];
  calculada = calcular;
  recuperadas = lineasParaFactura([]);
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string, cuerpo: never) => Promise.resolve(r === "/compras/facturas/calcular" ? calculada(cuerpo) : r === "/compras/facturas/lineas" ? recuperadas : r.endsWith("/adjuntos") ? [] : facturaCompra()));
  put.mockImplementation(() => Promise.resolve(facturaCompra()));
  del.mockResolvedValue([]);
  archivo.mockResolvedValue(new Blob(["%PDF"]));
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
type Mandado = Record<string, unknown> & { lineas: Record<string, unknown>[] };
/** Lo último que se ha mandado a una dirección. */
const mandado = (f: typeof post, ruta: string) => f.mock.calls.filter(([r]) => r === ruta).slice(-1)[0]?.[1] as Mandado;
const conProveedor = async (nombre: RegExp) => { await elegir("Proveedor o acreedor", "a", nombre); await screen.findByLabelText("Fecha de registro"); };

describe("Lista de facturas de compra", () => {
  it("filtra en el servidor, dice en qué está cada una y no suma lo anulado", async () => {
    const [uno, dos, tres] = [facturaCompra(), facturaCompra({ id: "f2", numeroCompleto: "FC2026/00002", estado: "Anulado" }), facturaCompra({ id: "f3", numeroCompleto: "FC2026/00003", documentoExpedido: "ReciboCompensacion", numeroFacturaProveedor: "RC2026/000001" })];
    montar("/facturas-compra", { "/compras/facturas": { hayMas: true, facturas: [facturaCompraEnLista(uno, { pagado: 46.41, pendiente: 100, adjuntos: 2 }), facturaCompraEnLista(dos, { total: 900 }), facturaCompraEnLista(tres, { situacion: "Vencida" })] } });
    const fila = (await screen.findByText("FC2026/00001")).closest("tr")!;
    for (const x of ["F-900", "Pagada en parte", "09/01/2027", "100,00"]) expect(fila).toHaveTextContent(x);
    expect(screen.getByText("FC2026/00002").closest("tr")!.querySelector("s")).toHaveTextContent("900,00");
    expect(screen.getByText("FC2026/00003").closest("tr")).toHaveTextContent("Recibo de compensación. Pendiente de la firma del titular");
    expect(screen.getByRole("row", { name: /^Totales/ })).toHaveTextContent("292,82");
    expect(screen.getByRole("note")).toHaveTextContent("Demasiados resultados");
    fireEvent.change(screen.getByLabelText("Situación"), { target: { value: "Vencida" } });
    fireEvent.change(screen.getByLabelText("Documento"), { target: { value: "sinFirmar" } });
    escribir("Buscar facturas", "F-9");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/facturas?texto=F-9&situacion=Vencida&sinFirmar=true"));
  });

  it("quien solo consulta ni registra ni cambia", async () => {
    permisos.sin = ["gasto.gestionar", "pago.registrar"];
    const router = montar();
    fireEvent.click(await screen.findByText("FC2026/00001"));
    await screen.findByRole("tab", { name: "Contabilidad" });
    expect(router.state.location.pathname).toBe("/facturas-compra/f1");
    for (const x of ["Guardar", "Anular"]) expect(screen.queryByRole("button", { name: x })).toBeNull();
    expect(screen.getByRole("table", { name: "Líneas" })).toHaveTextContent("Cajas");
    pestana("Vencimientos y pagos");
    expect(screen.queryByRole("button", { name: "Registrar pago" })).toBeNull();
  });
});

describe("Factura de compra nueva", () => {
  it("con el proveedor llegan sus condiciones, y se registra con su número, su retención, su centro y sus documentos", async () => {
    const router = montar("/facturas-compra/nuevo", { "/compras/facturas/nueva": paraFacturaCompra({ proveedorId: "pr1", porcentajeIrpf: 19, claveRetencion: "ARR" }) });
    await screen.findByLabelText("Proveedor o acreedor");
    await conProveedor(/Inmuebles/);
    expect(screen.getByRole("option", { name: "Según proveedor · Giro 30 días" })).toBeInTheDocument();
    expect(valor("Retención de IRPF, %")).toBe("19");
    escribir("Nº de factura del proveedor", "ALQ-3");
    escribir("Fecha de la factura", "2026-12-01");
    escribir("Descripción de la línea 1", "Alquiler de diciembre");
    escribir("Precio de Alquiler de diciembre", "400");
    escribir("Centro de coste", "c1");
    escribir("Forma de pago", "fp2");
    await waitFor(() => expect(mandado(post, "/compras/facturas/calcular")).toMatchObject({ facturaId: null, factura: { proveedorId: "pr1", porcentajeIrpf: null, vencimientos: null, totalFactura: null, lineas: [{ descripcion: "Alquiler de diciembre", cantidad: 1, precioUnitario: 400 }] } }));
    // Su cuenta y lo que se deduce de esa línea.
    pulsar("Contabilización de Alquiler de diciembre");
    escribir("Cuenta contable de Alquiler de diciembre", "621");
    expect(await screen.findByText(/Arrendamientos y cánones/, { selector: "span, p, div" })).toBeInTheDocument();
    pestana("Documentos");
    fireEvent.change(document.querySelector("input[type=file]")!, { target: { files: [new File(["%PDF-1.4"], "alquiler.pdf", { type: "application/pdf" })] } });
    expect(screen.getByRole("list", { name: "Documentos por subir" })).toHaveTextContent("alquiler.pdf");
    pestana("Notas");
    escribir("Notas internas", "Sube en enero");
    pulsar(/^Registrar factura/);
    await waitFor(() => expect(mandado(post, "/compras/facturas")).toMatchObject({
      proveedorId: "pr1", numeroFacturaProveedor: "ALQ-3", fechaFactura: "2026-12-01", centroCosteId: "c1", formaPagoId: "fp2", notasInternas: "Sube en enero", vencimientos: null, lineas: [{ cuenta: "621", porcentajeDeducible: null }],
    }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/facturas/f1/adjuntos", { nombre: "alquiler.pdf", contenido: expect.stringContaining("base64,") }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas-compra/f1"));
    expect(screen.getByText("Factura FC2026/00001 registrada.")).toBeInTheDocument();
  });

  it("recupera líneas de varios albaranes y pedidos; lo que va en otra moneda, no", async () => {
    recuperadas = lineasParaFactura([
      lineaParaFactura("Cajas", "AC2026/00001", { cantidad: 6, importe: 72.6, lineaAlbaranId: "la1" }), lineaParaFactura("Palés", "PC2026/00001", { cantidad: 3, precioUnitario: 9, importe: 27, lineaPedidoId: "lp1" }),
      lineaParaFactura("Portes", "AC2026/00001", { cantidad: 1, precioUnitario: 40, importe: 40, conceptoId: "k1", fijo: true, cuenta: "624" }),
    ], { centroCosteId: "c1", formaPago: { id: "fp2", nombre: "Contado" } });
    montar("/facturas-compra/nuevo?proveedor=pr4", { "/compras/facturas/nueva": paraFacturaCompra({ albaranes: [ALBARAN], pedidos: [PEDIDO, EN_DOLARES] }) });
    expect(await screen.findByText(/Albarán pendiente de facturar/)).toHaveTextContent("AC2026/00001");
    pulsar("Recuperar pendiente");
    let dialogo = await screen.findByRole("dialog");
    expect(within(dialogo).getByRole("row", { name: /Precinto/ })).toHaveTextContent("Sin precio");
    fireEvent.change(within(dialogo).getByLabelText("Cantidad facturada de Cajas"), { target: { value: "6" } });
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar Palés"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir a la factura" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/facturas/lineas", { lineas: [{ lineaAlbaranId: "la1", cantidad: 6 }, { lineaPedidoId: "lp1", cantidad: 3 }] }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(valor("Cantidad de Cajas")).toBe("6");
    expect(screen.getAllByRole("button", { name: "AC2026/00001" })).toHaveLength(2);
    expect(valor("Cuenta contable de Portes")).toBe("624");
    expect(screen.getByLabelText("Centro de coste", { selector: "#dv_centro" })).toHaveValue("c1");
    expect(valor("Forma de pago")).toBe("fp2");
    // Ya está en la factura: queda lo que no se ha traído, y no se junta con un pedido en otra moneda.
    pulsar("Recuperar pendiente");
    dialogo = await screen.findByRole("dialog");
    expect((within(dialogo).getByLabelText("Cantidad facturada de Cajas") as HTMLInputElement).value).toBe("4");
    expect(within(dialogo).queryByText("Palés")).toBeNull();
    expect(within(dialogo).queryByLabelText("Seleccionar Film")).toBeNull();
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar Cajas"));
    recuperadas = lineasParaFactura([lineaParaFactura("Cajas", "AC2026/00001", { cantidad: 4, importe: 48.4, lineaAlbaranId: "la1" }), lineaParaFactura("Portes", "AC2026/00001", { cantidad: 1, precioUnitario: 40, importe: 40, conceptoId: "k1", fijo: true })]);
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir a la factura" }));
    await waitFor(() => expect(screen.getAllByLabelText("Cantidad de Cajas")).toHaveLength(2));
    // Un concepto de importe fijo se factura una sola vez.
    expect(screen.getAllByRole("row", { name: /Portes|AC2026/ }).filter((x) => x.textContent?.includes("40,00"))).toHaveLength(1);
    pulsar(/^Registrar factura/);
    await waitFor(() => expect(mandado(post, "/compras/facturas").lineas.map((l) => [l.lineaAlbaranId, l.lineaPedidoId, l.conceptoId, l.cantidad])).toEqual([["la1", null, null, 6], [null, "lp1", null, 3], [null, null, "k1", 1], ["la1", null, null, 4]]));
  });

  it("lo recibido sin precio se valora con el de la factura", async () => {
    recuperadas = lineasParaFactura([lineaParaFactura("Precinto", "AC2026/00001", { cantidad: 4, precioUnitario: 0, importe: 0, lineaAlbaranId: "la2", sinPrecio: true })]);
    montar("/facturas-compra/nuevo?proveedor=pr4&albaranes=ac1", { "/compras/facturas/nueva": paraFacturaCompra({ albaranes: [ALBARAN] }) });
    expect(await screen.findByLabelText("Precio de Precinto")).toHaveValue(null);
    expect(screen.getByText("Albarán sin precio.")).toBeInTheDocument();
    escribir("Nº de factura del proveedor", "F-5");
    pulsar(/^Registrar factura/);
    expect(await screen.findByText("Línea 1: indica el precio de «Precinto».")).toBeInTheDocument();
    escribir("Precio de Precinto", "1.8");
    expect(screen.queryByText("Albarán sin precio.")).toBeNull();
    pulsar(/^Registrar factura/);
    await waitFor(() => expect(mandado(post, "/compras/facturas").lineas).toMatchObject([{ lineaAlbaranId: "la2", cantidad: 4, precioUnitario: 1.8, imputa: null }]));
  });

  it("un gasto suelto se imputa al coste de los albaranes que se seleccionen", async () => {
    const albaranes = [["ac1", "AC2026/00001"], ["ac2", "AC2026/00002"], ["ac3", "AC2026/00003"]].map(([id, numeroCompleto], i) => resumenAlbaranCompra(albaranCompra({ id, numeroCompleto, estado: i === 2 ? "Anulado" : "PendienteFacturar" })));
    recuperadas = lineasParaFactura([lineaParaFactura("Cajas", "AC2026/00002", { cantidad: 6, importe: 72.6, lineaAlbaranId: "la9" })]);
    montar("/facturas-compra/nuevo?proveedor=pr4&albaranes=ac2", {
      "/compras/facturas/nueva": paraFacturaCompra({ albaranes: [documentoPorFacturar("ac2", "AC2026/00002", [lineaPorFacturarse("la9", "Cajas")])] }), "/compras/albaranes": { albaranes, hayMas: false },
    });
    await screen.findByLabelText("Cantidad de Cajas");
    // La mercancía de un albarán ya es su coste.
    pulsar("Contabilización de Cajas");
    expect(screen.queryByRole("button", { name: "Imputación al coste de Cajas" })).toBeNull();
    pulsar("Línea sin artículo");
    escribir("Descripción de la línea 2", "Descarga");
    escribir("Cantidad de Descarga", "1");
    escribir("Precio de Descarga", "45");
    pulsar("Contabilización de Descarga");
    // Un suplido no es coste de la empresa.
    fireEvent.click(screen.getByLabelText("Suplido"));
    expect(screen.queryByRole("button", { name: "Imputación al coste de Descarga" })).toBeNull();
    fireEvent.click(screen.getByLabelText("Suplido"));
    pulsar("Imputación al coste de Descarga");
    const dialogo = await screen.findByRole("dialog", { name: "Imputación al coste de entrada" });
    await within(dialogo).findByText("AC2026/00001");
    // Los de la propia factura, primero; los anulados, no.
    expect(within(dialogo).getAllByRole("row").slice(1).map((f) => f.textContent?.slice(0, 12))).toEqual(["AC2026/00002", "AC2026/00001"]);
    for (const x of ["AC2026/00002", "AC2026/00001"]) fireEvent.click(within(dialogo).getByLabelText(`Seleccionar ${x}`));
    fireEvent.change(within(dialogo).getByLabelText("Reparto"), { target: { value: "PorKilos" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Aceptar" }));
    await waitFor(() => expect(boton("Imputación al coste de Descarga")).toHaveTextContent("2 albaranes · por kilos"));
    escribir("Nº de factura del proveedor", "F-6");
    pulsar(/^Registrar factura/);
    await waitFor(() => expect(mandado(post, "/compras/facturas").lineas[1]).toMatchObject({ descripcion: "Descarga", imputa: { reparto: "PorKilos", albaranes: ["ac2", "ac1"] } }));
  });

  it("un acreedor factura los conceptos adicionales de otras compras y ventas", async () => {
    const [portes, flete] = [conceptoDeAcreedor("Portes", "FA2026/000001", 30), conceptoDeAcreedor("Flete", "AC2026/00004", 50, { origen: "Recepcion", destino: "SoloCoste", tercero: "Papelería Turia", importe: 80 })];
    recuperadas = lineasParaFactura([lineaParaFactura("Portes · FA2026/000001", "FA2026/000001", { cantidad: 1, precioUnitario: 30, importe: 30, codigoIva: null, liquida: [portes] })]);
    montar("/facturas-compra/nuevo?proveedor=pr4", { "/compras/facturas/nueva": paraFacturaCompra({ conceptos: [portes, flete] }) });
    expect((await screen.findByText(/2 conceptos de otras compras y ventas por facturar/)).textContent!.replace(/\u00a0/g, " ")).toContain("80,00 €");
    pulsar("Recuperar pendiente");
    let dialogo = await screen.findByRole("dialog");
    expect(within(dialogo).getByRole("row", { name: /Flete/ }).textContent!.replace(/\u00a0/g, " ")).toMatch(/Coste de la compra.*Albarán de compra AC2026\/00004.*Papelería Turia.*50,00 €de 80,00 €/);
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar Portes de FA2026/000001"));
    fireEvent.click(within(dialogo).getByLabelText("Agrupar por concepto"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir a la factura" }));
    const clave = { origen: "Factura", documentoId: "doc-FA2026/000001", fecha: "2026-12-03", concepto: "Portes", destino: "Aparte" };
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/facturas/lineas", { lineas: [], proveedorId: "pr4", conceptos: [clave], agrupar: true, divisa: "EUR", cambio: null }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(screen.getByRole("button", { name: "FA2026/000001" })).toBeInTheDocument();
    expect(screen.queryByText(/de otras compras y ventas por facturar/)).toBeNull();
    // El que ya está en la factura no se ofrece otra vez.
    pulsar("Recuperar pendiente");
    dialogo = await screen.findByRole("dialog");
    expect(within(dialogo).queryByText("Portes")).toBeNull();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Cancelar" }));
    pulsar(/^Registrar factura/);
    await waitFor(() => expect((mandado(post, "/compras/facturas").lineas as unknown as { liquida: unknown }[]).map((l) => l.liquida)).toEqual([[clave]]));
  });

  it("se abre con los conceptos seleccionados en el informe, y otro proveedor los quita", async () => {
    const portes = conceptoDeAcreedor("Portes", "FA2026/000001", 30);
    recuperadas = lineasParaFactura([lineaParaFactura("Portes · 2 documentos", "", { cantidad: 1, precioUnitario: 45, importe: 45, codigoIva: null, liquida: [portes, conceptoDeAcreedor("Portes", "ALB2026/000002", 15, { origen: "Albaran" })] })]);
    const pedido = { proveedorId: "pr4", conceptos: [{ origen: "Factura" as const, documentoId: portes.documentoId, fecha: portes.fecha, concepto: "Portes", destino: "Aparte" as const }], agrupar: true };
    montar(`/facturas-compra/nuevo?conceptos=${apartarConceptos(pedido)}`);
    expect(await screen.findByDisplayValue("Portes · 2 documentos")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/compras/facturas/lineas", pedido);
    expect(screen.getByRole("button", { name: "Albarán ALB2026/000002" })).toBeInTheDocument();
    pulsar("Cambiar");
    expect(screen.queryByDisplayValue("Portes · 2 documentos")).toBeNull();
  });

  it("el total que trae escrito se coteja, y sus cuotas se ajustan mientras no cambien las líneas", async () => {
    montar("/facturas-compra/nuevo?proveedor=pr4");
    fireEvent.change(await screen.findByLabelText("Descripción de la línea 1"), { target: { value: "Tóner" } });
    escribir("Precio de Tóner", "100");
    const cuota = () => screen.getByLabelText("Cuota de IVA general (21%)") as HTMLInputElement;
    await waitFor(() => expect(cuota().value).toBe("21"));
    escribir("Total de la factura", "121,02".replace(",", "."));
    expect(await screen.findByText("Diferencia de 0,02 € con el total calculado.")).toBeInTheDocument();
    fireEvent.change(cuota(), { target: { value: "21.02" } });
    await waitFor(() => expect((mandado(post, "/compras/facturas/calcular").factura as Mandado).cuotas).toEqual([{ codigoIva: "IVA21", cuota: 21.02, recargo: null }]));
    escribir("Cantidad de Tóner", "2");
    await waitFor(() => expect((mandado(post, "/compras/facturas/calcular").factura as Mandado).cuotas).toEqual([]));
  });

  it("al agricultor se le expide su recibo: sin número ni fecha que escribir, con el lugar de la entrega", async () => {
    montar("/facturas-compra/nuevo?proveedor=pa", { "/compras/facturas/nueva": paraFacturaCompra({ proveedorId: "pa", porcentajeIrpf: 2, claveRetencion: "H01", documentoExpedido: "ReciboCompensacion" }) });
    expect(await screen.findByLabelText("Recibo de compensación")).toBeDisabled();
    expect(screen.queryByLabelText("Nº de factura del proveedor")).toBeNull();
    expect(screen.queryByLabelText("Fecha de la factura")).toBeNull();
    escribir("Lugar de la operación", "Almacén de la cooperativa");
    escribir("Descripción de la línea 1", "Naranja navelina");
    escribir("Precio de Naranja navelina", "0.4");
    pulsar(/^Registrar factura/);
    await waitFor(() => expect(mandado(post, "/compras/facturas")).toMatchObject({ proveedorId: "pa", numeroFacturaProveedor: null, fechaFactura: null, lugarOperacion: "Almacén de la cooperativa" }));
  });

  it("sin ficha basta el nombre, con su NIF; sus vencimientos se reparten a mano", async () => {
    montar("/facturas-compra/nuevo");
    fireEvent.click(await screen.findByRole("button", { name: "Proveedor sin ficha" }));
    escribir("Nombre del proveedor", "Taxi Ramón");
    escribir("NIF del proveedor", "12345678Z");
    escribir("Descripción de la línea 1", "Traslado");
    escribir("Precio de Traslado", "100");
    pestana("Vencimientos");
    await waitFor(() => expect(valor("Importe del vencimiento 1")).toBe("121"));
    escribir("Importe del vencimiento 1", "21");
    pulsar("+ Añadir un vencimiento");
    expect(valor("Importe del vencimiento 2")).toBe("100");
    pulsar(/^Registrar factura/);
    await waitFor(() => expect(mandado(post, "/compras/facturas")).toMatchObject({ proveedorId: null, proveedorTexto: "Taxi Ramón", proveedorNif: "12345678Z", vencimientos: [{ fecha: "2027-01-24", importe: 21 }, { importe: 100 }] }));
  });

  it("no se registra a medias, y dice por qué no se le puede facturar", async () => {
    montar("/facturas-compra/nuevo?proveedor=pr4", { "/compras/facturas/nueva": paraFacturaCompra({ aviso: "Cartonajes Norte SL está bloqueado para registrar facturas." }) });
    expect(await screen.findByText(/está bloqueado/)).toBeInTheDocument();
    pulsar(/^Registrar factura/);
    expect(await screen.findByText("Línea 1: indica la descripción.")).toBeInTheDocument();
    expect(mandado(post, "/compras/facturas")).toBeUndefined();
  });
});

describe("Lo que se factura desde un pedido o un albarán", () => {
  it("el pedido abre su factura con lo que tiene por facturar", async () => {
    const pedido = pedidoCompra({ estado: "Recibido", recibidoCompleto: true, conMovimiento: true, hayQueFacturar: true, lineas: [lineaCompra("l1", "Cajas", { cantidadRecibida: 10, pendienteRecibir: 0, conMovimiento: true })] });
    recuperadas = lineasParaFactura([lineaParaFactura("Cajas", "AC2026/00001", { lineaAlbaranId: "la1" })]);
    const router = montar("/pedidos-compra/pc1", { ...rutasDePedidos(pedido), "/compras/facturas/nueva": paraFacturaCompra({ albaranes: [ALBARAN] }) });
    fireEvent.click(await screen.findByRole("button", { name: "Facturar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/facturas/lineas", { albaranes: [], pedidos: ["pc1"] }));
    expect(router.state.location.search).toBe("?pedidos=pc1");
    expect(await screen.findByLabelText("Descripción de la línea 1")).toHaveValue("Cajas");
    expect(screen.getByRole("heading", { name: "Nueva factura de compra" })).toBeInTheDocument();
  });

  it("varios albaranes de un proveedor van a una factura; de proveedores distintos, no", async () => {
    const [a, b, c] = ["ac1", "ac2", "ac3"].map((id, i) => resumenAlbaranCompra(albaranCompra({ id, numeroCompleto: `AC2026/0000${i + 1}`, ...(i === 2 && { proveedorId: "pr1", proveedorTexto: "Inmuebles Centro SL" }) })));
    const router = montar("/albaranes-compra", { "/compras/albaranes": { albaranes: [a, b, c], hayMas: false } });
    await screen.findByText("AC2026/00001");
    const marcar = (n: number) => fireEvent.click(within(screen.getByText(`AC2026/0000${n}`).closest("tr")!).getByRole("checkbox"));
    marcar(1); marcar(3);
    expect(screen.queryByRole("button", { name: /^Facturar/ })).toBeNull();
    marcar(3); marcar(2);
    pulsar("Facturar en una factura");
    await waitFor(() => expect(router.state.location.search).toBe("?albaranes=ac1,ac2"));
  });

  it("el albarán se factura desde su ficha, y el que vende sin ficha conserva su nombre", async () => {
    recuperadas = lineasParaFactura([lineaParaFactura("Cajas", "AC2026/00001", { lineaAlbaranId: "la1" })], { proveedorId: null, proveedorTexto: "Taxi Ramón" });
    montar("/albaranes-compra/ac1", rutasDeAlbaranesCompra(albaranCompra({ proveedorId: null, proveedorTexto: "Taxi Ramón" })));
    fireEvent.click(await screen.findByRole("button", { name: "Facturar" }));
    expect(await screen.findByLabelText("Nombre del proveedor")).toHaveValue("Taxi Ramón");
    expect(screen.getByLabelText("Descripción de la línea 1")).toHaveValue("Cajas");
  });
});

describe("Ficha de la factura de compra", () => {
  it("se corrige entera, y cada línea sigue siendo la misma", async () => {
    abierta({ lineas: [lineaFacturaCompra("lf1", "Cajas", { cuenta: "624", porcentajeDeducible: 50, noDeducible: 12.71 })], notasInternas: "Falta un palé" });
    expect(await screen.findByLabelText("Cantidad de Cajas")).toHaveValue(10);
    escribir("Nº de factura del proveedor", "F-901");
    escribir("Cantidad de Cajas", "8");
    await waitFor(() => expect(mandado(post, "/compras/facturas/calcular")).toMatchObject({ facturaId: "f1", factura: { lineas: [{ id: "lf1", cantidad: 8, porcentajeDeducible: 50 }] } }));
    pulsar(/^Guardar/);
    await waitFor(() => expect(mandado(put, "/compras/facturas/f1")).toMatchObject({ proveedorId: "pr4", numeroFacturaProveedor: "F-901", notasInternas: "Falta un palé", vencimientos: null, lineas: [{ id: "lf1", cantidad: 8, cuenta: "624" }] }));
    expect(await screen.findByText("Factura guardada.")).toBeInTheDocument();
  });

  it("de un proveedor de la Unión se elige si cada línea es mercancía o un servicio, para el modelo 349", async () => {
    const lineas = [
      lineaFacturaCompra("lf1", "Cajas", { operacion: "Intracomunitaria", codigoIva: "INTRA" }), lineaFacturaCompra("lf2", "Montaje", { operacion: "Intracomunitaria", codigoIva: "INTRA", servicio: true, cuenta: "623" }),
    ];
    abierta({ lineas });
    calculada = (c) => ({ ...calcular(c), factura: facturaCompra({ lineas }) });
    fireEvent.click(await screen.findByRole("button", { name: "Contabilización de Cajas" }));
    expect(await screen.findByLabelText("Clave del modelo 349 de Cajas")).toHaveValue("A");
    expect(valor("Clave del modelo 349 de Montaje")).toBe("I");
    escribir("Clave del modelo 349 de Cajas", "I");
    expect(valor("Clave del modelo 349 de Cajas")).toBe("I");
    // Se está calculando otra vez: el campo sigue ahí.
    escribir("Tipo autoliquidado de Cajas", "10");
    expect(valor("Tipo autoliquidado de Cajas")).toBe("10");
    pulsar(/^Guardar/);
    await waitFor(() => expect(mandado(put, "/compras/facturas/f1")).toMatchObject({ lineas: [{ id: "lf1", servicio: true, porcentajeAutoliquidado: 10 }, { id: "lf2", servicio: true }] }));
  });

  it("una línea conserva los albaranes a los que está imputada hasta que se cambian", async () => {
    const imputa = { reparto: "PorImporte" as const, albaranes: [{ id: "ac7", numero: "AC2026/00007", fecha: "2026-12-03", peso: 100 }] };
    abierta({ lineas: [lineaFacturaCompra("lf1", "Arancel", { imputa })] }, { "/compras/albaranes": { albaranes: [], hayMas: false } });
    expect(await screen.findByRole("button", { name: "Imputación al coste de Arancel" })).toHaveTextContent("1 albarán · por importe");
    expect(boton("AC2026/00007")).toBeInTheDocument();
    escribir("Nº de factura del proveedor", "F-901");
    pulsar(/^Guardar/);
    await waitFor(() => expect(mandado(put, "/compras/facturas/f1").lineas).toMatchObject([{ id: "lf1", imputa: null }]));
    pulsar("Imputación al coste de Arancel");
    const dialogo = await screen.findByRole("dialog", { name: "Imputación al coste de entrada" });
    fireEvent.click(await within(dialogo).findByLabelText("Seleccionar AC2026/00007"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Aceptar" }));
    await waitFor(() => expect(boton("Imputación al coste de Arancel")).toHaveTextContent("Seleccionar albaranes"));
    pulsar(/^Guardar/);
    await waitFor(() => expect(mandado(put, "/compras/facturas/f1").lineas).toMatchObject([{ id: "lf1", imputa: { reparto: "PorImporte", albaranes: [] } }]));
  });

  it("enseña sus albaranes, pedidos y documentos, y su asiento", async () => {
    abierta({}, {
      "/compras/facturas/f1": facturaCompraAbierta(facturaCompra(), {
        albaranes: [{ id: "ac1", numeroCompleto: "AC2026/00001", fecha: "2026-12-05" }, { id: "ac2", numeroCompleto: "AC2026/00002", fecha: "2026-12-06" }], pedidos: [{ id: "pc1", numeroCompleto: "PC2026/00001", fecha: "2026-12-01" }],
        adjuntos: [{ id: "d1", nombre: "factura.pdf", tipo: "application/pdf", tamano: 2048, usuario: "Ana", creadoEn: "2026-12-12T09:30:00Z" }],
      }),
      "/compras/facturas/f1/asiento": { estado: "Contabilizado", motivo: null, asientoId: "s1", numero: 14, fecha: "2026-12-12", concepto: "Factura F-900", apuntes: [{ cuenta: "600", nombre: "Compras de mercaderías", concepto: null, debe: 121, haber: 0 }, { cuenta: "472", nombre: "IVA soportado", concepto: null, debe: 25.41, haber: 0 }, { cuenta: "400", nombre: "Proveedores", concepto: null, debe: 0, haber: 146.41 }] },
    });
    await screen.findByLabelText("Cantidad de Cajas");
    pestana("Contabilidad");
    const asiento = await screen.findByRole("table", { name: "Asiento de la factura" });
    expect(within(asiento).getByRole("row", { name: /^Total/ })).toHaveTextContent(/146,41.*146,41/);
    pestana("Documentos");
    for (const x of ["AC2026/00001", "AC2026/00002", "PC2026/00001"]) expect(boton(x)).toBeInTheDocument();
    expect(screen.getByText("factura.pdf")).toBeInTheDocument();
    pulsar(/Quitar.*factura\.pdf/);
    const confirmar = await screen.findByRole("alertdialog");
    fireEvent.click(within(confirmar).getByRole("button", { name: /Quitar|Eliminar/ }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/compras/facturas/f1/adjuntos/d1"));
  });

  it("se paga por plazos, un pago se deshace y lo que va en una remesa no se paga aparte", async () => {
    abierta({}, {
      "/compras/facturas/f1/pagos": pagosDeFacturaCompra({
        pagado: 46.41, pendiente: 100, pagos: [{ id: "m1", fecha: "2026-12-15", importe: 46.41, metodo: "Transferencia", remesaNumero: null }],
        vencimientos: [
          { numero: 1, fecha: "2027-01-09", importe: 46.41, pendiente: 0, vencido: false, remesaId: null, remesaNumero: null, remesaPagada: false }, { numero: 2, fecha: "2027-02-09", importe: 50, pendiente: 50, vencido: false, remesaId: "r1", remesaNumero: 7, remesaPagada: false },
          { numero: 3, fecha: "2027-03-09", importe: 50, pendiente: 50, vencido: false, remesaId: null, remesaNumero: null, remesaPagada: false },
        ],
      }),
    });
    await screen.findByLabelText("Cantidad de Cajas");
    expect(await screen.findByText("Pagada en parte")).toBeInTheDocument();
    pestana("Vencimientos y pagos");
    expect(boton("En la remesa 7")).toBeInTheDocument();
    // Con algo pagado ni cambian los plazos ni el proveedor.
    expect(screen.queryByRole("button", { name: "Modificar vencimientos" })).toBeNull();
    pulsar("Registrar pago");
    const dialogo = await screen.findByRole("dialog");
    expect(dialogo).toHaveTextContent("Plazo 3 de 3, vence el 09/03/2027");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar pago" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pagos", expect.objectContaining({ gastoId: "f1", importe: 50 })));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    pulsar("Deshacer el pago del 15/12/2026");
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Deshacer" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/tesoreria/movimientos/m1"));
  });

  it("en dólares se paga en dólares, con los euros que han salido y lo que se pierde con el cambio", async () => {
    const plazo = { fecha: "2027-01-09", vencido: false, remesaId: null, remesaNumero: null, remesaPagada: false };
    abierta({ divisa: "USD", cambio: 1.25, total: 80, totalDivisa: 100 }, {
      "/divisas/USD/cambio": { divisa: "USD", fecha: hoyIso(), tasaEur: 0.9, porEuro: 1.1111 },
      "/compras/facturas/f1/pagos": pagosDeFacturaCompra({
        total: 80, pagado: 32, pendiente: 48, divisa: "USD", pendienteDivisa: 60, diferenciaCambio: 1.5,
        pagos: [{ id: "m1", fecha: "2026-12-15", importe: 32, importeDivisa: 40, enBanco: 30.5, diferenciaCambio: 1.5, metodo: "Transferencia", remesaNumero: null }],
        vencimientos: [{ ...plazo, numero: 1, importe: 80, pendiente: 48, importeDivisa: 100, pendienteDivisa: 60 }],
      }),
    });
    await screen.findByLabelText("Cantidad de Cajas");
    pestana("Vencimientos y pagos");
    const pagos = await screen.findByRole("table", { name: "Pagos de la factura" });
    for (const x of ["40,00 USD", "30,50 €", "+1,50 €"]) expect(pagos).toHaveTextContent(x);
    expect(screen.getByRole("table", { name: "Vencimientos de la factura" })).toHaveTextContent("60,00 USD");
    pulsar("Registrar pago");
    const dialogo = await screen.findByRole("dialog");
    expect(valor("Importe pagado (USD)")).toBe("60");
    await waitFor(() => expect(valor("Salida de banco (€)")).toBe("54"));
    expect(dialogo).toHaveTextContent("Salda 48,00 € de la factura. Diferencia de cambio: −6,00 €.");
    escribir("Salida de banco (€)", "55");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar pago" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/pagos", expect.objectContaining({ gastoId: "f1", importe: 55, importeDivisa: 60 })));
  });

  it("sin pagos se cambian sus vencimientos", async () => {
    abierta();
    await screen.findByLabelText("Cantidad de Cajas");
    pestana("Vencimientos y pagos");
    fireEvent.click(await screen.findByRole("button", { name: "Modificar vencimientos" }));
    escribir("Fecha del vencimiento 1", "2027-02-20");
    pulsar(/^Guardar/);
    await waitFor(() => expect(mandado(put, "/compras/facturas/f1")).toMatchObject({ vencimientos: [{ fecha: "2027-02-20", importe: 146.41 }] }));
  });

  it("se anula con su motivo, y queda dicho quién y por qué", async () => {
    abierta();
    fireEvent.click(await screen.findByRole("button", { name: "Anular" }));
    const dialogo = await screen.findByRole("dialog");
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Duplicada" } });
    datos["/compras/facturas/f1"] = facturaCompraAbierta(facturaCompra({ estado: "Anulado", motivoAnulacion: "Duplicada", anuladoPor: "Ana", anuladoEn: "2026-12-20T10:00:00Z" }));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Anular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/facturas/f1/anular", { motivo: "Duplicada" }));
    expect(await screen.findByText(/por Ana: Duplicada/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    expect(screen.queryByLabelText("Cantidad de Cajas")).toBeNull();
  });

  it("del recibo ya expedido solo cambian sus datos de pago; se imprime y se anota la firma", async () => {
    abierta({ documentoExpedido: "ReciboCompensacion", numeroFacturaProveedor: "RC2026/000001", lugarOperacion: "Almacén de la cooperativa" });
    expect(await screen.findByText("Pendiente de la firma del titular")).toBeInTheDocument();
    expect(screen.getByLabelText("Recibo de compensación")).toHaveValue("RC2026/000001");
    expect(screen.queryByLabelText("Cantidad de Cajas")).toBeNull();
    expect(screen.getByLabelText("Forma de pago")).toBeEnabled();
    escribir("Fecha de la firma", "2026-12-14");
    pulsar("Registrar firma");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/gastos/f1/firma", { fecha: "2026-12-14" }));
    pulsar("Imprimir");
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/gastos/f1/pdf"));
  });

  it("la conformidad anotada en una autofactura se puede quitar", async () => {
    abierta({ documentoExpedido: "Autofactura", numeroFacturaProveedor: "AF2026/000001", firmadoEn: "2026-12-13" });
    expect(await screen.findByText("Aceptada por el proveedor")).toBeInTheDocument();
    pulsar("Quitar firma");
    await waitFor(() => expect(del).toHaveBeenCalledWith("/gastos/f1/firma"));
  });
});
