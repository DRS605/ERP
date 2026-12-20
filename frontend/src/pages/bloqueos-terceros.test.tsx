import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { act, render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { crearApi } from "../lib/api";
import { sesion } from "../lib/sesion";
import { estadoBloqueo } from "../components/BloqueosTercero";
import type { BloqueoTercero } from "../lib/tipos";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Clientes } from "./Clientes";
import { Proveedores } from "./Proveedores";

// T6b: bloqueos y avisos de tercero: pestaña en la ficha, marca en las listas y avisos de la API que no se van solos.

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
  pais: "ES", porcentajeIrpfDefecto: 0, activo: true, sujetoId: "s1", regimenIva: "General",
  creadoEn: "2026-03-12T10:00:00Z", actualizadoEn: "2026-11-18T10:00:00Z", fechaBaja: null,
};
const OTRO = { ...CLIENTE, id: "c2", codigo: "13", nombre: "Bar La Plaza", nifFiscal: "77889900D", sujetoId: "s2" };
const PROVEEDOR = {
  id: "p1", codigo: "3", nombre: "Mercados Levante SA", nombreComercial: null, nifFiscal: "A58818501", poblacion: "Valencia", provincia: "", pais: "ES",
  porcentajeIrpfDefecto: 0, activo: true, esAcreedor: false, tipoAcreedor: null, sujetoId: "s1", regimenIva: "General",
  creadoEn: "2026-02-01T10:00:00Z", actualizadoEn: "2026-02-01T10:00:00Z", fechaBaja: null,
};
const PROVEEDOR_2 = { ...PROVEEDOR, id: "p2", codigo: "4", nombre: "Envases del Turia SL", nifFiscal: "B98765432", sujetoId: "s4" };

const bloqueo = (b: Partial<BloqueoTercero>): BloqueoTercero => ({
  id: "b1", sujetoId: "s1", proceso: "Ventas", motivo: "Impagos de 2025", fechaInicio: null, fechaFin: null, activo: true, nivel: "Bloqueo",
  vigente: true, ambito: "Venta", creadoPor: "Ana", creadoEn: "2026-12-01T10:00:00Z", levantadoEn: null, levantadoPor: null, ...b,
});

const VENTAS = bloqueo({});
const HISTORICO = bloqueo({
  id: "b0", proceso: "Todo", ambito: "Todo", motivo: "Concurso de acreedores", activo: false, vigente: false,
  levantadoPor: "Luis", levantadoEn: "2026-06-30T10:00:00Z", creadoEn: "2026-01-10T10:00:00Z",
});
const AVISO_COMPRAS = bloqueo({ id: "b2", sujetoId: "s4", proceso: "Compras", ambito: "Compra", nivel: "Aviso", motivo: "Revisar portes" });

let delSujeto: BloqueoTercero[] = [];
let vigentes: BloqueoTercero[] = [];

function respuesta(ruta: string) {
  if (ruta === "/clientes") return Promise.resolve([CLIENTE, OTRO]);
  if (ruta === "/clientes/c1") return Promise.resolve(CLIENTE);
  if (ruta === "/clientes/riesgos") return Promise.resolve({ clientes: [] });
  if (ruta === "/proveedores") return Promise.resolve([PROVEEDOR, PROVEEDOR_2]);
  if (ruta === "/sujetos/bloqueos/vigentes") return Promise.resolve(vigentes);
  if (ruta === "/sujetos/s1/bloqueos") return Promise.resolve(delSujeto);
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/bloqueos")) return Promise.resolve([]);
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/contactabilidad")) return Promise.resolve({ sujetoId: "s1", emails: [], contactos: [], direcciones: [], fichas: [] });
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/bancos")) return Promise.resolve({ sujetoId: "s1", cuentas: [], fichas: [] });
  if (ruta.startsWith("/sujetos/identificar")) return Promise.resolve(null);
  return Promise.resolve([]);
}

const montar = (ui: React.JSX.Element) => render(<ProveedorToast>{ui}</ProveedorToast>);
const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });

async function abrirCliente() {
  montar(<Clientes />);
  fireEvent.click(await screen.findByText("Bar La Plaza"));
  fireEvent.click(screen.getByText("Mercados Levante SA"));
  const ficha = await screen.findByRole("dialog", { name: "Mercados Levante SA" });
  return ficha;
}

beforeEach(() => {
  get.mockReset();
  post.mockReset();
  put.mockReset();
  del.mockReset();
  delSujeto = [VENTAS, HISTORICO];
  vigentes = [VENTAS, AVISO_COMPRAS];
  get.mockImplementation(respuesta);
  post.mockResolvedValue({});
  put.mockResolvedValue({});
  del.mockResolvedValue({});
  entrarCon(["cliente.leer", "cliente.gestionar", "compra.leer", "gasto.gestionar", "tercero.bloquear"]);
});
afterEach(() => sesion.limpiar());

describe("Pestaña Bloqueos de la ficha", () => {
  it("muestra los vigentes con quién los puso, el histórico con quién los levantó y la marca en la cabecera", async () => {
    const ficha = await abrirCliente();
    expect(await within(ficha).findByText("Bloqueado · ventas")).toHaveAttribute("title", "Ventas: Impagos de 2025");

    fireEvent.click(pestana("Bloqueos"));
    const fila = (await within(ficha).findByText("Impagos de 2025")).closest("tr")!;
    expect(within(fila).getByText("Bloqueo")).toBeInTheDocument();
    expect(within(fila).getByText("Ventas")).toBeInTheDocument();
    expect(within(fila).getByText("Indefinida")).toBeInTheDocument();
    expect(within(fila).getByText("Vigente")).toBeInTheDocument();
    expect(within(fila).getByText("Ana · 01/12/2026")).toBeInTheDocument();

    const historico = within(ficha).getByText("Concurso de acreedores").closest("tr")!;
    expect(within(historico).getByText("Todo")).toBeInTheDocument();
    expect(within(historico).getByText("Luis · 30/06/2026")).toBeInTheDocument();
  });

  it("pone un aviso solo en facturas, se aplica al momento y refresca la lista", async () => {
    const ficha = await abrirCliente();
    fireEvent.click(pestana("Bloqueos"));
    fireEvent.click(await within(ficha).findByText("+ Bloquear o poner aviso"));

    fireEvent.click(within(ficha).getByRole("button", { name: "Aviso" }));
    const afecta = within(ficha).getByLabelText("Afecta a") as HTMLSelectElement;
    // Desde la ficha de cliente se ofrece lo de su lado y «Todo», no las compras.
    expect(Array.from(afecta.options).map((o) => o.value)).toEqual(["Ventas", "Presupuestos", "PedidosVenta", "AlbaranesVenta", "FacturasVenta", "Cobros", "Todo"]);
    fireEvent.change(afecta, { target: { value: "FacturasVenta" } });
    fireEvent.change(within(ficha).getByLabelText("Motivo"), { target: { value: "  Pide factura con pedido  " } });
    fireEvent.change(within(ficha).getByLabelText("Hasta"), { target: { value: "2027-03-31" } });
    const llamadasLista = get.mock.calls.filter((c) => c[0] === "/clientes").length;
    fireEvent.click(within(ficha).getByRole("button", { name: "Poner aviso" }));

    await waitFor(() =>
      expect(post).toHaveBeenCalledWith("/sujetos/s1/bloqueos", {
        proceso: "FacturasVenta", nivel: "Aviso", motivo: "Pide factura con pedido", fechaInicio: null, fechaFin: "2027-03-31",
      }),
    );
    await waitFor(() => expect(get.mock.calls.filter((c) => c[0] === "/clientes").length).toBeGreaterThan(llamadasLista));
    expect(get.mock.calls.filter((c) => c[0] === "/sujetos/s1/bloqueos").length).toBeGreaterThanOrEqual(2);
    expect(within(ficha).queryByRole("button", { name: "Poner aviso" })).not.toBeInTheDocument();
  });

  it("no envía un bloqueo sin motivo ni con fechas al revés, y muestra el error de la API", async () => {
    const ficha = await abrirCliente();
    fireEvent.click(pestana("Bloqueos"));
    fireEvent.click(await within(ficha).findByText("+ Bloquear o poner aviso"));

    fireEvent.click(within(ficha).getByRole("button", { name: "Bloquear" }));
    expect(await within(ficha).findByText("Indica el motivo: es lo que verá quien intente operar.")).toBeInTheDocument();

    fireEvent.change(within(ficha).getByLabelText("Motivo"), { target: { value: "Devoluciones" } });
    fireEvent.change(within(ficha).getByLabelText("Desde"), { target: { value: "2027-02-01" } });
    fireEvent.change(within(ficha).getByLabelText("Hasta"), { target: { value: "2027-01-01" } });
    fireEvent.click(within(ficha).getByRole("button", { name: "Bloquear" }));
    expect(await within(ficha).findByText("La fecha «hasta» no puede ser anterior a «desde».")).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();

    post.mockRejectedValueOnce(new Error("El motivo es obligatorio."));
    fireEvent.change(within(ficha).getByLabelText("Hasta"), { target: { value: "" } });
    fireEvent.click(within(ficha).getByRole("button", { name: "Bloquear" }));
    expect(await within(ficha).findByText("El motivo es obligatorio.")).toBeInTheDocument();
  });

  it("cambia un bloqueo a aviso y levanta otro tras confirmar", async () => {
    const ficha = await abrirCliente();
    fireEvent.click(pestana("Bloqueos"));
    const fila = (await within(ficha).findByText("Impagos de 2025")).closest("tr")!;

    fireEvent.click(within(fila).getByRole("button", { name: "Cambiar" }));
    expect((within(ficha).getByLabelText("Motivo") as HTMLInputElement).value).toBe("Impagos de 2025");
    fireEvent.click(within(ficha).getByRole("button", { name: "Aviso" }));
    fireEvent.click(within(ficha).getByRole("button", { name: "Guardar cambios" }));
    await waitFor(() =>
      expect(put).toHaveBeenCalledWith("/sujetos/bloqueos/b1", { proceso: "Ventas", nivel: "Aviso", motivo: "Impagos de 2025", fechaInicio: null, fechaFin: null }),
    );

    await waitFor(() => expect(within(fila).getByRole("button", { name: "Levantar" })).toBeInTheDocument());
    fireEvent.click(within(fila).getByRole("button", { name: "Levantar" }));
    const confirmar = await screen.findByRole("alertdialog", { name: "Levantar el bloqueo de ventas" });
    expect(confirmar).toHaveTextContent("Se podrá volver a operar con el cliente en ventas.");
    fireEvent.click(within(confirmar).getByRole("button", { name: "Levantar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/sujetos/bloqueos/b1"));
    await waitFor(() => expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument());
  });

  it("sin el permiso tercero.bloquear se ven, pero no se tocan", async () => {
    entrarCon(["cliente.leer", "cliente.gestionar"]);
    const ficha = await abrirCliente();
    fireEvent.click(pestana("Bloqueos"));
    expect(await within(ficha).findByText("Impagos de 2025")).toBeInTheDocument();
    expect(within(ficha).queryByText("+ Bloquear o poner aviso")).not.toBeInTheDocument();
    expect(within(ficha).queryByRole("button", { name: "Cambiar" })).not.toBeInTheDocument();
    expect(within(ficha).queryByRole("button", { name: "Levantar" })).not.toBeInTheDocument();
  });

  it("un alta no tiene pestaña Bloqueos", async () => {
    montar(<Clientes />);
    fireEvent.click(await screen.findByText("+ Nuevo cliente"));
    await screen.findByRole("dialog", { name: "Nuevo cliente" });
    expect(screen.queryByRole("tab", { name: /^Bloqueos/ })).not.toBeInTheDocument();
  });

  it("en la ficha de proveedor ofrece las compras y los pagos", async () => {
    delSujeto = [];
    montar(<Proveedores />);
    fireEvent.click(await screen.findByText("Envases del Turia SL"));
    fireEvent.click(screen.getByText("Mercados Levante SA"));
    const ficha = await screen.findByRole("dialog", { name: "Mercados Levante SA" });
    fireEvent.click(pestana("Bloqueos"));
    expect(await within(ficha).findByText("Sin bloqueos ni avisos: se puede operar con el proveedor con normalidad.")).toBeInTheDocument();
    fireEvent.click(within(ficha).getByText("+ Bloquear o poner aviso"));
    const afecta = within(ficha).getByLabelText("Afecta a") as HTMLSelectElement;
    expect(afecta.value).toBe("Compras");
    expect(Array.from(afecta.options).map((o) => o.value)).toEqual(["Compras", "PedidosCompra", "RecepcionesCompra", "FacturasCompra", "Pagos", "Todo"]);
  });
});

describe("Marcas de bloqueo en las listas", () => {
  it("clientes: marca al bloqueado en Estado y filtra «Con bloqueo»", async () => {
    montar(<Clientes />);
    const fila = (await screen.findByText("Mercados Levante SA")).closest("tr")!;
    expect(await within(fila).findByText("Bloqueado · ventas")).toBeInTheDocument();
    expect(within(screen.getByText("Bar La Plaza").closest("tr")!).queryByText(/Bloqueado|Con aviso/)).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Con bloqueo 1" }));
    expect(screen.queryByText("Bar La Plaza")).not.toBeInTheDocument();
    expect(screen.getByText("Mercados Levante SA")).toBeInTheDocument();
  });

  it("proveedores: solo cuenta lo que toca a las compras (un bloqueo de ventas del mismo sujeto no)", async () => {
    montar(<Proveedores />);
    const fila = (await screen.findByText("Envases del Turia SL")).closest("tr")!;
    expect(await within(fila).findByText("Con aviso")).toHaveAttribute("title", "Compras: Revisar portes");
    expect(within(screen.getByText("Mercados Levante SA").closest("tr")!).queryByText(/Bloqueado|Con aviso/)).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Con bloqueo 1" }));
    expect(screen.queryByText("Mercados Levante SA")).not.toBeInTheDocument();
  });

  it("sin bloqueos vigentes no aparece el filtro", async () => {
    vigentes = [];
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/sujetos/bloqueos/vigentes"));
    expect(screen.queryByRole("button", { name: /^Con bloqueo/ })).not.toBeInTheDocument();
  });
});

describe("Estado de un bloqueo", () => {
  const hoy = "2026-12-20";
  it("distingue vigente, programado, caducado y levantado", () => {
    expect(estadoBloqueo(bloqueo({}), hoy)).toEqual({ texto: "Vigente", clase: "err" });
    expect(estadoBloqueo(bloqueo({ nivel: "Aviso" }), hoy)).toEqual({ texto: "Vigente", clase: "warn" });
    expect(estadoBloqueo(bloqueo({ fechaInicio: "2027-01-01", vigente: false }), hoy).texto).toBe("Programado desde 01/01/2027");
    expect(estadoBloqueo(bloqueo({ fechaFin: "2026-12-19", vigente: false }), hoy).texto).toBe("Caducado el 19/12/2026");
    expect(estadoBloqueo(bloqueo({ fechaFin: hoy }), hoy).texto).toBe("Vigente");
    expect(estadoBloqueo(HISTORICO, hoy).texto).toBe("Levantado por Luis el 30/06/2026");
  });
});

describe("Avisos de la API", () => {
  it("se muestran como alerta que no se va sola hasta cerrarla, sin repetirse", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      render(<ProveedorToast><p>Pantalla</p></ProveedorToast>);
      const texto = "El cliente Mercados Levante SA tiene un aviso en ventas: Pide factura con pedido.";
      const fetchFn = vi.fn().mockResolvedValue({
        ok: true,
        status: 201,
        headers: new Headers({ "content-type": "application/json", "X-Avisos": encodeURIComponent(JSON.stringify([texto])) }),
        json: async () => ({ id: "f1" }),
      });
      const cliente = crearApi(fetchFn, () => "t");
      await act(async () => {
        await cliente.post("/facturas", {});
        await cliente.post("/facturas", {});
      });
      expect(screen.getAllByRole("alert")).toHaveLength(1);
      expect(screen.getByRole("alert")).toHaveTextContent(texto);
      await act(async () => {
        vi.advanceTimersByTime(10_000);
      });
      expect(screen.getByRole("alert")).toBeInTheDocument();
      fireEvent.click(screen.getByRole("button", { name: "Cerrar aviso" }));
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    } finally {
      vi.useRealTimers();
    }
  });
});
