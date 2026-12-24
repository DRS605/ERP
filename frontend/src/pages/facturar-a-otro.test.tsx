// V2d1: lo que recibe un cliente y paga otro, en su ficha, en los documentos de venta, al facturar y en las listas.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import type { ReactNode } from "react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { impedimentoFacturar, type ResumenAlbaran } from "../lib/albaranesVenta";
import type { Articulo } from "../lib/articulos";
import { NINGUNO } from "../lib/cabeceraVenta";
import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import { lineaRecuperada, type DocumentoRecuperable, type LineaEnAlbaran, type LineaRecuperable } from "../lib/lineasAlbaran";
import { aQuienSeFactura, avisoOtrosPagadores, lineasConOtroIva } from "../lib/pagadorVenta";
import { AlbaranesVenta } from "./AlbaranesVenta";
import { Clientes } from "./Clientes";
import { Facturas } from "./Facturas";
import { PedidosVenta } from "./PedidosVenta";
import { Presupuestos } from "./Presupuestos";

const CENTRAL = { id: "p", nombre: "Central SA" };
const TIENDA = { id: "c1", sujetoId: "s1", codigo: "C-1", nombre: "Tienda Uno", facturarAId: "p", facturarANombre: "Central SA" };
const NARANJA = { id: "nar", referencia: "N-1", nombre: "Naranja", precioUnitario: 3, codigoIva: "IVA4", controlarStock: false, unidad: null } as unknown as Articulo;
const recuperable = (id: string, descripcion: string, mas: Partial<LineaRecuperable> = {}): LineaRecuperable =>
  ({ id, productoId: "nar", descripcion, cantidad: 10, cantidadServida: 0, pendienteServir: 10, precioUnitario: 3, porcentajeDescuento: 0, codigoIva: "IVA4", referenciaCliente: null, esKit: false, ...mas });
const documento = (id: string, tipo: DocumentoRecuperable["tipo"], numeroCompleto: string, cliente: { id: string; nombre: string }, facturarA: typeof CENTRAL | null, mas: Partial<DocumentoRecuperable> = {}): DocumentoRecuperable => ({
  id, tipo, numeroCompleto, fecha: "2026-12-04", validez: null, total: 30, comercialId: null, almacenId: null, direccionEnvio: null, incoterm: null, transportistaId: null, portes: "NoAplica", centroCosteId: null, formaPagoId: null,
  observaciones: null, referencia: null, lineas: [recuperable(`l${id}`, `Naranja de ${cliente.nombre}`)], cliente, facturarA, ...mas,
});
const propuesta = (forma: string, facturarA: typeof CENTRAL | null) => ({ comercialId: null, transportistaId: null, incoterm: null, portes: "NoAplica", observaciones: null, formaPago: { id: "fp", nombre: forma }, proximoReparto: null, facturarA });
const pedido = (mas: Record<string, unknown> = {}) => ({
  id: "o1", estado: "Confirmado", situacion: "Confirmado", numeroCompleto: "PV-1", clienteId: "c1", clienteNombre: "Tienda Uno", fecha: "2026-12-02", fechaEntrega: null, referencia: null, facturaIds: [], comercialId: null, comercialNombre: null,
  almacenId: null, direccionEnvio: null, incoterm: null, transportistaId: null, portes: "NoAplica", formaPagoId: null, formaPagoCliente: "Giro 60 días", solicitadoPor: null, via: null, urgente: false, observaciones: null, notasInternas: null,
  total: 30, servidoCompleto: false, puedeCambiarse: true, conMovimiento: false, hayQueFacturar: true, cargos: [], totales: null, carga: null, facturarAId: "p", facturarANombre: "Central SA",
  lineas: [{
    id: "l1", productoId: "nar", descripcion: "Naranja", cantidad: 10, precioUnitario: 3, porcentajeDescuento: 0, codigoIva: "IVA4", base: 30, cantidadServida: 0, cantidadFacturada: 0, cantidadSinFactura: 0, cantidadAnulada: 0, pendienteServir: 10,
    reservado: 0, conMovimiento: false,
  }], ...mas,
});
const albaran = (n: number, mas: Partial<ResumenAlbaran> = {}): ResumenAlbaran => ({
  id: `v${n}`, numeroCompleto: `ALB-${n}`, fecha: `2026-12-0${n}`, clienteId: `c${n}`, clienteNombre: `Tienda ${n}`, referencia: null, estado: "PendienteFacturar", comercialNombre: null, almacenNombre: null, transportistaNombre: null, direccionEnvio: null,
  lineas: 1, sinPrecio: 0, base: 30, basePendiente: 30, pedidos: [], facturas: [], facturarAId: "p", facturarANombre: "Central SA", ...mas,
});
const entregado = (n: number) => ({
  ...albaran(n), comercialId: null, almacenId: null, incoterm: null, transportistaId: null, portes: "NoAplica", matricula: null, conductor: null, fechaSalida: null, fechaLlegada: null, centroCosteId: null, observaciones: null, notasInternas: null, bultos: null,
  pesoKg: null, motivoCierre: null, cerradoEn: null, creadoEn: "2026-12-04T08:00:00Z", cartas: [], presupuestos: [], mencionPlastico: null, totales: null, formaPagoId: null, formaPagoCliente: "Giro 60 días", cargos: [],
  lineas: [{ id: `la${n}`, lineaPedidoId: null, pedidoId: null, productoId: "nar", descripcion: `Naranja ${n}`, cantidad: 10, precioUnitario: 3, porcentajeDescuento: 0, codigoIva: "IVA4", base: 30, cantidadFacturada: 0, pendienteFacturar: 10, lotes: [] }],
});

let datos: Record<string, unknown>;
beforeEach(() => {
  [get, post, put, archivo].forEach((f) => f.mockReset());
  datos = {
    "/pedidos-venta/lista": { pedidos: [], hayMas: false }, "/pedidos-venta/nuevo": { propuesta: propuesta("Giro 60 días", CENTRAL), abiertos: [], documentos: [] }, "/pedidos-venta/o1": pedido(),
    "/albaranes-venta": { albaranes: [], hayMas: false }, "/albaranes-venta/nuevo": { propuesta: propuesta("Giro 60 días", CENTRAL), documentos: [] }, "/albaranes-venta/v1": entregado(1), "/albaranes-venta/v2": entregado(2),
    "/presupuestos/lista": { presupuestos: [], hayMas: false }, "/presupuestos/nuevo": { propuesta: propuesta("Giro 60 días", CENTRAL), diasValidez: 30, abiertos: [] },
    "/clientes/buscar": { elementos: [TIENDA, { id: "p", codigo: "C-9", nombre: "Central SA" }, { id: "x", codigo: "C-X", nombre: "Lyon Fruits" }] },
    "/clientes/c1": TIENDA, "/clientes/p": { id: "p", codigo: "C-9", nombre: "Central SA", sujetoId: "sp", recargoEquivalencia: true }, "/clientes/x": { id: "x", codigo: "C-X", nombre: "Lyon Fruits", regimenIva: "Intracomunitario" },
    "/ventas/forma-pago/c1": { formaPago: { id: "f1", nombre: "Contado" } }, "/ventas/forma-pago/x": { formaPago: null },
    "/tipos-iva": [
      { codigo: "IVA4", nombre: "IVA 4%", porcentaje: 4, activo: true, clase: "Ordinario", repercute: true }, { codigo: "IVA21", nombre: "IVA 21%", porcentaje: 21, activo: true, clase: "Ordinario", repercute: true },
      { codigo: "INTRA", nombre: "Intracomunitaria", porcentaje: 0, activo: true, clase: "Intracomunitario" },
    ],
    "/productos/buscar": { elementos: [NARANJA] }, "/productos/nar": NARANJA,
  };
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string) => Promise.resolve(r === "/precios-venta" || r === "/ventas/cargos/calcular" ? [] : { ...pedido(), ...entregado(1), id: "o1" }));
  put.mockImplementation(() => Promise.resolve(pedido()));
});
function montar(ruta: string, raiz: string, pagina: ReactNode) {
  const router = createMemoryRouter([{ path: `${raiz}/:id?`, element: pagina }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const boton = (nombre: string | RegExp) => screen.getByRole("button", { name: nombre });
const pulsar = (nombre: string | RegExp) => fireEvent.click(boton(nombre));
const buscar = async (etiqueta: string, texto: string, cual: RegExp) => {
  fireEvent.change(await screen.findByLabelText(etiqueta), { target: { value: texto } });
  fireEvent.mouseDown(await screen.findByRole("option", { name: cual }));
};
const mandado = (ruta: string) => post.mock.calls.filter((c) => c[0] === ruta).pop()?.[1];
const seFacturaA = () => screen.queryByText("Facturar a", { selector: ".elegido-documento span" })?.closest("p")?.querySelector("strong")?.textContent;

describe("El documento de un cliente que paga otro", () => {
  it("el pedido sale con quien lo paga, con su forma de pago y su recargo, y se puede dejar en el que lo recibe", async () => {
    montar("/pedidos-venta/nuevo", "/pedidos-venta", <PedidosVenta />);
    await buscar("Cliente", "tie", /Tienda Uno/);
    await waitFor(() => expect(seFacturaA()).toBe("Central SA"));
    expect(screen.getByRole("option", { name: "Según cliente de facturación · Giro 60 días" })).toBeInTheDocument();
    await buscar("Añadir un artículo", "nar", /Naranja/);
    await screen.findByLabelText("Cantidad de Naranja");
    // El precio sale de su tarifa; el impuesto de los envases, de quien lo paga.
    await waitFor(() => expect(post).toHaveBeenCalledWith("/precios-venta", expect.objectContaining({ clienteId: "c1", facturarAId: "p" })));

    pulsar("Facturar al receptor");
    expect(await screen.findByRole("option", { name: "Según cliente · Contado" })).toBeInTheDocument();
    expect(seFacturaA()).toBeUndefined();
    pulsar("Confirmar pedido");
    await waitFor(() => expect(mandado("/pedidos-venta")).toMatchObject({ clienteId: "c1", facturarAId: NINGUNO }));
  });

  it("los cargos que se añaden al facturar son los de quien lo paga", async () => {
    const cargo = (concepto: string) => [{ concepto, valor: 6, codigoIva: "IVA21", calculo: "Importe", esAbono: false, destino: "Aparte", reparto: "PorImporte", base: "Neto", porDefecto: true }];
    Object.assign(datos, { "/ventas/cargos/cliente/c1": cargo("Reparto a tienda"), "/ventas/cargos/cliente/p": cargo("Gestión de la central") });
    montar("/pedidos-venta/nuevo", "/pedidos-venta", <PedidosVenta />);
    await buscar("Cliente", "tie", /Tienda Uno/);
    await buscar("Añadir un artículo", "nar", /Naranja/);
    expect(await screen.findByText(/Se añade al facturar: Gestión de la central/)).toBeInTheDocument();
    pulsar("Facturar al receptor");
    expect(await screen.findByText(/Se añade al facturar: Reparto a tienda/)).toBeInTheDocument();
  });

  it("a quien no le va igual el IVA se le pone otra vez a las líneas, y al volver recuperan el de su artículo", async () => {
    montar("/albaranes/nuevo", "/albaranes", <AlbaranesVenta />);
    await buscar("Cliente", "tie", /Tienda Uno/);
    await waitFor(() => expect(seFacturaA()).toBe("Central SA"));
    await buscar("Añadir un artículo", "nar", /Naranja/);
    expect(await screen.findByLabelText("Impuesto de Naranja")).toHaveValue("IVA4");
    pulsar("Cambiar cliente de facturación");
    await buscar("Facturar a", "lyon", /Lyon Fruits/);
    await waitFor(() => expect(seFacturaA()).toBe("Lyon Fruits"));
    // Con el del régimen del que paga no hay nada que elegir.
    await waitFor(() => expect(screen.queryByLabelText("Impuesto de Naranja")).toBeNull());
    expect(screen.getByTitle("Intracomunitaria")).toBeInTheDocument();
    pulsar("Facturar al receptor");
    await waitFor(() => expect(screen.getByLabelText("Impuesto de Naranja")).toHaveValue("IVA4"));
    pulsar("Facturar a otro cliente");
    pulsar("Restaurar");
    expect(boton("Facturar a otro cliente")).toBeInTheDocument();
  });

  it("el presupuesto lo dice igual", async () => {
    montar("/presupuestos/nuevo", "/presupuestos", <Presupuestos />);
    await buscar("Cliente", "tie", /Tienda Uno/);
    await waitFor(() => expect(seFacturaA()).toBe("Central SA"));
    // Elegir al que lo recibe es dejarlo en él.
    pulsar("Cambiar cliente de facturación");
    await buscar("Facturar a", "tie", /Tienda Uno/);
    await waitFor(() => expect(seFacturaA()).toBeUndefined());
  });

  it("en el pedido guardado se cambia mientras no se haya entregado nada", async () => {
    montar("/pedidos-venta/o1", "/pedidos-venta", <PedidosVenta />);
    await waitFor(() => expect(seFacturaA()).toBe("Central SA"));
    pulsar("Facturar al receptor");
    await waitFor(() => expect(seFacturaA()).toBeUndefined());
    pulsar(/^Guardar/);
    await waitFor(() => expect(put).toHaveBeenCalledWith("/pedidos-venta/o1", expect.objectContaining({ facturarAId: NINGUNO }), undefined));
  });

  it("con algo entregado, el pedido solo lo dice", async () => {
    datos["/pedidos-venta/o1"] = pedido({ conMovimiento: true, estado: "Servido", situacion: "ServidoParcial" });
    montar("/pedidos-venta/o1", "/pedidos-venta", <PedidosVenta />);
    expect((await screen.findAllByText("Central SA")).length).toBeGreaterThan(0);
    expect(screen.queryByRole("button", { name: "Cambiar cliente de facturación" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Facturar al receptor" })).toBeNull();
  });

  it("lo que ya está movido conserva su IVA, y se avisa de los documentos que iban a otro", () => {
    const linea = (mas: Partial<LineaEnAlbaran>) => ({ productoId: "nar", codigoIva: "INTRA", facturada: 0, movida: false, ...mas }) as LineaEnAlbaran;
    const suyos = new Map([["nar", "IVA4"]]);
    const antes = { codigo: "INTRA", porcentaje: 0 } as never;
    expect(lineasConOtroIva([linea({}), linea({ productoId: "otro" }), linea({ codigoIva: "IVA21" }), linea({ facturada: 2 }), linea({ movida: true })] as LineaEnAlbaran[], antes, suyos, "IVA21").map((l) => l.codigoIva))
      .toEqual(["IVA4", "IVA21", "IVA21", "INTRA", "INTRA"]);
    const [a, b] = [documento("a", "Pedido", "22", TIENDA, CENTRAL), documento("b", "Presupuesto", "7", TIENDA, null)];
    const lineas = [a, b].map((d) => lineaRecuperada(d, d.lineas[0]));
    expect(avisoOtrosPagadores(lineas, [a, b], "p")).toBe("El presupuesto 7 iba a facturarse a este mismo cliente.");
    expect(avisoOtrosPagadores(lineas, [a, b], "")).toBe("El pedido 22 iba a facturarse a Central SA.");
    expect([aQuienSeFactura(""), aQuienSeFactura("p")]).toEqual([NINGUNO, "p"]);
  });
});

describe("Facturar a quien lo paga", () => {
  it("albaranes de varios clientes que paga el mismo van en una factura, y se ve de quién es cada uno", async () => {
    datos["/albaranes-venta"] = { albaranes: [albaran(1), albaran(2), albaran(3, { facturarAId: null, facturarANombre: null })], hayMas: false };
    montar("/albaranes", "/albaranes", <AlbaranesVenta />);
    expect((await screen.findByText("ALB-1")).closest("tr")).toHaveTextContent("Facturar a Central SA");
    [1, 2, 3].forEach((n) => fireEvent.click(screen.getByLabelText(`Seleccionar ALB-${n}`)));
    expect(screen.getByText("Los albaranes se facturan a clientes distintos: se necesita una factura por cliente.")).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Seleccionar ALB-3"));
    fireEvent.click(within(screen.getByRole("toolbar")).getByText("Facturar"));
    const dialogo = await screen.findByRole("dialog");
    expect(await within(dialogo).findByText("Central SA")).toBeInTheDocument();
    expect(within(dialogo).getByText("Tienda 1")).toBeInTheDocument();
    expect(within(dialogo).getByText("Tienda 2")).toBeInTheDocument();
    // Lo que se propone (forma de pago, fechas) es de quien lo paga.
    expect(get.mock.calls.some((c) => String(c[0]).startsWith("/clientes/p"))).toBe(true);
    expect(impedimentoFacturar([albaran(1), albaran(2, { clienteId: "p", facturarAId: null })])).toBeNull();
  });

  it("al hacer una factura a mano se propone al que lo paga, con lo de aquel cliente por delante", async () => {
    const PARA = { propuesta: propuesta("Giro 60 días", null), facturas: "TodoJunto", actividadNegocioId: null, porcentajeIrpf: 0, descuentoProntoPago: 0, recargoEquivalencia: false };
    get.mockImplementation((r: string) => Promise.resolve(
      r.startsWith("/facturas/nueva") ? (r.includes("clienteId=p") ? { ...PARA, facturarA: null, documentos: [documento("v1", "Albarán", "ALB-1", TIENDA, CENTRAL), documento("v2", "Albarán", "ALB-2", { id: "c2", nombre: "Tienda Dos" }, CENTRAL)] } : { ...PARA, facturarA: CENTRAL, documentos: [] })
        : r.startsWith("/facturas/lista") ? { facturas: [], hayMas: false } : datos[r.split("?")[0]] ?? []));
    montar("/facturas/nuevo?cliente=c1", "/facturas", <Facturas />);
    expect(await screen.findByText("Las entregas a Tienda Uno se facturan a Central SA.")).toBeInTheDocument();
    pulsar("Facturar a Central SA");
    fireEvent.click(await screen.findByRole("button", { name: /^Recuperar de sus albaranes, pedidos y presupuestos/ }));
    const dialogo = await screen.findByRole("dialog");
    expect(within(dialogo).getByLabelText("Entregado a")).toHaveValue("c1");
    expect(within(dialogo).getByLabelText("Seleccionar todas las líneas del albarán ALB-1")).toBeInTheDocument();
    expect(within(dialogo).queryByLabelText("Seleccionar todas las líneas del albarán ALB-2")).toBeNull();
    fireEvent.change(within(dialogo).getByLabelText("Entregado a"), { target: { value: "" } });
    fireEvent.click(within(dialogo).getByLabelText("Seleccionar todas las líneas del albarán ALB-2"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Añadir a la factura" }));
    expect(await screen.findByText(/ALB-2/, { selector: ".mono" })).toBeInTheDocument();
    expect(document.body.textContent).toContain("de Tienda Dos");
  });

  it("desde un documento, la factura es de quien lo paga", async () => {
    datos["/facturas/nueva"] = { propuesta: propuesta("Giro 60 días", null), facturarA: null, facturas: "TodoJunto", actividadNegocioId: null, porcentajeIrpf: 0, descuentoProntoPago: 0, recargoEquivalencia: false, documentos: [documento("v1", "Albarán", "ALB-1", TIENDA, CENTRAL)] };
    datos["/facturas/lista"] = { facturas: [], hayMas: false };
    montar("/facturas/nuevo?albaran=v1", "/facturas", <Facturas />);
    await waitFor(() => expect(get.mock.calls.some((c) => String(c[0]).startsWith("/facturas/nueva?clienteId=p"))).toBe(true));
    expect((await screen.findAllByText("Central SA")).length).toBeGreaterThan(0);
  });

  it("la lista y la ficha de la factura dicen quién lo recibió", async () => {
    datos["/facturas/lista"] = { hayMas: false, facturas: [facturaEnLista({ clienteNombre: "Central SA", entregadoA: ["Tienda Uno"] }), facturaEnLista({ id: "f2", numeroCompleto: "FA-2", entregadoA: ["A", "B", "C"] })] };
    const linea = facturaDePrueba().lineas[0];
    datos["/facturas/f1"] = facturaDePrueba({ clienteNombre: "Central SA", entregadoA: "Tienda Uno", lineas: [{ ...linea, entregadoAId: "c1", entregadoANombre: "Tienda Uno" }] });
    datos["/facturas/f1/cobro"] = { total: 121, cobrado: 0, pendiente: 121, situacion: "PorCobrar", vencimientos: [], cobros: [] };
    const router = montar("/facturas", "/facturas", <Facturas />);
    expect(await screen.findByText("Entregado a Tienda Uno")).toBeInTheDocument();
    expect(screen.getByText("Entregado a 3 clientes")).toBeInTheDocument();
    await router.navigate("/facturas/f1");
    expect(await screen.findByText("Entregado a")).toBeInTheDocument();
    fireEvent.click(await screen.findByText("Tienda Uno"));
    await waitFor(() => expect(router.state.location.pathname).toBe("/clientes/c1"));
  });
});

describe("La ficha del cliente", () => {
  const FICHA = { ...TIENDA, nifFiscal: "A58818501", pais: "ES", activo: true, portes: "NoAplica", regimenIva: "General", porcentajeIrpfDefecto: 0, descuentoProntoPago: 0, tipo: null };
  const enComercial = async () => fireEvent.click(await screen.findByRole("tab", { name: "Comercial" }));
  beforeEach(() => {
    datos["/clientes"] = [FICHA];
    datos["/clientes/c1"] = FICHA;
  });

  it("se elige a quién se factura, o que sea al mismo cliente", async () => {
    datos["/clientes/c1"] = { ...FICHA, facturarAId: null, facturarANombre: null };
    datos["/clientes"] = [datos["/clientes/c1"]];
    montar("/clientes/c1", "/clientes", <Clientes />);
    await enComercial();
    expect(screen.getByText("Al mismo cliente")).toBeInTheDocument();
    pulsar("Seleccionar cliente de facturación");
    await buscar("Facturar a", "cen", /Central SA/);
    expect(await screen.findByText(/La factura, el IVA, la forma de pago y el riesgo corresponden a Central SA/)).toBeInTheDocument();
    pulsar(/^Guardar/);
    await waitFor(() => expect(put).toHaveBeenCalledWith("/clientes/c1", expect.objectContaining({ facturarAId: "p" })));
  });

  it("en la de quien paga salen los clientes cuyas entregas se le facturan", async () => {
    datos["/clientes/c1/facturados"] = [{ id: "c2", codigo: "C-2", nombre: "Tienda Dos", poblacion: "Alzira", activo: false }];
    const router = montar("/clientes/c1", "/clientes", <Clientes />);
    await enComercial();
    const suyos = await screen.findByRole("region", { name: "Clientes facturados a este cliente" });
    expect(suyos).toHaveTextContent("Tienda Dos C-2 · Alzira · De baja");
    expect(screen.queryByText("Al mismo cliente")).toBeNull();
    fireEvent.click(within(suyos).getByText("Tienda Dos"));
    await waitFor(() => expect(router.state.location.pathname).toBe("/clientes/c2"));
  });
});
