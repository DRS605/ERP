import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Clientes } from "./Clientes";
import { Proveedores } from "./Proveedores";

// T1: ficha de cliente/proveedor con pestañas, todos los campos de la API y el NIF comprobado contra el sujeto.
const CLIENTE = {
  id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: "Plataforma Norte", nifFiscal: "A58818501", nifIva: null,
  email: "compras@levante.es", calle: "Av. del Puerto 1", codigoPostal: "46024", poblacion: "Valencia", provincia: "Valencia", pais: "ES",
  porcentajeIrpfDefecto: 0, activo: true, recargoEquivalencia: false, iban: "ES9121000418450200051332", mandatoReferencia: "MND-12",
  mandatoFecha: "2026-01-15", tipo: "Mayorista", formaPagoDefectoId: "fp1", limiteRiesgo: 30000, esAdministracionPublica: false,
  dir3OficinaContable: null, dir3OrganoGestor: null, dir3UnidadTramitadora: null, actividadNegocioId: null, comercialId: "co1",
  tarifaId: null, zonaRepartoId: "z1", transportistaHabitualId: null, sujetoId: "s1",
};
const OTRO = { ...CLIENTE, id: "c2", codigo: "13", nombre: "Bar La Plaza", nombreComercial: null, nifFiscal: "77889900D", poblacion: "Alcañiz", sujetoId: "s2" };
const PROVEEDOR = {
  id: "p1", codigo: "3", nombre: "Mercados Levante SA", nombreComercial: null, nifFiscal: "A58818501", nifIva: null, email: null,
  calle: "", codigoPostal: "", poblacion: "Valencia", provincia: "", pais: "ES", porcentajeIrpfDefecto: 0, claveRetencion: null,
  activo: true, esAcreedor: false, formaPago: "Transferencia", formaPagoDefectoId: null, limiteRiesgo: null, iban: null, tipo: null,
  actividadNegocioId: null, sujetoId: "s1",
};

let identificacion: unknown = null;

function respuesta(ruta: string) {
  if (ruta === "/clientes") return Promise.resolve([CLIENTE, OTRO]);
  if (ruta === "/proveedores") return Promise.resolve([PROVEEDOR]);
  if (ruta === "/comerciales") return Promise.resolve([{ id: "co1", nombre: "Marta Ruiz", activo: true }, { id: "co2", nombre: "Jorge Gil", activo: true }]);
  if (ruta === "/zonas-reparto") return Promise.resolve([{ id: "z1", nombre: "Centro", codigo: "Z1", activa: true }]);
  if (ruta === "/formas-pago") return Promise.resolve([{ id: "fp1", nombre: "Recibo 30 días", activo: true }]);
  if (ruta === "/tipos-tercero") return Promise.resolve([{ id: "t1", nombre: "Mayorista", ambito: "Cliente", activo: true }]);
  if (ruta === "/impuestos/claves-retencion") return Promise.resolve([{ codigo: "H02", nombre: "Agricultura", modelo: 111 }]);
  if (ruta.endsWith("/siguiente-codigo")) return Promise.resolve({ codigo: "14" });
  if (ruta.startsWith("/sujetos/identificar")) return Promise.resolve(identificacion);
  return Promise.resolve([]);
}

function montar(ui: React.JSX.Element) {
  return render(<ProveedorToast>{ui}</ProveedorToast>);
}

const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });
const cambiar = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });

beforeEach(() => {
  identificacion = null;
  get.mockReset();
  post.mockReset();
  put.mockReset();
  get.mockImplementation(respuesta);
  post.mockResolvedValue({ id: "nuevo" });
  put.mockResolvedValue({});
});

describe("Ficha de cliente con pestañas", () => {
  it("la lista muestra razón social, nombre comercial y NIF, y se puede buscar", async () => {
    montar(<Clientes />);
    expect(await screen.findByText("Mercados Levante SA")).toBeInTheDocument();
    expect(screen.getByText("Plataforma Norte")).toBeInTheDocument();
    expect(screen.getByText("A58818501")).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Buscar clientes"), { target: { value: "alcañiz" } });
    expect(screen.queryByText("Mercados Levante SA")).not.toBeInTheDocument();
    expect(screen.getByText("Bar La Plaza")).toBeInTheDocument();
  });

  it("abre la ficha con las cinco pestañas y cada dato en la suya", async () => {
    montar(<Clientes />);
    fireEvent.click(await screen.findByText("Mercados Levante SA"));

    const pestanas = screen.getAllByRole("tab").map((t) => t.textContent);
    expect(pestanas).toEqual(["Datos", "Contacto", "Comercial", "Fiscal", "Bancos"]);
    expect(screen.getByRole("dialog", { name: "Plataforma Norte" })).toBeInTheDocument();
    expect((screen.getByLabelText("Nombre comercial") as HTMLInputElement).value).toBe("Plataforma Norte");
    expect((screen.getByLabelText("NIF") as HTMLInputElement).value).toBe("A58818501");

    fireEvent.click(pestana("Contacto"));
    expect((screen.getByLabelText("Dirección") as HTMLInputElement).value).toBe("Av. del Puerto 1");
    expect((screen.getByLabelText("Email de facturación") as HTMLInputElement).value).toBe("compras@levante.es");

    fireEvent.click(pestana("Comercial"));
    await waitFor(() => expect((screen.getByLabelText("Agente comercial") as HTMLSelectElement).value).toBe("co1"));
    expect((screen.getByLabelText("Zona de reparto") as HTMLSelectElement).value).toBe("z1");
    expect((screen.getByLabelText("Forma de pago") as HTMLSelectElement).value).toBe("fp1");
    expect((screen.getByLabelText("Límite de riesgo (€)") as HTMLInputElement).value).toBe("30000");

    fireEvent.click(pestana("Bancos"));
    expect((screen.getByLabelText("IBAN para domiciliar recibos") as HTMLInputElement).value).toBe("ES9121000418450200051332");
    expect((screen.getByLabelText("Referencia del mandato SEPA") as HTMLInputElement).value).toBe("MND-12");
  });

  it("los DIR3 solo aparecen si es Administración pública", async () => {
    montar(<Clientes />);
    fireEvent.click(await screen.findByText("Bar La Plaza"));
    fireEvent.click(pestana("Fiscal"));
    expect(screen.queryByLabelText("DIR3 oficina contable")).not.toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Administración pública (factura electrónica por FACe)"));
    expect(screen.getByLabelText("DIR3 oficina contable")).toBeInTheDocument();
  });

  it("al guardar envía todos los campos de la ficha, no solo los visibles", async () => {
    montar(<Clientes />);
    fireEvent.click(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Comercial"));
    await waitFor(() => expect(screen.getAllByRole("option", { name: "Jorge Gil" }).length).toBe(1));
    cambiar("Agente comercial", "co2");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0] as [string, Record<string, unknown>];
    expect(ruta).toBe("/clientes/c1");
    expect(cuerpo).toMatchObject({
      comercialId: "co2", nombre: "Mercados Levante SA", nombreComercial: "Plataforma Norte", nifFiscal: "A58818501",
      calle: "Av. del Puerto 1", iban: "ES9121000418450200051332", mandatoFecha: "2026-01-15", limiteRiesgo: 30000, zonaRepartoId: "z1", tipo: "Mayorista",
    });
    expect(Object.keys(cuerpo)).toHaveLength(28);
  });

  it("un alta nueva propone el siguiente código y exige la razón social", async () => {
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    await waitFor(() => expect((screen.getByLabelText("Código") as HTMLInputElement).placeholder).toBe("14"));

    fireEvent.click(pestana("Bancos"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("Indica la razón social");
    expect(pestana("Datos")).toHaveAttribute("aria-selected", "true");
    expect(post).not.toHaveBeenCalled();
  });

  it("un NIF incorrecto se marca en el campo y no deja guardar", async () => {
    identificacion = { valido: false, mensaje: "El NIF «B12345675» no es válido: revisa la letra o el dígito de control.", tipoPersona: null, tipoIdentificador: null, identificador: "B12345675", paisEmisor: null, sujeto: null, roles: [] };
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    cambiar("Razón social o nombre y apellidos", "Mal Identificado SL");
    cambiar("NIF", "B12345675");

    expect(await screen.findByText(/no es válido/)).toBeInTheDocument();
    expect(screen.getByLabelText("NIF")).toHaveAttribute("aria-invalid", "true");
    expect(within(pestana("Datos")).getByLabelText("con errores")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("no es válido");
    expect(post).not.toHaveBeenCalled();
  });

  it("avisa si el NIF ya está en otras fichas y ofrece su razón social", async () => {
    identificacion = {
      valido: true, mensaje: null, tipoPersona: "Juridica", tipoIdentificador: "Nif", identificador: "A58818501", paisEmisor: "ES",
      sujeto: { id: "s1", nombreCompleto: "Mercados Levante SA" },
      roles: [
        { rol: "cliente", id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: "Plataforma Norte", activo: true },
        { rol: "proveedor", id: "p1", codigo: "3", nombre: "Mercados Levante SA", nombreComercial: null, activo: true },
      ],
    };
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    cambiar("Razón social o nombre y apellidos", "Mercados Levante");
    cambiar("NIF", "A58818501");

    const aviso = await screen.findByRole("status");
    expect(aviso).toHaveTextContent("Este NIF ya está en cliente 12 (Plataforma Norte), proveedor 3");
    fireEvent.click(within(aviso).getByText("Usar «Mercados Levante SA»"));
    expect((screen.getByLabelText("Razón social o nombre y apellidos") as HTMLInputElement).value).toBe("Mercados Levante SA");

    cambiar("Nombre comercial", "Plataforma Sur");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/clientes", expect.objectContaining({ nombre: "Mercados Levante SA", nombreComercial: "Plataforma Sur", nifFiscal: "A58818501" })));
  });

  it("si el servidor rechaza el IBAN, salta a la pestaña Bancos con el motivo", async () => {
    put.mockRejectedValue(new Error("El IBAN no es válido."));
    montar(<Clientes />);
    fireEvent.click(await screen.findByText("Bar La Plaza"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("El IBAN no es válido.");
    expect(pestana("Bancos")).toHaveAttribute("aria-selected", "true");
  });

  it("las flechas cambian de pestaña y Escape cierra la ficha", async () => {
    montar(<Clientes />);
    fireEvent.click(await screen.findByText("Bar La Plaza"));
    fireEvent.keyDown(pestana("Datos"), { key: "ArrowRight" });
    expect(pestana("Contacto")).toHaveAttribute("aria-selected", "true");
    fireEvent.keyDown(pestana("Contacto"), { key: "ArrowLeft" });
    fireEvent.keyDown(pestana("Datos"), { key: "ArrowLeft" });
    expect(pestana("Bancos")).toHaveAttribute("aria-selected", "true");
    fireEvent.keyDown(window, { key: "Escape" });
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });
});

describe("Ficha de proveedor con pestañas", () => {
  it("tiene sus pestañas propias y guarda todos los campos", async () => {
    montar(<Proveedores />);
    fireEvent.click(await screen.findByText("Mercados Levante SA"));
    expect(screen.getAllByRole("tab").map((t) => t.textContent)).toEqual(["Datos", "Contacto", "Compra y pago", "Fiscal", "Bancos"]);

    fireEvent.click(screen.getByLabelText("Acreedor (servicios y gastos)"));
    fireEvent.click(pestana("Compra y pago"));
    expect((screen.getByLabelText("Medio de pago") as HTMLSelectElement).value).toBe("Transferencia");
    cambiar("Medio de pago", "Confirming");
    fireEvent.click(pestana("Bancos"));
    cambiar("IBAN para pagarle por transferencia", "ES9121000418450200051332");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0] as [string, Record<string, unknown>];
    expect(ruta).toBe("/proveedores/p1");
    expect(cuerpo).toMatchObject({ esAcreedor: true, formaPago: "Confirming", iban: "ES9121000418450200051332", nifFiscal: "A58818501" });
    expect(Object.keys(cuerpo)).toHaveLength(20);
  });

  it("la lista distingue proveedores y acreedores", async () => {
    montar(<Proveedores />);
    expect(await screen.findByText("Mercados Levante SA")).toBeInTheDocument();
    expect(screen.getByText("Proveedor", { selector: ".pill" })).toBeInTheDocument();
  });
});
