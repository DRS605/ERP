import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { ApiError } from "../lib/api";
import { sesion, permisosDelToken } from "../lib/sesion";
import { leerImporte } from "../components/RiesgoCliente";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Clientes } from "./Clientes";
import { PedidosVenta } from "./PedidosVenta";
import { Empresa } from "./Empresa";

// T3c: riesgo del cliente en su ficha, en la lista, en la empresa y al vender.

/** Token de prueba con los permisos indicados (solo la carga importa: la firma la comprueba la API). */
function token(permisos: string[]) {
  const carga = btoa(JSON.stringify({ sub: "u1", permiso: permisos })).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
  return `cabecera.${carga}.firma`;
}
function entrarCon(permisos: string[]) {
  sesion.guardar({
    token: token(permisos),
    usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
    empresa: { id: "e1", razonSocial: "Empresa SL" } as never,
  });
}

const CLIENTE = {
  id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: null, nifFiscal: "A58818501", poblacion: "Valencia", provincia: "Valencia",
  pais: "ES", porcentajeIrpfDefecto: 0, activo: true, limiteRiesgo: 30000, sujetoId: "s1", regimenIva: "General",
};
const RIESGO = {
  clienteId: "c1", aLaFecha: "2026-12-20", limite: 30000, avalVigente: 10000, vencido: 1210, porVencer: 24200, abonosPendientes: 0, carteraInicial: 0,
  servidoSinFacturar: 2420, pedidoSinServir: 3630, incluyeServidoSinFacturar: true, incluyePedidosSinServir: false,
  riesgo: 27830, disponible: 2170, porcentajeConsumido: 92.8, descubierto: 17830, estado: "CercaDelLimite",
  facturas: [
    { id: "f1", numero: "F2026/000010", tipo: "Ordinaria", fechaEmision: "2026-10-01", proximoVencimiento: "2026-10-31", total: 1210, pendiente: 1210, vencido: 1210, diasVencido: 50 },
  ],
  partidasCartera: [],
  pedidos: [{ pedidoId: "p1", numeroCompleto: "PV2026/000004", fecha: "2026-12-10", estado: "Servido", servidoSinFacturar: 2420, sinServir: 3630 },
    { pedidoId: null, albaranId: "a7", numeroCompleto: "ALB2026/000007", fecha: "2026-12-11", estado: "PendienteFacturar", servidoSinFacturar: 100, sinServir: 0 }],
  avales: [{ id: "a1", entidad: "Banco Uno", importe: 10000, referencia: "AV-1", fechaInicio: null, fechaVencimiento: "2027-06-30", notas: null, vigente: true }],
  historial: [
    { fecha: "2026-11-02T10:00:00Z", anterior: 20000, nuevo: 30000, motivo: "Amplía por campaña", usuario: "Luis" },
    { fecha: "2026-01-10T10:00:00Z", anterior: null, nuevo: 20000, motivo: "Alta del cliente", usuario: "Ana" },
  ],
};
const RIESGOS = {
  aLaFecha: "2026-12-20", totalRiesgo: 27830, totalVencido: 1210, superados: 0,
  clientes: [{ clienteId: "c1", codigo: "12", nombre: "Mercados Levante SA", limite: 30000, avalVigente: 10000, vencido: 1210, riesgo: 27830, disponible: 2170, porcentajeConsumido: 92.8, descubierto: 17830, estado: "CercaDelLimite" }],
};

function respuesta(ruta: string) {
  if (ruta === "/clientes") return Promise.resolve([CLIENTE]);
  if (ruta === "/clientes/riesgos") return Promise.resolve(RIESGOS);
  if (ruta === "/clientes/c1/riesgo") return Promise.resolve(RIESGO);
  if (ruta.startsWith("/sujetos/s1/contactabilidad")) return Promise.resolve({ sujetoId: "s1", emails: [], contactos: [], direcciones: [], fichas: [] });
  if (ruta.startsWith("/sujetos/identificar")) return Promise.resolve(null);
  return Promise.resolve([]);
}

const montar = (ui: React.JSX.Element) => render(<ProveedorToast>{ui}</ProveedorToast>);
const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });

beforeEach(() => {
  get.mockReset();
  post.mockReset();
  put.mockReset();
  get.mockImplementation(respuesta);
  put.mockResolvedValue({});
  entrarCon(["cliente.leer", "cliente.gestionar", "riesgo.gestionar"]);
});
afterEach(() => sesion.limpiar());

describe("Permisos del token", () => {
  it("lee uno o varios permisos y tolera tokens raros", () => {
    expect(permisosDelToken(token(["a", "b"]))).toEqual(["a", "b"]);
    const uno = `x.${btoa(JSON.stringify({ permiso: "solo" })).replace(/=+$/, "")}.y`;
    expect(permisosDelToken(uno)).toEqual(["solo"]);
    expect(permisosDelToken(null)).toEqual([]);
    expect(permisosDelToken("basura")).toEqual([]);
  });

  it("los importes se leen en español", () => {
    expect(leerImporte("1.500,50")).toBe(1500.5);
    expect(leerImporte("1.500")).toBe(1500);
    expect(leerImporte("1500.5")).toBe(1500.5);
    expect(leerImporte("30 000 €")).toBe(30000);
    expect(leerImporte("abc")).toBeNaN();
  });
});

describe("Riesgo en la ficha del cliente", () => {
  it("la lista enseña el riesgo frente al límite y avisa si está cerca", async () => {
    montar(<Clientes />);
    const fila = (await screen.findByText("Mercados Levante SA")).closest("tr")!;
    await waitFor(() => expect(within(fila).getByText("Cerca del límite")).toBeInTheDocument());
    expect(within(fila).getByText(/27\.830,00/)).toBeInTheDocument();
  });

  it("la pestaña Riesgo muestra cifras, desglose y documentos", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Riesgo"));

    await waitFor(() => expect((screen.getByLabelText("Límite de riesgo (€)") as HTMLInputElement).value).toBe("30000"));
    const cifras = screen.getByLabelText("Situación del riesgo");
    expect(within(cifras).getByText("27.830,00 €")).toBeInTheDocument();
    expect(within(cifras).getByText("2.170,00 €")).toBeInTheDocument();
    expect(within(cifras).getByText("17.830,00 €")).toBeInTheDocument();
    expect(screen.getByRole("meter", { name: "Límite consumido" })).toHaveAttribute("aria-valuenow", "92.8");
    // Lo pedido sin servir se ve, pero esta empresa no lo suma.
    expect(screen.getByText("Pedido sin servir").querySelector(".pill")?.textContent).toBe("No computa");
    expect(screen.getByText("F2026/000010")).toBeInTheDocument();
    expect(screen.getByText(/50 d/)).toBeInTheDocument();
    expect(screen.getByText("PV2026/000004")).toBeInTheDocument();
    expect(screen.getByText("ALB2026/000007").closest("td")).toHaveTextContent("Albarán ALB2026/000007");
  });

  it("cambiar el límite pide el motivo y lo guarda aparte de la ficha", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Riesgo"));
    await waitFor(() => expect((screen.getByLabelText("Límite de riesgo (€)") as HTMLInputElement).value).toBe("30000"));

    fireEvent.change(screen.getByLabelText("Límite de riesgo (€)"), { target: { value: "45.000" } });
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("motivo del cambio");
    expect(pestana("Riesgo")).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalled();

    fireEvent.change(screen.getByLabelText("Motivo del cambio de límite"), { target: { value: "Nuevo contrato anual" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/clientes/c1/limite-riesgo", { limite: 45000, motivo: "Nuevo contrato anual" }));
    const ficha = put.mock.calls.find(([r]) => r === "/clientes/c1")!;
    expect(ficha[1]).not.toHaveProperty("limiteRiesgo");
    expect(put.mock.calls.some(([r]) => r === "/clientes/c1/avales")).toBe(false);
  });

  it("los avales se editan y se guardan con la ficha; uno sin entidad no se envía", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Avales"));
    await waitFor(() => expect((screen.getByLabelText("Entidad del aval 1") as HTMLInputElement).value).toBe("Banco Uno"));
    expect(screen.getByText("Amplía por campaña")).toBeInTheDocument();

    fireEvent.click(screen.getByText("+ Añadir aval"));
    fireEvent.change(screen.getByLabelText("Importe del aval 2"), { target: { value: "5.000" } });
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("Aval 2: indica la entidad");
    expect(put).not.toHaveBeenCalled();

    fireEvent.change(screen.getByLabelText("Entidad del aval 2"), { target: { value: "Caja Rural" } });
    fireEvent.change(screen.getByLabelText("Vencimiento del aval 2"), { target: { value: "2027-12-31" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/clientes/c1/avales", {
      avales: [
        { entidad: "Banco Uno", importe: 10000, referencia: "AV-1", fechaInicio: null, fechaVencimiento: "2027-06-30", notas: null },
        { entidad: "Caja Rural", importe: 5000, referencia: null, fechaInicio: null, fechaVencimiento: "2027-12-31", notas: null },
      ],
    }));
  });

  it("sin permiso de riesgo el límite y los avales se ven pero no se tocan", async () => {
    entrarCon(["cliente.leer", "cliente.gestionar"]);
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Riesgo"));
    await waitFor(() => expect((screen.getByLabelText("Límite de riesgo (€)") as HTMLInputElement).value).toBe("30000"));
    expect(screen.getByLabelText("Límite de riesgo (€)")).toBeDisabled();
    fireEvent.click(pestana("Avales"));
    expect(screen.getByLabelText("Entidad del aval 1")).toBeDisabled();
    expect(screen.queryByText("+ Añadir aval")).not.toBeInTheDocument();
  });

  it("en un alta el límite va con la ficha", async () => {
    post.mockResolvedValue({ id: "nuevo", sujetoId: null });
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    fireEvent.change(screen.getByLabelText("Razón social o nombre y apellidos"), { target: { value: "Nuevo SL" } });
    fireEvent.click(pestana("Riesgo"));
    fireEvent.change(screen.getByLabelText("Límite de riesgo (€)"), { target: { value: "8000" } });
    expect(screen.queryByLabelText("Motivo del cambio de límite")).not.toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/clientes", expect.objectContaining({ nombre: "Nuevo SL", limiteRiesgo: 8000 })));
  });
});

describe("Control de riesgo al vender", () => {
  const PEDIDO = {
    id: "pv1", estado: "Borrador", situacion: "Borrador", numeroCompleto: "PV2026/000009", clienteId: "c1", clienteNombre: "ACME SL", fecha: "2026-12-20", total: 1210, facturaIds: [], portes: "NoAplica", urgente: false,
    servidoCompleto: false, puedeCambiarse: true, conMovimiento: false, hayQueFacturar: false, cargos: [], totales: null, carga: null,
    lineas: [{
      id: "l1", productoId: null, descripcion: "Montaje", cantidad: 1, precioUnitario: 1210, porcentajeDescuento: 0, codigoIva: "IVA21", base: 1210, cantidadServida: 0, cantidadFacturada: 0, cantidadSinFactura: 0,
      cantidadAnulada: 0, pendienteServir: 1, reservado: null, conMovimiento: false,
    }],
  };
  const CONFIRMADO = { ...PEDIDO, estado: "Confirmado", situacion: "Confirmado" };

  async function confirmarPedido() {
    get.mockImplementation((r: string) =>
      Promise.resolve(r === "/pedidos-venta/pv1" ? PEDIDO : r.startsWith("/pedidos-venta/lista") ? { pedidos: [{ ...PEDIDO, base: 1210, porServir: 1210, porFacturar: 1210, lineas: 1 }], hayMas: false } : []));
    montar(<PedidosVenta />);
    fireEvent.click(await screen.findByText("PV2026/000009"));
    fireEvent.click(await screen.findByText("Confirmar pedido"));
  }

  it("si la empresa bloquea, quien tiene permiso puede vender igualmente", async () => {
    entrarCon(["factura.emitir", "riesgo.forzar"]);
    put.mockRejectedValueOnce(new ApiError("El cliente supera su límite de riesgo (1.000,00 €).", 409, "riesgo.superado"));
    put.mockResolvedValueOnce({ ...CONFIRMADO, avisoRiesgo: "Se ha seguido adelante con el permiso para forzar el riesgo." });
    await confirmarPedido();

    const dialogo = await screen.findByRole("alertdialog", { name: "Límite de riesgo superado" });
    expect(dialogo).toHaveTextContent("supera su límite de riesgo");
    fireEvent.click(within(dialogo).getByText("Continuar con la venta"));

    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/pedidos-venta/pv1", expect.objectContaining({ confirmar: true }), { "X-Forzar-Riesgo": "true" }));
    expect(await screen.findByRole("alertdialog", { name: "Aviso de riesgo" })).toHaveTextContent("forzar el riesgo");
  });

  it("sin permiso para forzar solo explica el bloqueo", async () => {
    entrarCon(["factura.emitir"]);
    put.mockRejectedValueOnce(new ApiError("El cliente supera su límite de riesgo.", 409, "riesgo.superado"));
    await confirmarPedido();

    const dialogo = await screen.findByRole("alertdialog", { name: "Límite de riesgo superado" });
    expect(within(dialogo).queryByText("Continuar con la venta")).not.toBeInTheDocument();
    fireEvent.click(within(dialogo).getByText("Cerrar"));
    expect(put).toHaveBeenCalledTimes(1);
  });

  it("si la empresa solo avisa, el aviso queda a la vista hasta leerlo", async () => {
    entrarCon(["factura.emitir"]);
    put.mockResolvedValueOnce({ ...CONFIRMADO, avisoRiesgo: "El cliente supera su límite de riesgo. Su factura se cobrará al contado." });
    await confirmarPedido();
    const aviso = await screen.findByRole("alertdialog", { name: "Aviso de riesgo" });
    expect(aviso).toHaveTextContent("al contado");
    fireEvent.click(within(aviso).getByText("Entendido"));
    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
  });
});

describe("Riesgo en la empresa", () => {
  it("decide qué suma al riesgo y cómo se controla", async () => {
    const EMP = {
      id: "e1", nif: "B12345678", razonSocial: "Estudio Demo SL", regimenIva: "General", moneda: "EUR", pais: "ES", iban: null, identificadorAcreedor: null,
      metodoValoracion: "Pmp", controlRiesgo: "Aviso", calle: "", codigoPostal: "", poblacion: "", provincia: "", telefono: null, web: null, emailContacto: null,
      colorPrincipal: null, textoPie: null, logoPng: null, plan: "Pyme", exigirDobleFactor: false, grupoId: "g1", modalidadFacturacion: "NoVerifactu",
      riesgoIncluyeServidoSinFacturar: true, riesgoIncluyePedidosSinServir: true,
    };
    get.mockResolvedValue(EMP);
    montar(<Empresa />);
    const pedidos = await screen.findByLabelText("Incluir en el riesgo los pedidos sin servir");
    expect(pedidos).toBeChecked();
    fireEvent.click(pedidos);
    await waitFor(() => expect(put).toHaveBeenCalledWith("/empresas/actual/control-riesgo", { controlRiesgo: "Aviso", incluirServidoSinFacturar: true, incluirPedidosSinServir: false }));

    fireEvent.change(screen.getByLabelText("Al superar el límite de riesgo"), { target: { value: "Bloqueo" } });
    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/empresas/actual/control-riesgo", { controlRiesgo: "Bloqueo", incluirServidoSinFacturar: true, incluirPedidosSinServir: false }));
    expect(screen.getByText(/Impide confirmar pedidos y emitir facturas por encima del límite/)).toBeInTheDocument();
  });
});
