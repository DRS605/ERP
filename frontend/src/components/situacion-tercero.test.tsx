import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { eur as eurConEspacioDuro } from "../lib/format";
import { contar, nombreEstadoPedidoVenta, slug, textoBloqueo, variacion } from "../lib/situacion";
import type { SituacionCliente, SituacionProveedor } from "../lib/situacion";

const { get, archivo } = vi.hoisted(() => ({ get: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, archivo } }));

import { PestanaSituacionCliente, PestanaSituacionProveedor } from "./SituacionTercero";

// T7e2a: pestaña «Situación» de la ficha de cliente y de proveedor, con su impreso.

// Testing Library compara el texto con los espacios normalizados: el espacio duro antes del € pasa a ser uno normal.
const eur = (n: number) => eurConEspacioDuro(n).replace(/\s/g, " ");

const CABECERA = {
  id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: null, nif: "A58818501",
  domicilio: "Av. de Elvas 12, 06006 Badajoz", telefono: "924 000 000", movil: null, email: "compras@levante.es",
  formaPago: "Transferencia 30 días", comercial: "Luis Pardo", zona: "Vegas Bajas", tipo: "Mayorista", activo: true, limite: 1000,
};

const ACTIVIDAD = {
  lado: "Clientes" as const, terceroId: "c1", ejercicio: 2026, hasta: "2026-12-21", documentos: 2, base: 400, total: 484,
  baseAnteriorMismoPeriodo: 320, baseAnterior: 500, variacion: 25, pendiente: 484, documentosPendientes: 1,
  ultimoDocumento: "2026-11-02",
  recientes: [{ id: "f1", numero: "FV-2026/0007", concepto: "Pedido PV-2026/0003", fecha: "2026-11-02", total: 484, pendiente: 484, estado: "Emitida" }],
};

const CLIENTE: SituacionCliente = {
  cliente: CABECERA,
  aLaFecha: "2026-12-21",
  riesgo: {
    clienteId: "c1", aLaFecha: "2026-12-21", limite: 1000, avalVigente: 0, vencido: 484, porVencer: 0, abonosPendientes: 0, carteraInicial: 0,
    servidoSinFacturar: 363, pedidoSinServir: 363, incluyeServidoSinFacturar: true, incluyePedidosSinServir: true,
    riesgo: 1210, disponible: -210, porcentajeConsumido: 121, descubierto: 210, estado: "Superado",
    facturas: [{ id: "f1", numero: "FV-2026/0007", tipo: "Ordinaria", fechaEmision: "2026-11-02", proximoVencimiento: "2026-12-02", total: 484, pendiente: 484, vencido: 484, diasVencido: 19 }],
    partidasCartera: [],
    pedidos: [{ pedidoId: "p1", numeroCompleto: "PV-2026/0003", fecha: "2026-10-30", estado: "Servido", servidoSinFacturar: 363, sinServir: 363 },
      { pedidoId: null, albaranId: "a9", numeroCompleto: "AV-2026/0012", fecha: "2026-12-11", estado: "PendienteFacturar", servidoSinFacturar: 0, sinServir: 0 }],
    avales: [],
    historial: [],
  },
  albaranes: [{ albaranId: "a2", numeroCompleto: "AV-2026/0011", fecha: "2026-12-10", referencia: "SEGUNDA", pedidoId: "p1", pedidoNumero: "PV-2026/0003", estado: "PendienteValorar", base: 300, importe: 363 }],
  totalAlbaranes: 363,
  presupuestos: [
    { id: "q1", numeroCompleto: "PR-2026/0004", fecha: "2026-12-15", validez: "2027-01-14", total: 121, caducado: false },
    { id: "q0", numeroCompleto: "PR-2026/0001", fecha: "2026-09-01", validez: "2026-10-01", total: 50, caducado: true },
  ],
  totalPresupuestos: 121,
  actividad: ACTIVIDAD,
  bloqueos: [{ proceso: "Ventas", procesoNombre: "ventas", nivel: "Aviso", motivo: "Revisar el riesgo antes de servir", fechaFin: "2027-01-31" }],
};

const PROVEEDOR: SituacionProveedor = {
  proveedor: { ...CABECERA, id: "p1", codigo: "3", nombre: "Envases del Turia SL", comercial: null, zona: null, tipo: "Acreedor · Suministros", limite: 500 },
  aLaFecha: "2026-12-21",
  esAcreedor: true,
  limite: 500,
  pendientePago: 726,
  vencido: 242,
  porVencer: 484,
  disponible: -226,
  porcentajeConsumido: 145.2,
  estado: "Superado",
  vencimientos: [
    { gastoId: "g1", concepto: "Envases", numeroFacturaProveedor: "E-889", fechaGasto: "2026-10-01", numero: 1, totalPlazos: 3, fecha: "2026-11-01", importe: 242, pendiente: 242, diasVencido: 50 },
    { gastoId: "g1", concepto: "Envases", numeroFacturaProveedor: "E-889", fechaGasto: "2026-10-01", numero: 2, totalPlazos: 3, fecha: "2027-01-01", importe: 242, pendiente: 242, diasVencido: 0 },
    { gastoId: "g2", concepto: "Portes de octubre", numeroFacturaProveedor: null, fechaGasto: "2026-12-01", numero: 1, totalPlazos: 1, fecha: "2027-01-15", importe: 242, pendiente: 242, diasVencido: 0 },
  ],
  compras: {
    recibidoSinFacturar: 200, pendienteRecibir: 200, pendienteFacturar: 400,
    pedidos: [{ pedidoId: "pc1", numeroCompleto: "PC-2026/0002", fecha: "2026-11-20", estado: "En curso", total: 1210, recibidoSinFacturar: 200, pendienteRecibir: 200, pendienteFacturar: 400 }],
    albaranes: [{ albaranId: "ac2", numeroCompleto: "AC-2026/0005", fecha: "2026-12-12", referencia: "ALB-2", pedidoId: "pc1", pedidoNumero: "PC-2026/0002", base: 200 }],
  },
  actividad: { ...ACTIVIDAD, lado: "Proveedores", terceroId: "p1", base: 600, variacion: null, baseAnteriorMismoPeriodo: 0, recientes: [] },
  bloqueos: [{ proceso: "Pagos", procesoNombre: "pagos", nivel: "Bloqueo", motivo: "Factura en disputa", fechaFin: null }],
};

let pdf: Blob;
beforeEach(() => {
  get.mockReset();
  archivo.mockReset();
  pdf = new Blob(["%PDF-1.4"], { type: "application/pdf" });
  archivo.mockResolvedValue(pdf);
  URL.createObjectURL = vi.fn(() => "blob:situacion");
  URL.revokeObjectURL = vi.fn();
});
afterEach(() => vi.useRealTimers());

const cifra = (titulo: string) => {
  const bloque = within(screen.getByLabelText("Cifras de la situación")).getByText(titulo).closest(".cifra-riesgo");
  if (!bloque) throw new Error(`sin cifra ${titulo}`);
  return bloque as HTMLElement;
};
const seccion = (titulo: string) => screen.getByRole("region", { name: titulo });

describe("Pestaña Situación del cliente", () => {
  it("muestra el riesgo, lo abierto y los avisos del cliente", async () => {
    get.mockResolvedValue(CLIENTE);
    render(<PestanaSituacionCliente clienteId="c1" />);

    expect(screen.getByText("Calculando la situación…")).toBeTruthy();
    await screen.findByText("Situación a 21/12/2026 en la empresa activa");
    expect(get).toHaveBeenCalledWith("/clientes/c1/situacion");

    // Avisos: riesgo superado y el aviso de ventas con su fecha de fin.
    expect(screen.getByText(`Riesgo superado: ${eur(1210)} sobre un límite de ${eur(1000)}.`).className).toBe("aviso error");
    expect(screen.getByText("Aviso en ventas hasta el 31/01/2027: Revisar el riesgo antes de servir").className).toBe("aviso");

    // Cifras.
    const riesgo = cifra("Riesgo");
    expect(within(riesgo).getByText(eur(1210)).className).toBe("cifra-valor neg");
    expect(within(riesgo).getByText(`121 % de ${eur(1000)} · Límite superado`)).toBeTruthy();
    expect(within(cifra("Disponible")).getByText(eur(-210)).className).toBe("cifra-valor neg");
    expect(within(cifra("Vencido")).getByText("1 factura vencida")).toBeTruthy();
    expect(within(cifra("Servido sin facturar")).getByText("suma al riesgo")).toBeTruthy();
    expect(within(cifra("Ventas 2026")).getByText(eur(400))).toBeTruthy();
    expect(within(cifra("Ventas 2026")).getByText("+25,0 % frente a 2025")).toBeTruthy();
    expect(within(cifra("Presupuestos vigentes")).getByText("1 abierto · 1 caducado")).toBeTruthy();

    // Secciones.
    const pedidos = seccion("Pedidos abiertos");
    expect(within(pedidos).getByText("PV-2026/0003")).toBeTruthy();
    expect(within(pedidos).getByText("En curso")).toBeTruthy();
    // Lo entregado sin pedido también forma el riesgo.
    expect(within(pedidos).getByText("AV-2026/0012").closest("tr")!.textContent).toContain("Albarán sin pedido");
    const albaranes = seccion("Albaranes pendientes de facturar");
    expect(within(albaranes).getByText("Sin precio").className).toBe("pill warn");
    expect(within(albaranes).getByText("SEGUNDA")).toBeTruthy();
    const total = within(albaranes).getByText("Total").closest("tr") as HTMLElement;
    expect(within(total).getByText(eur(300))).toBeTruthy();
    expect(within(total).getByText(eur(363))).toBeTruthy();
    const facturas = seccion("Facturas pendientes de cobro");
    expect(within(facturas).getByText("19 d").className).toBe("pill err");
    expect(facturas.querySelector("td.num .neg")?.textContent?.replace(/\s/g, " ")).toBe(eur(484));
    const presupuestos = seccion("Presupuestos abiertos");
    expect(within(presupuestos).getByText("PR-2026/0004")).toBeTruthy();
    expect(within(presupuestos).getByText("Caducado")).toBeTruthy();
    expect(within(seccion("Últimas facturas emitidas")).getByText("Pedido PV-2026/0003")).toBeTruthy();
  });

  it("dice que no hay nada en cada sección vacía y no muestra avisos si está holgado", async () => {
    get.mockResolvedValue({
      ...CLIENTE,
      riesgo: { ...CLIENTE.riesgo, riesgo: 0, vencido: 0, disponible: 1000, porcentajeConsumido: 0, estado: "Holgado", facturas: [], pedidos: [], servidoSinFacturar: 0, pedidoSinServir: 0, incluyePedidosSinServir: false },
      albaranes: [], totalAlbaranes: 0, presupuestos: [], totalPresupuestos: 0, actividad: null, bloqueos: [],
    } satisfies SituacionCliente);
    render(<PestanaSituacionCliente clienteId="c1" />);

    await screen.findByText("Sin pedidos abiertos.");
    expect(screen.getByText("Sin albaranes pendientes de facturar.")).toBeTruthy();
    expect(screen.getByText("Sin facturas pendientes de cobro.")).toBeTruthy();
    expect(screen.getByText("Sin presupuestos abiertos.")).toBeTruthy();
    expect(screen.getByText("Sin facturas.")).toBeTruthy();
    expect(document.querySelector(".avisos-situacion")).toBeNull();
    expect(within(cifra("Riesgo")).getByText(eur(0)).className).toBe("cifra-valor pos");
    expect(within(cifra("Vencido")).getByText("sin importe vencido")).toBeTruthy();
    expect(within(cifra("Pedido sin servir")).getByText("no computa en el riesgo")).toBeTruthy();
    expect(within(cifra("Ventas")).getByText("—")).toBeTruthy();
    expect(within(seccion("Últimas facturas emitidas")).getByText("Sin facturas.")).toBeTruthy();
  });

  it("avisa de la baja y de un error de lectura", async () => {
    get.mockResolvedValueOnce({ ...CLIENTE, cliente: { ...CABECERA, activo: false }, bloqueos: [] });
    const { unmount } = render(<PestanaSituacionCliente clienteId="c1" />);
    expect(await screen.findByText("Cliente dado de baja: no disponible en documentos nuevos.")).toBeTruthy();
    unmount();

    get.mockRejectedValueOnce(new Error("Cliente no encontrado."));
    render(<PestanaSituacionCliente clienteId="c9" />);
    expect((await screen.findByRole("alert")).textContent).toBe("Cliente no encontrado.");
  });

  it("imprime la situación descargando el PDF", async () => {
    get.mockResolvedValue(CLIENTE);
    const clic = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
    render(<PestanaSituacionCliente clienteId="c1" />);

    fireEvent.click(await screen.findByRole("button", { name: "Imprimir situación" }));
    await waitFor(() => expect(clic).toHaveBeenCalled());
    expect(archivo).toHaveBeenCalledWith("/clientes/c1/situacion/pdf");
    expect(URL.createObjectURL).toHaveBeenCalledWith(pdf);
    const enlace = clic.mock.contexts[0] as HTMLAnchorElement;
    expect(enlace.download).toBe("situacion-cliente-12-mercados-levante-sa-20261221.pdf");
    await waitFor(() => expect(screen.getByRole("button", { name: "Imprimir situación" })).toHaveProperty("disabled", false));
    clic.mockRestore();
  });

  it("muestra el error si el PDF no se puede generar", async () => {
    get.mockResolvedValue(CLIENTE);
    archivo.mockRejectedValueOnce(new Error("No se pudo generar el PDF."));
    render(<PestanaSituacionCliente clienteId="c1" />);

    fireEvent.click(await screen.findByRole("button", { name: "Imprimir situación" }));
    expect((await screen.findByRole("alert")).textContent).toBe("No se pudo generar el PDF.");
  });
});

describe("Pestaña Situación del proveedor", () => {
  it("muestra el pendiente de pago, las compras abiertas y el bloqueo del acreedor", async () => {
    get.mockResolvedValue(PROVEEDOR);
    render(<PestanaSituacionProveedor proveedorId="p1" />);

    await screen.findByText("Situación a 21/12/2026 en la empresa activa");
    expect(get).toHaveBeenCalledWith("/proveedores/p1/situacion");

    expect(screen.getByText(`Límite superado: ${eur(726)} pendientes de pago sobre un límite de ${eur(500)}.`)).toBeTruthy();
    expect(screen.getByText("Bloqueado en pagos: Factura en disputa").className).toBe("aviso error");

    expect(within(cifra("Pendiente de pago")).getByText(`145,2 % de ${eur(500)} · Límite superado`)).toBeTruthy();
    expect(within(cifra("Disponible")).getByText(eur(-226)).className).toBe("cifra-valor neg");
    expect(within(cifra("Vencido")).getByText("1 plazo vencido")).toBeTruthy();
    expect(within(cifra("Por vencer")).getByText("2 plazos")).toBeTruthy();
    expect(within(cifra("Recibido sin facturar")).getByText("1 albarán")).toBeTruthy();
    expect(within(cifra("Pendiente de recibir")).getByText("1 pedido abierto")).toBeTruthy();
    expect(within(cifra("Compras 2026")).getByText(`2025 a la misma fecha: ${eur(0)}`)).toBeTruthy();

    const vencimientos = seccion("Vencimientos pendientes de pago");
    expect(within(vencimientos).getByText("1/3")).toBeTruthy();
    expect(within(vencimientos).getByText("Único")).toBeTruthy();
    expect(within(vencimientos).getByText("Portes de octubre")).toBeTruthy();
    expect(within(vencimientos).getByText("50 d")).toBeTruthy();
    const pedidos = seccion("Pedidos de compra abiertos");
    expect(within(pedidos).getByText("PC-2026/0002")).toBeTruthy();
    expect(within(pedidos).getByText("En curso")).toBeTruthy();
    expect(within(seccion("Albaranes pendientes de facturar")).getByText("ALB-2")).toBeTruthy();
    expect(within(seccion("Últimas facturas recibidas")).getByText("Sin facturas.")).toBeTruthy();
    expect(seccion("Últimas facturas recibidas").className).toBe("seccion-situacion ancha");
  });

  it("imprime la situación del proveedor", async () => {
    get.mockResolvedValue(PROVEEDOR);
    const clic = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
    render(<PestanaSituacionProveedor proveedorId="p1" />);

    fireEvent.click(await screen.findByRole("button", { name: "Imprimir situación" }));
    await waitFor(() => expect(clic).toHaveBeenCalled());
    expect(archivo).toHaveBeenCalledWith("/proveedores/p1/situacion/pdf");
    expect((clic.mock.contexts[0] as HTMLAnchorElement).download).toBe("situacion-acreedor-3-envases-del-turia-sl-20261221.pdf");
    clic.mockRestore();
  });
});

describe("Textos de la situación", () => {
  it("cuenta, da la variación con signo y nombra bloqueos y estados", () => {
    expect(contar(1, "albarán", "albaranes")).toBe("1 albarán");
    expect(contar(0, "albarán", "albaranes")).toBe("0 albaranes");
    expect(variacion(12.345)).toBe("+12,3 %");
    expect(variacion(-8)).toBe("−8,0 %");
    expect(variacion(0)).toBe("0,0 %");
    expect(nombreEstadoPedidoVenta("Servido")).toBe("En curso");
    expect(slug("43 Frutas Núñez, S.L.")).toBe("43-frutas-nunez-s-l");
    expect(slug(" · ")).toBe("ficha");
    expect(nombreEstadoPedidoVenta("Confirmado")).toBe("Confirmado");
    const f = (s: string) => s.split("-").reverse().join("/");
    expect(textoBloqueo({ proceso: "Todo", procesoNombre: "todos los procesos", nivel: "Bloqueo", motivo: "Concurso", fechaFin: null }, f))
      .toBe("Bloqueado en todos los procesos: Concurso");
  });
});
