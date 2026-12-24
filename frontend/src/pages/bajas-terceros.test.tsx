import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { ApiError } from "../lib/api";
import { sesion } from "../lib/sesion";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Clientes } from "./Clientes";
import { Proveedores } from "./Proveedores";

// T6a: dar de baja, reactivar y eliminar desde la ficha; listas con «Incluir bajas»; fechas de alta, modificación y baja.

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
  creadoEn: "2026-03-12T10:00:00Z", actualizadoEn: "2026-11-18T10:00:00Z", fechaBaja: null as string | null,
};
const CLIENTE_BAJA = { ...CLIENTE, activo: false, fechaBaja: "2026-12-20T10:00:00Z", actualizadoEn: "2026-12-20T10:00:00Z" };
const ANTIGUO = { ...CLIENTE, id: "c9", codigo: "9", nombre: "Frutas Cerradas SL", nifFiscal: "B12345674", sujetoId: "s9", activo: false, fechaBaja: "2025-06-30T10:00:00Z" };
const ACREEDOR = {
  id: "p1", codigo: "3", nombre: "Asesoría Turia", nombreComercial: null, nifFiscal: "12345678Z", poblacion: "Valencia", provincia: "", pais: "ES",
  porcentajeIrpfDefecto: 15, claveRetencion: "G01", activo: true, esAcreedor: true, tipoAcreedor: null, sujetoId: "s3", regimenIva: "General",
  creadoEn: "2026-02-01T10:00:00Z", actualizadoEn: "2026-02-01T10:00:00Z", fechaBaja: null,
};

let clienteGuardado: typeof CLIENTE = CLIENTE;

function respuesta(ruta: string) {
  if (ruta === "/clientes") return Promise.resolve([CLIENTE]);
  if (ruta === "/clientes?incluirInactivos=true") return Promise.resolve([CLIENTE, ANTIGUO]);
  if (ruta === "/clientes/c1") return Promise.resolve(clienteGuardado);
  if (ruta === "/clientes/riesgos") return Promise.resolve({ clientes: [] });
  if (ruta === "/proveedores") return Promise.resolve([ACREEDOR]);
  if (ruta === "/proveedores/p1") return Promise.resolve({ ...ACREEDOR, activo: false, fechaBaja: "2026-12-20T10:00:00Z" });
  if (ruta === "/proveedores?incluirInactivos=true") return Promise.resolve([ACREEDOR, { ...ACREEDOR, id: "p9", nombre: "Gestoría Antigua", activo: false }]);
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/contactabilidad")) return Promise.resolve({ sujetoId: "s1", emails: [], contactos: [], direcciones: [], fichas: [] });
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/bancos")) return Promise.resolve({ sujetoId: "s1", cuentas: [], fichas: [] });
  if (ruta.startsWith("/sujetos/identificar")) return Promise.resolve(null);
  return Promise.resolve([]);
}

const montar = (ui: React.JSX.Element) => render(<ProveedorToast>{ui}</ProveedorToast>);
const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });

async function abrirCliente() {
  montar(<Clientes />);
  fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
  return screen.findByRole("region", { name: "Mercados Levante SA" });
}

beforeEach(() => {
  get.mockReset();
  post.mockReset();
  put.mockReset();
  del.mockReset();
  clienteGuardado = CLIENTE;
  get.mockImplementation(respuesta);
  post.mockResolvedValue({ id: "c1", eliminado: false, activo: false });
  entrarCon(["cliente.leer", "cliente.gestionar", "compra.leer", "gasto.gestionar"]);
});
afterEach(() => sesion.limpiar());

describe("Baja de un cliente desde su ficha", () => {
  it("confirma, lo da de baja sin cerrar la ficha y la lista se refresca", async () => {
    const ficha = await abrirCliente();
    fireEvent.change(within(ficha).getByLabelText("Nombre comercial"), { target: { value: "Plataforma Norte" } });
    fireEvent.click(within(ficha).getByRole("button", { name: "Dar de baja" }));

    const confirmar = await screen.findByRole("alertdialog", { name: "Dar de baja a «Mercados Levante SA»" });
    expect(confirmar.textContent).toContain("No se admitirá en presupuestos, pedidos y facturas nuevos");
    clienteGuardado = CLIENTE_BAJA;
    const cargasAntes = get.mock.calls.filter(([r]) => r === "/clientes").length;
    fireEvent.click(within(confirmar).getByRole("button", { name: "Dar de baja" }));

    await waitFor(() => expect(post).toHaveBeenCalledWith("/clientes/c1/baja"));
    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    // La ficha sigue abierta, con lo que se estaba escribiendo, ya marcada de baja y con «Reactivar».
    expect(within(ficha).getByLabelText("Nombre comercial")).toHaveProperty("value", "Plataforma Norte");
    expect(within(ficha).getByText("De baja desde 20/12/2026")).toBeTruthy();
    expect(within(ficha).getByRole("button", { name: "Reactivar" })).toBeTruthy();
    expect(within(ficha).queryByRole("button", { name: "Dar de baja" })).toBeNull();
    await waitFor(() => expect(get.mock.calls.filter(([r]) => r === "/clientes").length).toBeGreaterThan(cargasAntes));
  });

  it("Escape cierra la confirmación sin cerrar la ficha", async () => {
    const ficha = await abrirCliente();
    fireEvent.click(within(ficha).getByRole("button", { name: "Dar de baja" }));
    await screen.findByRole("alertdialog");
    fireEvent.keyDown(window, { key: "Escape" });
    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    expect(screen.getByRole("region", { name: "Mercados Levante SA" })).toBeTruthy();
    expect(post).not.toHaveBeenCalled();
  });

  it("reactiva directamente a uno dado de baja", async () => {
    get.mockImplementation((ruta: string) => (ruta === "/clientes" ? Promise.resolve([CLIENTE_BAJA]) : respuesta(ruta)));
    clienteGuardado = CLIENTE_BAJA;
    const ficha = await abrirCliente();
    clienteGuardado = { ...CLIENTE, actualizadoEn: "2026-12-21T10:00:00Z" };
    fireEvent.click(within(ficha).getByRole("button", { name: "Reactivar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/clientes/c1/reactivar"));
    await waitFor(() => expect(within(ficha).getByRole("button", { name: "Dar de baja" })).toBeTruthy());
    expect(within(ficha).queryByText(/De baja/)).toBeNull();
  });

  it("sin permiso de gestión la ficha no ofrece baja ni eliminar", async () => {
    entrarCon(["cliente.leer"]);
    const ficha = await abrirCliente();
    expect(within(ficha).queryByRole("button", { name: "Dar de baja" })).toBeNull();
    expect(within(ficha).queryByRole("button", { name: "Eliminar" })).toBeNull();
    expect(within(ficha).getByRole("button", { name: "Guardar" })).toBeTruthy();
  });
});

describe("Eliminar un cliente", () => {
  it("si no se ha usado se borra, la ficha se cierra y avisa", async () => {
    del.mockResolvedValue({ id: "c1", eliminado: true, activo: false });
    const ficha = await abrirCliente();
    fireEvent.click(within(ficha).getByRole("button", { name: "Eliminar" }));
    const confirmar = await screen.findByRole("alertdialog", { name: "Eliminar «Mercados Levante SA»" });
    expect(confirmar.textContent).toContain("Solo es posible si el cliente no tiene documentos ni apuntes");
    fireEvent.click(within(confirmar).getByRole("button", { name: "Eliminar" }));

    await waitFor(() => expect(del).toHaveBeenCalledWith("/clientes/c1"));
    await waitFor(() => expect(screen.queryByRole("region")).toBeNull());
    expect(await screen.findByText("Cliente eliminado.")).toBeTruthy();
  });

  it("si ya tiene documentos explica por qué y ofrece darlo de baja", async () => {
    del.mockRejectedValue(
      new ApiError(
        "No se puede eliminar el cliente porque ya tiene facturas. Puedes darlo de baja: dejará de ofrecerse en los documentos nuevos y se conserva su histórico.",
        409,
        "cliente.en_uso",
      ),
    );
    const ficha = await abrirCliente();
    fireEvent.click(within(ficha).getByRole("button", { name: "Eliminar" }));
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));

    const enUso = await screen.findByRole("alertdialog", { name: "No se puede eliminar «Mercados Levante SA»" });
    expect(enUso.textContent).toContain("porque ya tiene facturas");
    clienteGuardado = CLIENTE_BAJA;
    fireEvent.click(within(enUso).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/clientes/c1/baja"));
    await waitFor(() => expect(within(ficha).getByRole("button", { name: "Reactivar" })).toBeTruthy());
  });

  it("otro fallo se muestra en la confirmación", async () => {
    del.mockRejectedValue(new ApiError("Selecciona una empresa primero.", 400, "empresa.no_seleccionada"));
    const ficha = await abrirCliente();
    fireEvent.click(within(ficha).getByRole("button", { name: "Eliminar" }));
    const confirmar = await screen.findByRole("alertdialog");
    fireEvent.click(within(confirmar).getByRole("button", { name: "Eliminar" }));
    expect((await within(confirmar).findByRole("alert")).textContent).toBe("Selecciona una empresa primero.");
  });
});

describe("Registro de la ficha", () => {
  it("muestra el alta, la última modificación y, si está de baja, la fecha de baja", async () => {
    get.mockImplementation((ruta: string) => (ruta === "/clientes" ? Promise.resolve([CLIENTE_BAJA]) : respuesta(ruta)));
    const ficha = await abrirCliente();
    fireEvent.click(pestana("Notas"));
    expect(within(ficha).getByLabelText("Fecha de alta")).toHaveProperty("value", "12/03/2026");
    expect(within(ficha).getByLabelText("Última modificación")).toHaveProperty("value", "20/12/2026");
    expect(within(ficha).getByLabelText("Fecha de baja")).toHaveProperty("value", "20/12/2026");
    expect(within(ficha).getByLabelText("Fecha de alta")).toHaveProperty("readOnly", true);
  });

  it("de alta no hay fecha de baja; en un alta nueva no hay registro ni acciones", async () => {
    const ficha = await abrirCliente();
    fireEvent.click(pestana("Notas"));
    expect(within(ficha).queryByLabelText("Fecha de baja")).toBeNull();
    fireEvent.click(within(ficha).getByRole("button", { name: "Cancelar" }));

    fireEvent.click(screen.getByRole("button", { name: "+ Nuevo cliente" }));
    const nuevo = await screen.findByRole("region", { name: "Nuevo cliente" });
    fireEvent.click(pestana("Notas"));
    expect(within(nuevo).queryByText("Registro")).toBeNull();
    expect(within(nuevo).queryByRole("button", { name: "Eliminar" })).toBeNull();
  });
});

describe("Listas con bajas", () => {
  it("clientes: «Incluir bajas» pide también los de baja y los marca", async () => {
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    expect(screen.queryByText("Frutas Cerradas SL")).toBeNull();

    const boton = screen.getByRole("button", { name: "Incluir bajas" });
    expect(boton.getAttribute("aria-pressed")).toBe("false");
    fireEvent.click(boton);
    await screen.findByText("Frutas Cerradas SL");
    expect(get).toHaveBeenCalledWith("/clientes?incluirInactivos=true");
    expect(screen.getByRole("button", { name: "Mostrando bajas" }).getAttribute("aria-pressed")).toBe("true");
    const fila = screen.getByText("Frutas Cerradas SL").closest("tr")!;
    expect(within(fila).getByText("De baja")).toBeTruthy();
  });

  it("acreedores: igual, con la marca junto al nombre", async () => {
    montar(<Proveedores clase="acreedor" />);
    await screen.findByText("Asesoría Turia");
    fireEvent.click(screen.getByRole("button", { name: "Incluir bajas" }));
    await screen.findByText("Gestoría Antigua");
    expect(get).toHaveBeenCalledWith("/proveedores?incluirInactivos=true");
    expect(within(screen.getByText("Gestoría Antigua").closest("tr")!).getByText("De baja")).toBeTruthy();
    expect(within(screen.getByText("Asesoría Turia").closest("tr")!).queryByText("De baja")).toBeNull();
  });

  it("acreedor: la baja usa su ruta y sus textos", async () => {
    montar(<Proveedores clase="acreedor" />);
    fireEvent.doubleClick(await screen.findByText("Asesoría Turia"));
    const ficha = await screen.findByRole("region", { name: "Asesoría Turia" });
    fireEvent.click(within(ficha).getByRole("button", { name: "Dar de baja" }));
    const confirmar = await screen.findByRole("alertdialog");
    expect(confirmar.textContent).toContain("pedidos de compra y facturas de gasto nuevos");
    fireEvent.click(within(confirmar).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/proveedores/p1/baja"));
    await waitFor(() => expect(within(ficha).getByRole("button", { name: "Reactivar" })).toBeTruthy());
    expect(within(ficha).getByText("De baja desde 20/12/2026")).toBeTruthy();

    del.mockResolvedValue({ id: "p1", eliminado: true, activo: false });
    fireEvent.click(within(ficha).getByRole("button", { name: "Eliminar" }));
    const eliminar = await screen.findByRole("alertdialog", { name: "Eliminar «Asesoría Turia»" });
    expect(eliminar.textContent).toContain("si el acreedor no tiene documentos ni apuntes");
    fireEvent.click(within(eliminar).getByRole("button", { name: "Eliminar" }));
    expect(await screen.findByText("Acreedor eliminado.")).toBeTruthy();
  });
});
