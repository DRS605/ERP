// V2c2: la factura nueva a página completa, con lo que sale de albaranes, pedidos y presupuestos y lo que se añade, y los importes que calcula el servidor.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ApiError } from "../lib/api";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import type { Articulo } from "../lib/articulos";
import { NINGUNO } from "../lib/cabeceraVenta";
import type { DatosCargo } from "../lib/cargosVenta";
import {
  avisoFacturasSeparadas, avisoVariosMeses, copiaDeFactura, faltaEnFactura, propuestaDeFactura, recuperadasDeAnulada, type FacturaNuevaPrevista, type ParaFactura,
} from "../lib/facturaNueva";
import type { LineaFactura } from "../lib/facturas";
import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import { hoyIso } from "../lib/hoy";
import { lineaRecuperada, type DocumentoRecuperable, type LineaEnAlbaran, type LineaRecuperable } from "../lib/lineasAlbaran";
import { redondear } from "../lib/redondeo";
import { Facturas } from "./Facturas";

const NARANJA = { id: "nar", referencia: "N-1", nombre: "Naranja", precioUnitario: 3, codigoIva: "IVA21", controlarStock: false, unidad: null } as unknown as Articulo;
const sinFacturar = (id: string, descripcion: string, mas: Partial<LineaRecuperable> = {}): LineaRecuperable =>
  ({ id, productoId: "nar", descripcion, cantidad: 10, cantidadServida: 0, pendienteServir: 10, precioUnitario: 3, porcentajeDescuento: 0, codigoIva: "IVA21", referenciaCliente: null, esKit: false, ...mas });
const documento = (id: string, tipo: DocumentoRecuperable["tipo"], numeroCompleto: string, lineas: LineaRecuperable[], mas: Partial<DocumentoRecuperable> = {}): DocumentoRecuperable => ({
  id, tipo, numeroCompleto, fecha: "2026-12-04", validez: null, total: 30, comercialId: "co2", almacenId: "a2", direccionEnvio: "Muelle 9", incoterm: "DAP", transportistaId: null, portes: "Debidos", centroCosteId: null, formaPagoId: null,
  observaciones: null, referencia: null, lineas, ...mas,
});
const ALBARAN = documento("v1", "Albarán", "ALB-1", [sinFacturar("lv1", "Naranja de mesa", { pedidoNumero: "PV-7", suReferencia: "PO-7", precioUnitario: 3.25 })], { referencia: "PO-7" });
const SIN_PRECIO = documento("v2", "Albarán", "ALB-2", [sinFacturar("lv2", "Muestra", { sinPrecio: true, precioUnitario: 0 })], { impedimento: "El albarán ALB-2 tiene líneas sin precio: ponlo antes de facturarlo." });
const PEDIDO = documento("p1", "Pedido", "PV-8", [sinFacturar("lp1", "Naranja de zumo")], { referencia: "PO-8", formaPagoId: "fp2" });
const OFERTA = documento("q1", "Presupuesto", "P-9", [sinFacturar("lq1", "Montaje", { productoId: null, precioUnitario: 40, cantidad: 1, pendienteServir: 1 })], { validez: "2099-01-01", formaPagoId: "fp2" });
const PARA: ParaFactura = {
  propuesta: { comercialId: "co1", transportistaId: null, incoterm: "CPT", portes: "Pagados", observaciones: "Llamar antes", formaPago: { id: "fp1", nombre: "Giro 30 días" }, proximoReparto: null },
  documentos: [ALBARAN, SIN_PRECIO, PEDIDO, OFERTA], facturas: "TodoJunto", actividadNegocioId: null, porcentajeIrpf: 0, descuentoProntoPago: 0, recargoEquivalencia: false,
};

type Cuerpo = { lineas: { cantidad: number; precioUnitario: number | null; porcentajeDescuento: number | null; descripcion: string; albaranId: string | null; pedidoId: string | null; presupuestoId: string | null }[]; cargos?: DatosCargo[]; descuentoProntoPago: number; recargoEquivalencia: boolean; fechaEmision: string; fechaOperacion: string; porcentajeIrpf: number; formaPagoId: string | null };
/** Como lo calcula el servidor, todo al 21 %: sin precio puesto a mano, el que le toca es 3 €. */
function prever(c: Cuerpo, mas: Partial<FacturaNuevaPrevista> = {}): FacturaNuevaPrevista {
  const netoLineas = c.lineas.reduce((t, l) => t + redondear(l.cantidad * (l.precioUnitario ?? 3) * (1 - (l.porcentajeDescuento ?? 0) / 100)), 0);
  const linea = (descripcion: string, base: number) => ({ descripcion, cantidad: 1, precioUnitario: base, base, codigoIva: "IVA21", porcentajeIva: 21 });
  const anadidas = (c.cargos ?? []).filter((x) => x.destino === "Aparte").map((x) => linea(x.concepto, x.esAbono ? -x.valor : x.valor));
  if (c.descuentoProntoPago) anadidas.push(linea(`Descuento por pronto pago (${c.descuentoProntoPago}%)`, -redondear(netoLineas * c.descuentoProntoPago / 100)));
  const base = redondear(netoLineas + anadidas.reduce((t, a) => t + a.base, 0));
  const [iva, recargo, retencion] = [redondear(base * 0.21), c.recargoEquivalencia ? redondear(base * 0.052) : 0, redondear(base * c.porcentajeIrpf / 100)];
  const total = redondear(base + iva + recargo - retencion);
  return {
    serie: "FA2026/", fechaEmision: c.fechaEmision, fechaOperacion: c.fechaOperacion, netoLineas, base, iva, recargo, porcentajeIrpf: c.porcentajeIrpf, retencion, total, impuestos: [{ porcentajeIva: 21, esIgic: false, base, cuotaIva: iva }] as never,
    anadidas, formaPago: "Giro 30 días", vencimientos: [{ numero: 1, fecha: "2099-01-31", importe: total }], cuentaCobro: { cuentaId: "b1", iban: "ES9121000418450200051332", banco: "CaixaBank" }, mencionFiscal: null, impedimento: null,
    necesitaAprobacion: false, avisos: [], cargosFijos: [], ...mas,
  };
}

let datos: Record<string, unknown>;
let mas: Partial<FacturaNuevaPrevista>;
const HECHA = facturaDePrueba({ id: "f9", numeroCompleto: "FA2026/000009" });
beforeEach(() => {
  [get, post, put, archivo].forEach((f) => f.mockReset());
  mas = {};
  datos = {
    "/facturas/lista": { hayMas: false, facturas: [facturaEnLista()] }, "/facturas/nueva": PARA, "/facturas/f1": facturaDePrueba(), "/facturas/f9": HECHA, "/facturas/f9/cobro": { total: 121, cobrado: 0, pendiente: 121, situacion: "PorCobrar", vencimientos: [], cobros: [] },
    "/clientes/buscar": { elementos: [{ id: "c1", sujetoId: "s1", codigo: "C-1", nombre: "Frutas Pérez" }, { id: "c2", codigo: "C-2", nombre: "Quizá SL", esPotencial: true }, { id: "c3", codigo: "C-3", nombre: "Bar Sol" }] },
    "/clientes/c1": { id: "c1", sujetoId: "s1", codigo: "C-1", nombre: "Frutas Pérez" }, "/albaranes-venta/v1": { clienteId: "c1" }, "/pedidos-venta/p1": { clienteId: "c1" }, "/presupuestos/q1": { clienteId: "c1" }, "/albaranes-venta/v5": { clienteId: "c1" },
    "/inventario/almacenes": [{ id: "a1", codigo: "C", nombre: "Central", activo: true, sirveVentas: true }, { id: "a2", codigo: "T", nombre: "Tienda", activo: true, sirveVentas: true }],
    "/comerciales": [{ id: "co1", nombre: "Lucía" }, { id: "co2", nombre: "Marcos" }],
    "/formas-pago": [{ id: "fp1", nombre: "Giro 30 días", medio: "Domiciliacion", activo: true }, { id: "fp2", nombre: "Contado", medio: "Efectivo", activo: true }],
    "/tesoreria/cuentas-bancarias/opciones": [{ id: "b1", alias: "Principal", iban: "ES9121000418450200051332", activa: true }, { id: "b2", alias: "Campaña", iban: "ES7921000813610123456789", activa: true }],
    "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA 21%", porcentaje: 21, activo: true, repercute: true, clase: "Ordinario" }], "/impuestos": [{ codigo: "IVA21", nombre: "IVA 21%", porcentaje: 21, recargoEquivalencia: 5.2 }],
    "/productos/buscar": { elementos: [NARANJA] }, "/productos/nar": NARANJA,
    "/series/elegibles": { porDefecto: "FA", series: [{ prefijo: "FA", nombre: "Facturas" }, { prefijo: "EXP", nombre: "Exportación" }] },
  };
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string, c: Cuerpo) => Promise.resolve(r === "/facturas/prever" ? prever(c, mas) : r === "/facturas" ? HECHA : []));
});
function montar(ruta = "/facturas/nuevo?cliente=c1") {
  const router = createMemoryRouter([{ path: "/facturas/:id?", element: <Facturas /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const boton = (nombre: string | RegExp) => screen.getByRole("button", { name: nombre });
const pulsar = (nombre: string | RegExp) => fireEvent.click(boton(nombre));
const enPestana = (nombre: string) => fireEvent.click(screen.getByRole("tab", { name: nombre }));
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const mandado = (ruta: string) => post.mock.calls.filter((c) => c[0] === ruta).pop()?.[1];
const liso = (t: string | null | undefined) => (t ?? "").replace(/\u00a0/g, " ").replace(/\u2212/g, "-");
const totales = () => liso(document.querySelector(".totales-documento")?.textContent);
const nota = (texto: RegExp) => screen.findByText(texto, { selector: "[role=note], [role=note] *" });
async function elegirCliente(nombre = /Frutas Pérez/) {
  escribir("Cliente", "a");
  fireEvent.mouseDown(await screen.findByRole("option", { name: nombre }));
}
async function anadirNaranja(cantidad = "10") {
  escribir(await screen.findByLabelText("Añadir un artículo").then(() => "Añadir un artículo"), "nar");
  fireEvent.mouseDown(await screen.findByRole("option", { name: /Naranja/ }));
  await screen.findByLabelText("Cantidad de Naranja");
  escribir("Cantidad de Naranja", cantidad);
}
async function recuperar(...documentos: string[]) {
  fireEvent.click(await screen.findByRole("button", { name: /^Recuperar de sus albaranes, pedidos y presupuestos/ }));
  const dialogo = await screen.findByRole("dialog", { name: "Recuperar de albaranes, pedidos y presupuestos" });
  for (const d of documentos) fireEvent.click(within(dialogo).getByLabelText(`Seleccionar todas las líneas del ${d}`));
  fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir a la factura" }));
  await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
}

describe("Factura nueva", () => {
  it("con el cliente llega lo suyo; se ve lo que suma y se emite por lo que hay escrito", async () => {
    const router = montar("/facturas");
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva factura" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas/nuevo"));
    pulsar("Emitir factura");
    expect(await screen.findByText("Selecciona el cliente de facturación.")).toBeInTheDocument();
    await elegirCliente();
    await waitFor(() => expect(screen.getByLabelText("Comercial")).toHaveValue("co1"));
    expect(screen.getByRole("option", { name: "Según cliente · Giro 30 días" })).toBeInTheDocument();
    expect(screen.getByText(/2 albaranes sin facturar/)).toBeInTheDocument();
    pulsar("Emitir factura");
    expect(await screen.findByText("Añade al menos una línea.")).toBeInTheDocument();

    await anadirNaranja();
    await waitFor(() => expect(totales()).toBe("Base imponible30,00 €IVA 21 %6,30 €Total36,30 €"));
    escribir("Descuento por pronto pago, %", "10");
    escribir("Retención de IRPF, %", "15");
    // 30 − 3 = 27; 5,67 de IVA y 4,05 de retención.
    await waitFor(() => expect(totales()).toBe("Suma de las líneas30,00 €Descuento por pronto pago (10%)-3,00 €Base imponible27,00 €IVA 21 %5,67 €Retención IRPF 15 %-4,05 €Total28,62 €"));
    escribir("Pedido o referencia del cliente", " PO-1 ");
    escribir("Serie", "EXP");
    escribir("Almacén", "a2");
    enPestana("Envío");
    escribir("Portes", "Debidos");
    enPestana("Periodo y notas");
    expect(screen.getByLabelText("Observaciones en la factura")).toHaveValue("Llamar antes");
    escribir("Observaciones en la factura", "");
    escribir("Notas internas", "Cobrar en mano");
    pulsar("Emitir factura");
    await waitFor(() => expect(mandado("/facturas")).toBeDefined());
    expect(mandado("/facturas")).toMatchObject({
      clienteId: "c1", fechaEmision: hoyIso(), fechaOperacion: hoyIso(), serie: "EXP", referencia: "PO-1", comercialId: "co1", transportistaId: NINGUNO, almacenId: "a2", centroCosteId: NINGUNO, formaPagoId: NINGUNO, incoterm: "CPT",
      portes: "Debidos", observaciones: "", notasInternas: "Cobrar en mano", descuentoProntoPago: 10, porcentajeIrpf: 15, recargoEquivalencia: false, vencimientos: null, cuentaCobro: null, sinCuentaCobro: false, totalPrevisto: 28.62,
      // El precio que no se ha tocado lo pone el servidor.
      lineas: [{ productoId: "nar", cantidad: 10, precioUnitario: null, albaranId: null, pedidoId: null, presupuestoId: null }],
    });
    expect(await screen.findByText("Factura FA2026/000009 emitida.")).toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas/f9"));
  });

  it("junta lo entregado, lo pedido y lo ofrecido, con la cabecera en la que coinciden", async () => {
    datos["/facturas/nueva"] = { ...PARA, facturas: "PorPedido" };
    montar();
    // El que no se puede facturar aún dice por qué, y no se deja elegir.
    fireEvent.click(await screen.findByRole("button", { name: "Recuperar de sus albaranes, pedidos y presupuestos (4)" }));
    expect(await screen.findByText(/El albarán ALB-2 tiene líneas sin precio/)).toBeInTheDocument();
    expect(screen.queryByLabelText("Seleccionar todas las líneas del albarán ALB-2")).toBeNull();
    expect(within(screen.getByRole("table", { name: "Pendiente del ALB-2" })).getByText("Sin precio")).toBeInTheDocument();
    expect(screen.getByRole("table", { name: "Pendiente del ALB-1" })).toHaveTextContent("Del pedido PV-7, su ref. PO-7");
    pulsar("Cancelar");

    await recuperar("albarán ALB-1");
    // Solo lo entregado: la operación es del día de la entrega, y su precio ya no cambia.
    await waitFor(() => expect(screen.getByLabelText("Fecha de la operación")).toHaveValue("2026-12-04"));
    expect(screen.getByLabelText("Pedido o referencia del cliente")).toHaveValue("PO-7");
    expect(screen.getByLabelText("Comercial")).toHaveValue("co2");
    expect(screen.queryByLabelText("Precio de Naranja de mesa")).toBeNull();
    expect(screen.getByText(/1 albarán sin facturar/)).toHaveTextContent("ALB-2");

    await recuperar("pedido PV-8", "presupuesto P-9");
    expect(await nota(/tiene configurada una factura por pedido y esta incluye PV-7 y PV-8/)).toBeInTheDocument();
    // Ahora también se entrega algo hoy, y ya no coinciden en la referencia.
    expect(screen.getByLabelText("Fecha de la operación")).toHaveValue(hoyIso());
    expect(screen.getByLabelText("Pedido o referencia del cliente")).toHaveValue("");
    // Se cobran de formas distintas: lo decide quien factura.
    expect(within(screen.getByLabelText("Forma de pago")).getByRole("option", { name: "Selecciona la forma de cobro" })).toBeInTheDocument();
    await waitFor(() => expect(mandado("/facturas/prever")).toMatchObject({ formaPagoId: null }));
    escribir("Forma de pago", "fp2");
    pulsar("Emitir factura");
    await waitFor(() => expect(mandado("/facturas")).toMatchObject({
      formaPagoId: "fp2", direccionEnvio: "Muelle 9", incoterm: "DAP", almacenId: "a2",
      lineas: [
        { albaranId: "v1", lineaAlbaranId: "lv1", pedidoId: null, cantidad: 10 }, { pedidoId: "p1", lineaPedidoId: "lp1", albaranId: null }, { presupuestoId: "q1", lineaPresupuestoId: "lq1", productoId: null, descripcion: "Montaje", precioUnitario: 40 },
      ],
    }));
  });

  it("se abre con un albarán, un pedido o un presupuesto, y dice si no queda nada", async () => {
    montar("/facturas/nuevo?pedido=p1");
    expect(await screen.findByLabelText("Cantidad de Naranja de zumo")).toHaveValue(10);
    // Se paga como el pedido.
    await waitFor(() => expect(screen.getByLabelText("Forma de pago")).toHaveValue("fp2"));
    escribir("Cantidad de Naranja de zumo", "11");
    pulsar("Emitir factura");
    expect(await screen.findByText("«Naranja de zumo»: 10 pendientes de entregar en el pedido PV-8.")).toBeInTheDocument();
    expect(mandado("/facturas")).toBeUndefined();
  });

  it.each([["presupuesto=q1", "Cantidad de Montaje"], ["albaran=v1", "Cantidad de Naranja de mesa"]])("con ?%s trae sus líneas", async (consulta, campo) => {
    montar(`/facturas/nuevo?${consulta}`);
    expect(await screen.findByLabelText(campo)).toBeInTheDocument();
  });

  it("se abre con varios albaranes a la vez, y dice los que no van", async () => {
    datos["/facturas/nueva"] = { ...PARA, documentos: [ALBARAN, { ...ALBARAN, id: "v3", numeroCompleto: "ALB-3", lineas: [sinFacturar("lv3", "Limón")] }, SIN_PRECIO] };
    montar("/facturas/nuevo?albaran=v1,v3,v2");
    expect(await screen.findByLabelText("Cantidad de Naranja de mesa")).toBeInTheDocument();
    expect(screen.getByLabelText("Cantidad de Limón")).toBeInTheDocument();
    expect(screen.queryByLabelText("Cantidad de Muestra")).toBeNull();
    expect(screen.getByRole("alert")).toHaveTextContent("El albarán ALB-2 tiene líneas sin precio: ponlo antes de facturarlo.");
  });

  it("de un documento ya facturado lo dice, y a un cliente potencial no se le factura", async () => {
    montar("/facturas/nuevo?albaran=v5");
    expect(await screen.findByText("El documento no tiene cantidades pendientes de facturar.")).toBeInTheDocument();
    pulsar("Cambiar");
    await elegirCliente(/Quizá SL/);
    expect(await screen.findByText("Quizá SL es un cliente potencial: solo admite presupuestos.")).toBeInTheDocument();
  });

  it("al cambiar de cliente se queda lo suelto y se quita lo que salía de los documentos del otro", async () => {
    montar("/facturas/nuevo?albaran=v1");
    await screen.findByLabelText("Cantidad de Naranja de mesa");
    await anadirNaranja("2");
    datos["/facturas/nueva"] = { ...PARA, documentos: [], recargoEquivalencia: true, porcentajeIrpf: 7 };
    pulsar("Cambiar");
    await elegirCliente(/Bar Sol/);
    await waitFor(() => expect(screen.getByLabelText("Retención de IRPF, %")).toHaveValue(7));
    expect(screen.queryByLabelText("Cantidad de Naranja de mesa")).toBeNull();
    expect(screen.getByLabelText("Cantidad de Naranja")).toHaveValue(2);
    expect(screen.queryByRole("button", { name: /^Recuperar/ })).toBeNull();
    // Está en recargo de equivalencia: no se le puede quitar.
    expect(screen.getByLabelText("Recargo de equivalencia")).toBeChecked();
    expect(screen.getByLabelText("Recargo de equivalencia")).toBeDisabled();
    await waitFor(() => expect(totales()).toContain("Recargo de equivalencia0,31 €"));
    pulsar("Emitir factura");
    await waitFor(() => expect(mandado("/facturas")).toMatchObject({ clienteId: "c3", recargoEquivalencia: true, porcentajeIrpf: 7, lineas: [{ albaranId: null, cantidad: 2 }] }));
  });

  it("a quien no está en recargo de equivalencia se le puede poner en una factura", async () => {
    montar();
    await anadirNaranja();
    await waitFor(() => expect(totales()).toContain("Total36,30 €"));
    fireEvent.click(screen.getByLabelText("Recargo de equivalencia"));
    // 30 + 6,30 de IVA + 1,56 de recargo.
    await waitFor(() => expect(totales()).toContain("Recargo de equivalencia1,56 €Total37,86 €"));
  });

  it("a un cliente de exportación se le factura sin IVA", async () => {
    datos["/clientes/c1"] = { id: "c1", codigo: "C-1", nombre: "Export Inc", regimenIva: "Exportacion" };
    datos["/tipos-iva"] = [...(datos["/tipos-iva"] as object[]), { codigo: "EXPORT", nombre: "Exportación exenta", porcentaje: 0, clase: "Exportacion", activo: true, repercute: false }];
    montar();
    await anadirNaranja();
    await waitFor(() => expect(mandado("/facturas/prever")).toMatchObject({ lineas: [{ codigoIva: "EXPORT" }] }));
    expect(screen.queryByLabelText("Impuesto de Naranja")).toBeNull();
  });

  it("dice lo que falta en cada línea antes de calcular nada", () => {
    const linea = (cambio: Partial<LineaEnAlbaran>) => ({ clave: "x", productoId: "", descripcion: "Portes", cantidad: 1, precioUnitario: 5, codigoIva: "IVA21", lote: "", esKit: false, facturada: 0, descuento: 0, ...cambio }) as LineaEnAlbaran;
    expect(faltaEnFactura([linea({}), linea({ descripcion: " " })])).toBe("Indica la descripción de la línea 2.");
    expect(faltaEnFactura([linea({ cantidad: 0 })])).toBe("Indica la cantidad de «Portes».");
    expect(faltaEnFactura([linea({ precioUnitario: null })])).toBe("Indica el precio de «Portes».");
    // Una misma línea del albarán en dos de la factura: cuenta lo que suman.
    const media = (cantidad: number) => ({ ...lineaRecuperada(ALBARAN, ALBARAN.lineas[0]), cantidad });
    expect(faltaEnFactura([media(6), media(4)])).toBeNull();
    expect(faltaEnFactura([media(6), media(4.5)])).toBe("«Naranja de mesa»: 10 pendientes de facturar en el albarán ALB-1.");
  });
});

describe("Cómo se cobra la factura nueva", () => {
  it("vence según su forma de pago, y se puede repartir a mano y elegir la cuenta", async () => {
    montar();
    await anadirNaranja();
    await waitFor(() => expect(totales()).toContain("Total36,30 €"));
    enPestana("Vencimientos y cobro");
    expect(screen.getByLabelText("Fecha del vencimiento 1")).toHaveValue("2099-01-31");
    expect(liso(within(screen.getByLabelText("Cuenta de ingreso")).getAllByRole("option")[0].textContent)).toMatch(/^Automática · ES91 .* CaixaBank$/);
    escribir("Importe del vencimiento 1", "20");
    pulsar("Emitir factura");
    expect(liso((await screen.findByText(/Los vencimientos tienen que sumar/)).textContent)).toBe("Los vencimientos tienen que sumar 36,30 €.");
    pulsar("+ Añadir un vencimiento");
    expect(screen.getByLabelText("Importe del vencimiento 2")).toHaveValue(16.3);
    escribir("Fecha del vencimiento 2", "");
    pulsar("Emitir factura");
    expect(await screen.findByText("Indica la fecha de cada vencimiento.")).toBeInTheDocument();
    escribir("Fecha del vencimiento 2", "2099-02-28");
    await screen.findByRole("option", { name: /Campaña/ });
    escribir("Cuenta de ingreso", "b2");
    pulsar("Emitir factura");
    await waitFor(() => expect(mandado("/facturas")).toMatchObject({ vencimientos: [{ fecha: "2099-01-31", importe: 20 }, { fecha: "2099-02-28", importe: 16.3 }], cuentaCobro: { cuentaId: "b2" }, sinCuentaCobro: false }));
  });

  it("se vuelve a los de su forma de pago, y con otra también", async () => {
    montar();
    await anadirNaranja();
    await waitFor(() => expect(totales()).toContain("Total36,30 €"));
    enPestana("Vencimientos y cobro");
    escribir("Importe del vencimiento 1", "20");
    pulsar("Aplicar los de la forma de pago");
    expect(screen.getByLabelText("Importe del vencimiento 1")).toHaveValue(36.3);
    escribir("Importe del vencimiento 1", "20");
    escribir("Cuenta de ingreso", "");
    enPestana("Factura");
    escribir("Forma de pago", "fp2");
    enPestana("Vencimientos y cobro");
    await waitFor(() => expect(screen.getByLabelText("Importe del vencimiento 1")).toHaveValue(36.3));
    escribir("Cuenta de ingreso", "");
    pulsar("Emitir factura");
    await waitFor(() => expect(mandado("/facturas")).toMatchObject({ formaPagoId: "fp2", vencimientos: null, cuentaCobro: null, sinCuentaCobro: true }));
  });
});

describe("Lo que dice el servidor de la factura nueva", () => {
  it("avisa de lo que hay que saber, y los cargos fijos de un documento se pueden dejar para otra", async () => {
    mas = { avisos: ["El trimestre de la operación ya está presentado."], cargosFijos: [{ documentoId: "p1", tipo: "pedido", numero: "PV-8", conceptos: ["Portes"], importe: 30, seCobran: true }], mencionFiscal: "Operación exenta" };
    montar("/facturas/nuevo?pedido=p1");
    expect(await screen.findByText("El trimestre de la operación ya está presentado.")).toBeInTheDocument();
    expect(screen.getByText("Operación exenta")).toBeInTheDocument();
    const cobrar = screen.getByLabelText(/^Cobrar ahora Portes del pedido PV-8: 30,00/);
    expect(cobrar).toBeChecked();
    fireEvent.click(cobrar);
    await waitFor(() => expect(mandado("/facturas/prever")).toMatchObject({ sinCargosFijosDe: ["p1"] }));
    fireEvent.click(cobrar);
    await waitFor(() => expect(mandado("/facturas/prever")).toMatchObject({ sinCargosFijosDe: [] }));
  });

  it("si por su importe la tiene que ver otra persona, se pide y se vuelve a la lista", async () => {
    mas = { necesitaAprobacion: true };
    post.mockImplementation((r: string, c: Cuerpo) => Promise.resolve(r === "/facturas/prever" ? prever(c, mas) : r === "/facturas" ? { id: "s1", numeroCompleto: "", estado: "PendienteAprobacion", total: 36.3 } : []));
    const router = montar();
    await anadirNaranja();
    expect(await screen.findByText(/Requiere aprobación por su importe/)).toBeInTheDocument();
    pulsar("Solicitar aprobación");
    expect(await screen.findByText(/Factura enviada a aprobación, de 36,30/)).toBeInTheDocument();
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas"));
  });

  it("si supera el riesgo lo dice antes, y quien puede la emite igualmente", async () => {
    mas = { impedimento: "Supera su límite de riesgo en 40,00 €." };
    let veces = 0;
    post.mockImplementation((r: string, c: Cuerpo) => (r === "/facturas/prever" ? Promise.resolve(prever(c, mas)) : r !== "/facturas" ? Promise.resolve([]) : ++veces === 1 ? Promise.reject(new ApiError("Supera el límite en 40,00 €.", 409, "riesgo.superado")) : Promise.resolve(HECHA)));
    const router = montar();
    await anadirNaranja();
    expect(await screen.findByText("Supera su límite de riesgo en 40,00 €.")).toHaveAttribute("role", "alert");
    pulsar("Emitir factura");
    fireEvent.click(await screen.findByRole("button", { name: /continuar/i }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas/f9"));
    expect(post.mock.calls.filter((c) => c[0] === "/facturas")[1][2]).toBeTruthy();
  });

  it("si algo ha cambiado mientras tanto no se emite por otro importe: se calcula de nuevo", async () => {
    post.mockImplementation((r: string, c: Cuerpo) => (r === "/facturas/prever" ? Promise.resolve(prever(c, mas)) : r === "/facturas" ? Promise.reject(new ApiError("La factura sumaría 48,40 € y no 36,30 €.", 409, "factura.total_distinto")) : Promise.resolve([])));
    montar();
    await anadirNaranja();
    await waitFor(() => expect(totales()).toContain("Total36,30 €"));
    mas = { total: 48.4 };
    pulsar("Emitir factura");
    expect(await screen.findByText("La factura sumaría 48,40 € y no 36,30 €.")).toBeInTheDocument();
    await waitFor(() => expect(totales()).toContain("Total48,40 €"));
  });

  it("si no se puede calcular dice por qué, y deja a la vista lo de antes", async () => {
    let falla = false;
    post.mockImplementation((r: string, c: Cuerpo) => (r !== "/facturas/prever" ? Promise.resolve([]) : falla ? Promise.reject(new Error("La fecha de la factura no puede ser anterior a la última.")) : Promise.resolve(prever(c))));
    montar();
    await anadirNaranja();
    await waitFor(() => expect(totales()).toContain("Total36,30 €"));
    falla = true;
    escribir("Fecha de la factura", "2026-01-01");
    expect(await screen.findByText("La fecha de la factura no puede ser anterior a la última.")).toBeInTheDocument();
    expect(document.querySelector(".totales-documento")).toHaveClass("calculando");
  });
});

describe("Una factura como otra", () => {
  const linea = (descripcion: string, base: number, masLinea: Partial<LineaFactura> = {}): LineaFactura => ({ productoId: null, codigoIva: "IVA21", descripcion, cantidad: 1, precioUnitario: base, porcentajeDescuento: 0, porcentajeIva: 21, base, ...masLinea });
  const ORIGINAL = facturaDePrueba({
    formaPagoId: "fp2", almacenId: "a2", referencia: "PO-7", descuentoProntoPago: 2, observaciones: "De aquel día",
    lineas: [
      linea("Naranja de mesa", 32.5, { productoId: "nar", cantidad: 10, precioUnitario: 3.25, albaranId: "v1", albaranNumero: "ALB-1" }), linea("Montaje", 40), linea("Gestión", 2), linea("Portes (pedido PV-8)", 30), linea("Vale", -5),
      linea("Descuento por pronto pago (2%)", -1.45), linea("Impuesto especial sobre los envases", 0.9, { esImpuestoPlastico: true }),
    ],
  });
  const GESTION: DatosCargo = { concepto: "Gestión", valor: 2, codigoIva: "IVA21", calculo: "Importe", esAbono: false, destino: "Aparte", reparto: "PorImporte", base: "Neto", porDefecto: true } as DatosCargo;

  it("lleva los mismos artículos con los precios de hoy y lo escrito a mano con el suyo; lo que se calcula solo no se repite", async () => {
    datos["/facturas/f1"] = ORIGINAL;
    datos["/ventas/cargos/cliente/c1"] = [GESTION];
    montar("/facturas/nuevo?copia=f1");
    expect(await screen.findByText(/Copia de la FA2026\/000001/)).toBeInTheDocument();
    expect(screen.getByLabelText("Pedido o referencia del cliente")).toHaveValue("");
    await waitFor(() => expect(totales()).toContain("Vale-5,00 €"));
    pulsar("Emitir factura");
    await waitFor(() => expect(mandado("/facturas")).toBeDefined());
    const m = mandado("/facturas");
    expect(m).toMatchObject({ formaPagoId: "fp2", almacenId: "a2", referencia: "", observaciones: "Llamar antes", descuentoProntoPago: 2 });
    // Sigue facturada: su albarán no se cobra otra vez.
    expect(m.lineas).toMatchObject([{ productoId: "nar", cantidad: 10, precioUnitario: null, albaranId: null }, { descripcion: "Montaje", precioUnitario: 40 }, { descripcion: "Portes (pedido PV-8)", precioUnitario: 30 }]);
    expect(m.cargos.map((c: DatosCargo) => [c.concepto, c.valor, c.esAbono]).sort()).toEqual([["Gestión", 2, false], ["Vale", 5, true]]);
  });

  it("si se anuló, sus documentos vuelven a estar por facturar y se recupera de ellos, sin repetir sus cargos", async () => {
    datos["/facturas/f1"] = { ...ORIGINAL, estado: "Anulada" };
    datos["/ventas/cargos/cliente/c1"] = [GESTION];
    mas = { anadidas: [{ descripcion: "Portes", cantidad: 1, precioUnitario: 30, base: 30, codigoIva: "IVA21", porcentajeIva: 21 }] };
    montar("/facturas/nuevo?copia=f1");
    expect(await screen.findByText(/se han recuperado de nuevo/)).toBeInTheDocument();
    expect(screen.getByLabelText("Pedido o referencia del cliente")).toHaveValue("PO-7");
    await waitFor(() => expect(screen.queryByLabelText("Precio de Naranja de mesa")).toBeNull());
    pulsar("Emitir factura");
    await waitFor(() => expect(mandado("/facturas")).toMatchObject({ observaciones: "De aquel día", referencia: "PO-7" }));
    expect(mandado("/facturas").lineas.map((l: { descripcion: string; albaranId: string | null }) => [l.descripcion, l.albaranId])).toEqual([["Naranja de mesa", "v1"], ["Montaje", null]]);
  });

  it("solo se recupera lo que de verdad ha vuelto a quedar pendiente", () => {
    const deNaranja = linea("Naranja", 30, { productoId: "nar", cantidad: 6, albaranId: "v1" });
    const recuperar = (estado: string, lineas: LineaFactura[], documentos = [ALBARAN]) => [...recuperadasDeAnulada({ estado, lineas }, documentos).values()].map((l) => [l.origen!.lineaId, l.cantidad]);
    expect(recuperar("Emitida", [deNaranja])).toEqual([]);
    expect(recuperar("Anulada", [deNaranja])).toEqual([["lv1", 6]]);
    // De la misma quedan 10: la segunda ya no cabe, y va como un artículo suelto.
    expect(recuperar("Anulada", [deNaranja, { ...deNaranja }])).toEqual([["lv1", 6]]);
    expect(recuperar("Anulada", [deNaranja], [{ ...ALBARAN, impedimento: "Bloqueado" }])).toEqual([]);
    expect(copiaDeFactura({ id: "f", lineas: [deNaranja] }, [])).toMatchObject({ lineas: [{ productoId: "nar", aMano: false }], cargos: [] });
  });

  it("lo que se le paga a otro, o lleva su cuenta o su comisión, vuelve como cargo con todo ello", () => {
    const portes = linea("Portes", 38, { cuentaContable: "75900001", acreedorId: "v7", acreedorNombre: "Transportes Vega", sinComision: true });
    const { lineas, cargos } = copiaDeFactura({ id: "f", lineas: [linea("Montaje", 40), portes, linea("Rápel", -5, { sinComision: true })] }, []);
    expect(lineas.map((l) => l.descripcion)).toEqual(["Montaje"]);
    expect(cargos).toMatchObject([
      { concepto: "Portes", valor: 38, esAbono: false, calculo: "Importe", destino: "Aparte", cuenta: "75900001", acreedorId: "v7", acreedorNombre: "Transportes Vega", sinComision: true }, { concepto: "Rápel", valor: 5, esAbono: true, sinComision: true },
    ]);
  });

  it("los conceptos de una línea vuelven a la suya, calculados como estaban", () => {
    const lineas = [
      linea("Naranja", 200, { id: "n", productoId: "nar", cantidad: 100, precioUnitario: 2 }),
      linea("Lavado (por kilo)", 10, { id: "c1", cantidad: 100, precioUnitario: 0.1, calculoCargo: "PorKilo", cargoDeLineaId: "n" }), linea("Bonificación", -5, { id: "c2", calculoCargo: "Porcentaje", cargoDeLineaId: "n" }),
      linea("Montaje", 40, { id: "m" }), linea("Seguro", 3, { id: "c3", calculoCargo: "Importe" }), linea("Suelto", 7, { id: "c4", calculoCargo: "Importe", cargoDeLineaId: "ya-no-esta" }),
    ];
    const copia = copiaDeFactura({ id: "f", lineas }, []);
    expect(copia.lineas.map((l) => l.descripcion)).toEqual(["Naranja", "Montaje"]);
    expect(copia.cargos.map((c) => [c.concepto, c.calculo, c.valor, c.esAbono, c.lineaId ?? null])).toEqual([
      ["Lavado", "PorKilo", 0.1, false, copia.lineas[0].clave], ["Bonificación", "Porcentaje", 2.5, true, copia.lineas[0].clave], ["Seguro", "Importe", 3, false, null], ["Suelto", "Importe", 7, false, null],
    ]);
  });

  it("los suplidos vuelven con su justificante, menos los que se aplican siempre", () => {
    const suplido = (concepto: string, importe: number, mas = {}) => ({ id: concepto, concepto, importe, ...mas });
    const tasas = suplido("Tasas", 35.5, { justificante: "DUA 1", cuentaContable: "5550001", acreedorId: "v7", acreedorNombre: "Gestoría Mar" });
    const { cargos } = copiaDeFactura({ id: "f", lineas: [linea("Montaje", 40)], suplidos: [tasas, suplido("Tasa de residuos", 5), suplido("Timbre", 2)] },
      [{ ...GESTION, concepto: "Tasa de residuos", destino: "Suplido" }], new Map(), ["Timbre"]);
    expect(cargos).toEqual([expect.objectContaining({ concepto: "Tasas", valor: 35.5, destino: "Suplido", calculo: "Importe", justificante: "DUA 1", cuenta: "5550001", acreedorId: "v7", acreedorNombre: "Gestoría Mar" })]);
  });

  it("los que iban dentro del precio o en el coste vuelven con lo que sumaban, menos los que se aplican siempre", () => {
    const vega = { id: "v7", nombre: "Transportes Vega" };
    const con = (cantidad: number, porcentajeDescuento: number, transporte: number) => linea("Naranja", 30, {
      productoId: "nar", cantidad, porcentajeDescuento,
      cargos: [{ concepto: "Transporte", destino: "EnElPrecio", porUnidad: transporte, acreedor: vega, sinComision: true }, { concepto: "Montaje", destino: "SoloCoste", porUnidad: -0.5 }, { concepto: "Gestión", destino: "EnElPrecio", porUnidad: 1 }],
    });
    const { lineas, cargos } = copiaDeFactura({ id: "f", lineas: [con(10, 0, 0.8), con(20, 10, 1)] }, [GESTION]);
    expect(lineas).toHaveLength(2);
    expect(cargos.map((c) => [c.concepto, c.destino, c.calculo, c.valor, c.esAbono, c.acreedorId, !!c.sinComision])).toEqual([["Transporte", "EnElPrecio", "Importe", 26, false, "v7", true], ["Montaje", "SoloCoste", "Importe", 15, true, undefined, false]]);
  });
});

describe("Lo que se propone y se avisa según los documentos", () => {
  const de = (...documentos: DocumentoRecuperable[]) => documentos.flatMap((d) => d.lineas.map((l) => lineaRecuperada(d, l)));

  it("la cabecera es la de los documentos si coinciden y, si no, la del cliente", () => {
    const otro = documento("v3", "Albarán", "ALB-3", [sinFacturar("lv3", "Limón")], { fecha: "2026-12-09", comercialId: "co9", direccionEnvio: "Otra", observaciones: "Frágil", formaPagoId: "fp1" });
    const para = { propuesta: PARA.propuesta, documentos: [ALBARAN, otro, PEDIDO] };
    expect(propuestaDeFactura(para, de(ALBARAN, otro), "2026-12-20")).toMatchObject({ fechaOperacion: "2026-12-09", comercialId: "co1", direccionEnvio: "", observaciones: "Frágil", referencia: "", almacenId: "a2", formaPagoId: "" });
    expect(propuestaDeFactura(para, de(PEDIDO), "2026-12-20")).toMatchObject({ fechaOperacion: "2026-12-20", comercialId: "co2", referencia: "PO-8", formaPagoId: "fp2" });
    expect(propuestaDeFactura(para, [], "2026-12-20")).toMatchObject({ comercialId: "co1", incoterm: "CPT", portes: "Pagados", observaciones: "Llamar antes", referencia: "" });
  });

  it("avisa si el cliente las quiere separadas o se juntan entregas de varios meses", () => {
    const enero = documento("v4", "Albarán", "ALB-4", [sinFacturar("lv4", "Limón")], { fecha: "2026-11-30", direccionEnvio: "Otra" });
    const todos = [ALBARAN, enero, PEDIDO];
    expect(avisoFacturasSeparadas("TodoJunto", de(...todos), todos)).toBeNull();
    expect(avisoFacturasSeparadas("PorAlbaran", de(...todos), todos)).toBe("El cliente tiene configurada una factura por albarán y esta incluye ALB-1 y ALB-4.");
    expect(avisoFacturasSeparadas("PorReferencia", de(...todos), todos)).toBe("El cliente tiene configurada una factura por referencia y esta incluye PO-7 y PO-8.");
    expect(avisoFacturasSeparadas("PorDireccion", de(...todos), todos)).toBe("El cliente tiene configurada una factura por dirección de envío y esta incluye Muelle 9 y Otra.");
    expect(avisoFacturasSeparadas("PorPedido", de(ALBARAN), todos)).toBeNull();
    expect(avisoVariosMeses(de(...todos), todos)).toMatch(/^Entregas de 2 meses distintos/);
    expect(avisoVariosMeses(de(ALBARAN, PEDIDO), todos)).toBeNull();
  });
});
